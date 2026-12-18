[CmdletBinding()]
param([string]$CredentialVaultPath,[string]$RoleFilter)
$ErrorActionPreference='Stop'
$root=(Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if(-not (Get-Command python -ErrorAction SilentlyContinue)){throw 'Python 3 is required for the Firefox checks.'}
$driver=Join-Path $root '.tools\geckodriver\geckodriver.exe'
if(-not (Test-Path $driver)){throw 'Download the official Firefox geckodriver to .tools\geckodriver before running this check.'}
try{$null=Invoke-WebRequest -UseBasicParsing -Uri 'http://localhost:5500/' -TimeoutSec 3}catch{throw 'Start the frontend and API before running Firefox checks.'}
if($CredentialVaultPath){$env:DevelopmentCredentialVault__Path=$CredentialVaultPath}
$env:DOTNET_CLI_HOME=Join-Path $root '.dotnet-cli'
$env:NUGET_PACKAGES=Join-Path $root '.nuget\packages'
$env:ASPNETCORE_ENVIRONMENT='Development'
$info=[System.Diagnostics.ProcessStartInfo]::new()
$info.FileName='dotnet'
$info.Arguments='run --no-build --project Backend/Rafeeq.API/Rafeeq.API.csproj --launch-profile https -- --show-development-test-credentials'
$info.WorkingDirectory=$root;$info.UseShellExecute=$false;$info.CreateNoWindow=$true;$info.RedirectStandardOutput=$true;$info.RedirectStandardError=$true
$process=[System.Diagnostics.Process]::new();$process.StartInfo=$info
if(-not $process.Start()){throw 'Could not read the protected Development credential vault.'}
$outTask=$process.StandardOutput.ReadToEndAsync();$errTask=$process.StandardError.ReadToEndAsync();$process.WaitForExit()
$stdout=$outTask.GetAwaiter().GetResult();$stderr=$errTask.GetAwaiter().GetResult()
if($process.ExitCode -ne 0){$stdout=$null;$stderr=$null;throw 'Could not prepare the protected Development test account vault. No credentials were emitted.'}
$accounts=@{}
foreach($line in ($stdout -split "`r?`n")){
  if($line -match '^(Admin|Donor|Organization Manager|Finance Manager) \| (admin@test\.com|donor@test\.com|org@test\.com|finance@test\.com) \| (.+)$'){$accounts[$Matches[2]]=$Matches[3]}
}
$stdout=$null;$stderr=$null
if($accounts.Count -ne 4){foreach($email in @($accounts.Keys)){$accounts[$email]=$null};throw 'The protected Development test-account vault is incomplete.'}
$process=[System.Diagnostics.Process]::new()
try{
  $env:RAFEEQ_BROWSER_TEST_CREDENTIALS=$accounts|ConvertTo-Json -Compress
  $env:MOZ_HEADLESS='1'
  if($RoleFilter){$env:RAFEEQ_FIREFOX_ROLE_FILTER=$RoleFilter}
  $process.StartInfo=[System.Diagnostics.ProcessStartInfo]::new()
  $process.StartInfo.FileName=$driver;$process.StartInfo.Arguments='--port 4444 --log fatal';$process.StartInfo.UseShellExecute=$false;$process.StartInfo.CreateNoWindow=$true;$process.StartInfo.RedirectStandardOutput=$true;$process.StartInfo.RedirectStandardError=$true
  if(-not $process.Start()){throw 'Could not start Firefox WebDriver.'}
  $env:RAFEEQ_GECKODRIVER_PID=[string]$process.Id
  $ready=$false
  for($i=0;$i -lt 30;$i++){try{$null=Invoke-RestMethod -Uri 'http://127.0.0.1:4444/status' -TimeoutSec 1;$ready=$true;break}catch{Start-Sleep -Milliseconds 300}}
  if(-not $ready){throw 'Firefox WebDriver did not become ready.'}
  & python (Join-Path $PSScriptRoot 'Verify-FirefoxRoutes.py')
  if($LASTEXITCODE -ne 0){throw 'Firefox route compatibility checks failed.'}
}finally{
  $env:RAFEEQ_BROWSER_TEST_CREDENTIALS=$null;$env:RAFEEQ_GECKODRIVER_PID=$null;$env:MOZ_HEADLESS=$null;$env:RAFEEQ_FIREFOX_ROLE_FILTER=$null
  foreach($email in @($accounts.Keys)){$accounts[$email]=$null};$accounts.Clear()
  if($process -and -not $process.HasExited){$process.Kill();$process.WaitForExit()}
}
