[CmdletBinding()]
param(
  [ValidateRange(1,65535)][int]$CdpPort=9226,
  [string]$ScreenshotPrefix='local-'
)
$ErrorActionPreference='Stop'
$root=(Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if(-not (Get-Command node -ErrorAction SilentlyContinue)){throw 'Node.js is required to run the browser checks.'}
try{$null=Invoke-RestMethod -Uri "http://127.0.0.1:$CdpPort/json" -TimeoutSec 3}catch{throw 'Launch Edge or Chrome with the configured remote debugging port before running this script.'}
try{$null=Invoke-WebRequest -UseBasicParsing -Uri 'http://localhost:5500/' -TimeoutSec 3}catch{throw 'Start the frontend and API with Setup-Development.ps1 before running browser checks.'}
if(-not (Test-NetConnection -ComputerName localhost -Port 7292 -InformationLevel Quiet -WarningAction SilentlyContinue)){throw 'Start the HTTPS API before running browser checks.'}
$env:DOTNET_CLI_HOME=Join-Path $root '.dotnet-cli'
$env:NUGET_PACKAGES=Join-Path $root '.nuget\packages'
$env:ASPNETCORE_ENVIRONMENT='Development'
$info=[System.Diagnostics.ProcessStartInfo]::new()
$info.FileName='dotnet'
$builtApi=$env:RAFEEQ_BROWSER_BUILT_API
if($builtApi -and (Test-Path $builtApi)){
  $apiContentRoot=Join-Path $root 'Backend\Rafeeq.API'
  $info.Arguments="`"$builtApi`" --contentRoot `"$apiContentRoot`" -- --show-development-test-credentials"
}else{
  $info.Arguments='run --no-build --project Backend/Rafeeq.API/Rafeeq.API.csproj --launch-profile https -- --show-development-test-credentials'
}
$info.WorkingDirectory=$root;$info.UseShellExecute=$false;$info.CreateNoWindow=$true;$info.RedirectStandardOutput=$true;$info.RedirectStandardError=$true
$process=[System.Diagnostics.Process]::new();$process.StartInfo=$info
if(-not $process.Start()){throw 'Could not read the protected Development credential vault.'}
$outTask=$process.StandardOutput.ReadToEndAsync();$errTask=$process.StandardError.ReadToEndAsync();$process.WaitForExit()
$stdout=$outTask.GetAwaiter().GetResult();$stderr=$errTask.GetAwaiter().GetResult()
if($process.ExitCode -ne 0){$stdout=$null;$stderr=$null;throw 'Could not prepare the Development account vault. No credential output was emitted.'}
$accounts=@{}
foreach($line in ($stdout -split "`r?`n")){
  if($line -match '^(Admin|Donor|Organization Manager|Finance Manager) \| (admin@rafeeq\.test|donor@rafeeq\.test|organization@rafeeq\.test|finance@rafeeq\.test) \| (.+)$'){$accounts[$Matches[2]]=$Matches[3]}
}
$stdout=$null;$stderr=$null
if($accounts.Count -ne 4){foreach($email in @($accounts.Keys)){$accounts[$email]=$null};throw 'The protected Development test-account vault is incomplete.'}
try{
  $env:RAFEEQ_BROWSER_TEST_CREDENTIALS=$accounts|ConvertTo-Json -Compress
  $env:RAFEEQ_BROWSER_CDP_PORT=[string]$CdpPort
  $env:RAFEEQ_BROWSER_SCREENSHOT_PREFIX=$ScreenshotPrefix
  $env:RAFEEQ_BROWSER_API_BASE=$env:RAFEEQ_BROWSER_API_BASE
  & node (Join-Path $root 'scripts\Verify-BrowserRoles.cjs')
  if($LASTEXITCODE -ne 0){throw 'Role dashboard browser checks failed.'}
  & node (Join-Path $root 'scripts\Verify-PublicBrowserPages.cjs')
  if($LASTEXITCODE -ne 0){throw 'Public page browser checks failed.'}
}finally{
  $env:RAFEEQ_BROWSER_TEST_CREDENTIALS=$null
  $env:RAFEEQ_BROWSER_CDP_PORT=$null
  $env:RAFEEQ_BROWSER_SCREENSHOT_PREFIX=$null
  $env:RAFEEQ_BROWSER_API_BASE=$null
  foreach($email in @($accounts.Keys)){$accounts[$email]=$null}
  $accounts.Clear()
}
