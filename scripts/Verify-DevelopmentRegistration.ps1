[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$env:DOTNET_CLI_HOME = Join-Path $root '.dotnet-cli'
$env:NUGET_PACKAGES = Join-Path $root '.nuget\packages'
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$dbName = 'RafeeqDevActivation_' + [guid]::NewGuid().ToString('N')
$env:ConnectionStrings__DefaultConnection = "Server=(localdb)\MSSQLLocalDB;Database=$dbName;Trusted_Connection=True;TrustServerCertificate=True"
$env:DevelopmentCredentialVault__Path = Join-Path $env:TEMP ($dbName + '.credentials.protected')
$env:DevelopmentEmailVault__Path = Join-Path $env:TEMP ($dbName + '.emails.protected')
$env:DevelopmentDonationTestVault__Path = Join-Path $env:TEMP ($dbName + '.donation-test-secret.protected')
$api = Join-Path $root 'Backend\Rafeeq.API\Rafeeq.API.csproj'
$apiProcess = $null
$client = $null
$handler = $null
$donorPassword = $null
$newPassword = $null
$credentialOutput = $null
$inboxOutput = $null
$databaseCreated = $false

function Invoke-Setup([string[]]$Arguments) {
  $info = [System.Diagnostics.ProcessStartInfo]::new()
  $info.FileName = 'dotnet'
  $info.Arguments = ('run --no-build --project "{0}" --launch-profile https -- {1}' -f $api, ($Arguments -join ' '))
  $info.WorkingDirectory = $root
  $info.UseShellExecute = $false
  $info.CreateNoWindow = $true
  $info.RedirectStandardOutput = $true
  $info.RedirectStandardError = $true
  $process = [System.Diagnostics.Process]::new()
  $process.StartInfo = $info
  if (-not $process.Start()) { throw 'Could not launch isolated Development setup.' }
  $stdoutTask = $process.StandardOutput.ReadToEndAsync()
  $stderrTask = $process.StandardError.ReadToEndAsync()
  $process.WaitForExit()
  $stdout = $stdoutTask.GetAwaiter().GetResult()
  $stderr = $stderrTask.GetAwaiter().GetResult()
  if ($process.ExitCode -ne 0) { $stdout = $null; $stderr = $null; throw 'Isolated Development setup failed.' }
  return $stdout
}

function Invoke-Sql([string]$Query, [string]$Purpose) {
  $output = & sqlcmd -S '(localdb)\MSSQLLocalDB' -d $dbName -E -b -Q ("SET QUOTED_IDENTIFIER ON; $Query") 2>&1
  if ($LASTEXITCODE -ne 0) { throw "Isolated SQL check failed: $Purpose. $(($output | Select-Object -Last 1).ToString())" }
  $output = $null
}

function Get-CsrfToken {
  $response = $client.GetAsync('https://localhost:7292/api/auth/csrf').GetAwaiter().GetResult()
  if (-not $response.IsSuccessStatusCode) { throw 'Could not obtain an antiforgery token.' }
  return ($response.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json).requestToken
}

function Invoke-JsonPost([string]$Path, $Body) {
  $request = [System.Net.Http.HttpRequestMessage]::new([System.Net.Http.HttpMethod]::Post, "https://localhost:7292$Path")
  $request.Content = [System.Net.Http.StringContent]::new((ConvertTo-Json -InputObject $Body -Compress), [System.Text.Encoding]::UTF8, 'application/json')
  $request.Headers.TryAddWithoutValidation('X-CSRF-TOKEN', (Get-CsrfToken)) | Out-Null
  $response = $client.SendAsync($request).GetAwaiter().GetResult()
  $raw = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
  $data = $null
  try { $data = $raw | ConvertFrom-Json } catch { }
  $result = [pscustomobject]@{ Status = [int]$response.StatusCode; Data = $data }
  $request.Dispose(); $response.Dispose(); $raw = $null
  return $result
}

try {
  if (-not (Get-Command sqllocaldb -ErrorAction SilentlyContinue) -or -not (Get-Command sqlcmd -ErrorAction SilentlyContinue)) {
    throw 'SQL Server LocalDB and sqlcmd are required for this focused check.'
  }
  sqllocaldb start MSSQLLocalDB | Out-Null
  $databaseCreated = $true
  $setupOutput = Invoke-Setup @('--setup-development')
  $setupOutput = $null

  # Simulate an account created before the Development activation change.
  Invoke-Sql "UPDATE dbo.AspNetUsers SET EmailConfirmed = 0 WHERE Email = N'donor@rafeeq.test'; IF @@ROWCOUNT <> 1 THROW 51000, 'Development donor fixture not found.', 1;" 'prepare legacy account fixture'
  $setupOutput = Invoke-Setup @('--setup-development')
  $setupOutput = $null
  Invoke-Sql "IF NOT EXISTS (SELECT 1 FROM dbo.AspNetUsers WHERE Email = N'donor@rafeeq.test' AND EmailConfirmed = 1) THROW 51001, 'Existing Development account was not activated.', 1;" 'verify legacy account activation'

  $credentialOutput = Invoke-Setup @('--show-development-test-credentials')
  foreach ($line in ($credentialOutput -split "`r?`n")) {
    if ($line -match '^Donor \| donor@test\.com \| (.+)$') { $donorPassword = $Matches[1]; break }
  }
  $credentialOutput = $null
  if (-not $donorPassword) { throw 'The isolated donor credential could not be read from its protected vault.' }

  Add-Type -AssemblyName System.Net.Http
  $handler = [System.Net.Http.HttpClientHandler]::new()
  $handler.ServerCertificateCustomValidationCallback = [System.Net.Http.HttpClientHandler]::DangerousAcceptAnyServerCertificateValidator
  $client = [System.Net.Http.HttpClient]::new($handler)
  $client.DefaultRequestHeaders.TryAddWithoutValidation('Origin', 'http://localhost:5500') | Out-Null
  $start = [System.Diagnostics.ProcessStartInfo]::new()
  $start.FileName = 'dotnet'; $start.Arguments = "run --no-build --project `"$api`" --launch-profile https"
  $start.WorkingDirectory = $root; $start.UseShellExecute = $false; $start.CreateNoWindow = $true
  $start.RedirectStandardOutput = $true; $start.RedirectStandardError = $true
  $apiProcess = [System.Diagnostics.Process]::new(); $apiProcess.StartInfo = $start
  if (-not $apiProcess.Start()) { throw 'Could not start isolated Development API.' }
  $apiOutTask = $apiProcess.StandardOutput.ReadToEndAsync(); $apiErrTask = $apiProcess.StandardError.ReadToEndAsync()
  $healthy = $false
  for ($attempt = 0; $attempt -lt 30; $attempt++) {
    try { $health = $client.GetAsync('https://localhost:7292/health').GetAwaiter().GetResult(); if ($health.IsSuccessStatusCode) { $healthy = $true; break } } catch { }
    Start-Sleep -Milliseconds 500
  }
  if (-not $healthy) { throw 'Isolated Development API did not become healthy.' }

  $oldAccountLogin = Invoke-JsonPost '/api/auth/login' @{ email = 'donor@rafeeq.test'; password = $donorPassword; rememberMe = $false }
  if ($oldAccountLogin.Status -ne 200 -or $oldAccountLogin.Data.role -ne 'Donor') { throw 'Previously unconfirmed Development account could not sign in.' }
  $meResponse = $client.GetAsync('https://localhost:7292/api/auth/me').GetAwaiter().GetResult()
  if ($meResponse.StatusCode -ne [System.Net.HttpStatusCode]::OK) { throw 'Previously unconfirmed account did not receive an authenticated session.' }
  Write-Host 'PASS: Existing Development account was activated on setup and can sign in.' -ForegroundColor Green

  $logout = Invoke-JsonPost '/api/auth/logout' @{}
  if ($logout.Status -ne 200) { throw 'Could not end the old-account session before registration check.' }
  $newEmail = 'activation-' + [guid]::NewGuid().ToString('N') + '@test.com'
  $newPassword = 'Aa1!' + [guid]::NewGuid().ToString('N')
  $registration = Invoke-JsonPost '/api/auth/register' @{ fullName = 'Development Activation Check'; email = $newEmail; role = 'Donor'; password = $newPassword }
  if ($registration.Status -ne 200 -or $registration.Data.role -ne 'Donor' -or $registration.Data.dashboardPath -ne '/donor/dashboard.html') {
    throw 'New Development registration did not return its assigned role and dashboard.'
  }
  $registeredMe = $client.GetAsync('https://localhost:7292/api/auth/me').GetAwaiter().GetResult()
  if ($registeredMe.StatusCode -ne [System.Net.HttpStatusCode]::OK) { throw 'New Development registration did not sign the account in immediately.' }
  Invoke-Sql ("IF NOT EXISTS (SELECT 1 FROM dbo.AspNetUsers WHERE Email = N'{0}' AND EmailConfirmed = 1) THROW 51002, 'New Development account is not confirmed.', 1;" -f $newEmail) 'verify new account confirmation'
  Write-Host 'PASS: New Development registration is confirmed and immediately authenticated.' -ForegroundColor Green

  $inboxOutput = Invoke-Setup @('--show-development-email-inbox')
  foreach ($line in ($inboxOutput -split "`r?`n")) {
    if ($line.StartsWith('RAFE_EQ_DEV_EMAIL:')) {
      $emailRecord = $line.Substring('RAFE_EQ_DEV_EMAIL:'.Length) | ConvertFrom-Json
      if ($emailRecord.email -eq $newEmail -and $emailRecord.subject -eq 'Verify your Rafeeq account') {
        throw 'Development registration sent an email-verification message.'
      }
    }
  }
  $inboxOutput = $null; $emailRecord = $null
  Write-Host 'PASS: Development registration sends no verification email.' -ForegroundColor Green
}
catch {
  throw $_.Exception.Message
}
finally {
  $donorPassword = $null; $newPassword = $null; $credentialOutput = $null; $inboxOutput = $null
  if ($apiProcess -and -not $apiProcess.HasExited) { Stop-Process -Id $apiProcess.Id -Force -ErrorAction SilentlyContinue }
  if ($client) { $client.Dispose() }
  if ($handler) { $handler.Dispose() }
  if ($databaseCreated) {
    & sqlcmd -S '(localdb)\MSSQLLocalDB' -E -b -Q "IF DB_ID(N'$dbName') IS NOT NULL BEGIN ALTER DATABASE [$dbName] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$dbName]; END" *> $null
  }
}
