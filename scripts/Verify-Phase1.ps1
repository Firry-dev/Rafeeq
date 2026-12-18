$ErrorActionPreference='Stop'
$root=(Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$env:DOTNET_CLI_HOME=Join-Path $root '.dotnet-cli'
$env:NUGET_PACKAGES=Join-Path $root '.nuget\packages'
$env:ASPNETCORE_ENVIRONMENT='Development'
$project=Join-Path $root 'Backend\Rafeeq.API\Rafeeq.API.csproj'
Add-Type -AssemblyName System.Net.Http
$start=[System.Diagnostics.ProcessStartInfo]::new()
$start.FileName='dotnet'
$start.Arguments="run --no-build --project `"$project`" --launch-profile https -- --show-development-test-credentials"
$start.WorkingDirectory=$root;$start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
$vaultProcess=[System.Diagnostics.Process]::new();$vaultProcess.StartInfo=$start
if(-not $vaultProcess.Start()){throw 'Unable to read the Windows-protected test credential vault.'}
$outTask=$vaultProcess.StandardOutput.ReadToEndAsync();$errTask=$vaultProcess.StandardError.ReadToEndAsync();$vaultProcess.WaitForExit()
$vaultOutput=$outTask.GetAwaiter().GetResult();$vaultError=$errTask.GetAwaiter().GetResult()
if($vaultProcess.ExitCode -ne 0){throw "Could not read the protected credential vault. $($vaultError.Trim())"}
$accounts=@{}
foreach($line in ($vaultOutput -split "`r?`n")){
  if($line -match '^(Admin|Donor|Organization Manager|Finance Manager) \| (admin@test\.com|donor@test\.com|org@test\.com|finance@test\.com) \| (.+)$'){$accounts[$Matches[2]]=[pscustomobject]@{Role=$Matches[1];Password=$Matches[3]}}
}
if($accounts.Count -ne 4){throw 'The protected vault does not contain all four test accounts. Run Development setup first.'}
$handler=[System.Net.Http.HttpClientHandler]::new()
$handler.ServerCertificateCustomValidationCallback=[System.Net.Http.HttpClientHandler]::DangerousAcceptAnyServerCertificateValidator
$client=[System.Net.Http.HttpClient]::new($handler)
$api='https://localhost:7292'
$client.DefaultRequestHeaders.TryAddWithoutValidation('Origin','http://localhost:5500')|Out-Null
try{
  foreach($fixture in @(
    @{Email='admin@rafeeq.test';Role='Admin';Route='/admin/dashboard.html'},
    @{Email='donor@rafeeq.test';Role='Donor';Route='/donor/dashboard.html'},
    @{Email='organization@rafeeq.test';Role='Organization Manager';Route='/organization/dashboard.html'},
    @{Email='finance@rafeeq.test';Role='Finance Manager';Route='/finance/dashboard.html'}
  )){
    $csrf=$client.GetAsync("$api/api/auth/csrf").GetAwaiter().GetResult()
    if(-not $csrf.IsSuccessStatusCode){throw 'CSRF token request failed.'}
    $token=($csrf.Content.ReadAsStringAsync().GetAwaiter().GetResult()|ConvertFrom-Json).requestToken
    $client.DefaultRequestHeaders.Remove('X-CSRF-TOKEN')|Out-Null
    $client.DefaultRequestHeaders.TryAddWithoutValidation('X-CSRF-TOKEN',$token)|Out-Null
    $body=@{email=$fixture.Email;password=$accounts[$fixture.Email].Password;rememberMe=$false}|ConvertTo-Json
    $payload=[System.Net.Http.StringContent]::new($body,[System.Text.Encoding]::UTF8,'application/json')
    $login=$client.PostAsync("$api/api/auth/login",$payload).GetAwaiter().GetResult()
    if(-not $login.IsSuccessStatusCode){throw "Login failed for $($fixture.Role): $($login.StatusCode)."}
    $result=$login.Content.ReadAsStringAsync().GetAwaiter().GetResult()|ConvertFrom-Json
    if($result.role -ne $fixture.Role -or $result.dashboardPath -ne $fixture.Route){throw "Role lookup or dashboard routing failed for $($fixture.Role)."}
    $me=$client.GetAsync("$api/api/auth/me").GetAwaiter().GetResult()
    if(-not $me.IsSuccessStatusCode -or ($me.Content.ReadAsStringAsync().GetAwaiter().GetResult()|ConvertFrom-Json).role -ne $fixture.Role){throw "Authenticated identity check failed for $($fixture.Role)."}
    Write-Host "PASS: $($fixture.Role) login, Identity role lookup, cookie session, and route." -ForegroundColor Green
    $logoutCsrf=$client.GetAsync("$api/api/auth/csrf").GetAwaiter().GetResult();$logoutToken=($logoutCsrf.Content.ReadAsStringAsync().GetAwaiter().GetResult()|ConvertFrom-Json).requestToken
    $client.DefaultRequestHeaders.Remove('X-CSRF-TOKEN')|Out-Null;$client.DefaultRequestHeaders.TryAddWithoutValidation('X-CSRF-TOKEN',$logoutToken)|Out-Null
    $logout=$client.PostAsync("$api/api/auth/logout",[System.Net.Http.StringContent]::new('{}',[System.Text.Encoding]::UTF8,'application/json')).GetAwaiter().GetResult()
    if(-not $logout.IsSuccessStatusCode){throw "CSRF-protected logout failed for $($fixture.Role)."}
  }
  Write-Host 'All four role login and authenticated-session checks passed.' -ForegroundColor Green
}finally{
  $client.Dispose();$handler.Dispose();$vaultProcess.Dispose();$vaultOutput=$null;$vaultError=$null
  foreach($account in $accounts.Values){$account.Password=$null};$accounts.Clear()
}
