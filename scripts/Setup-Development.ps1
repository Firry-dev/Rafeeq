[CmdletBinding()]
param([switch]$NoLaunch)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$apiProject = Join-Path $root 'Backend\Rafeeq.API\Rafeeq.API.csproj'
$frontend = Join-Path $root 'Frontend'
$iis = @('C:\Program Files\IIS Express\iisexpress.exe','C:\Program Files (x86)\IIS Express\iisexpress.exe') | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw 'Install the .NET 10 SDK, then run this setup again.' }
if (-not (Get-Command sqllocaldb -ErrorAction SilentlyContinue)) { throw 'Install SQL Server Express LocalDB and ensure sqllocaldb is on PATH.' }
if (-not $iis) { throw 'Install IIS Express and run this setup again.' }
$sdk = dotnet --list-sdks | Where-Object { $_ -match '^(10|1[1-9]|[2-9][0-9])\.' }
if (-not $sdk) { throw 'The .NET 10 SDK or a newer SDK that can target .NET 10 is required for this solution.' }
if (-not (Test-Path (Join-Path $root 'dotnet-tools.json'))) { throw 'The repository dotnet tool manifest is missing.' }
Push-Location $root
try {
  $env:DOTNET_CLI_HOME = Join-Path $root '.dotnet-cli'
  $env:NUGET_PACKAGES = Join-Path $root '.nuget\packages'
  $env:ASPNETCORE_ENVIRONMENT = 'Development'
  $instance = sqllocaldb info MSSQLLocalDB 2>$null
  if (-not $instance) { sqllocaldb create MSSQLLocalDB | Out-Null }
  sqllocaldb start MSSQLLocalDB | Out-Null
  dotnet tool restore
  if ($LASTEXITCODE -ne 0) { throw 'Could not restore the repository EF tool. Check internet access, then retry.' }
  dotnet run --project $apiProject --launch-profile https -- --setup-development
  if ($LASTEXITCODE -ne 0) { throw 'Database migration/seeding failed. Review the error above.' }
  Write-Host ''
  Write-Host 'Development database is ready. New account credentials are encrypted in the current Windows user profile; view them with scripts\Show-DevelopmentCredentials.ps1.' -ForegroundColor Green
  if ($NoLaunch) { return }
  $logDirectory = Join-Path $root 'Backend\Rafeeq.API\App_Data\logs'
  New-Item -ItemType Directory -Force -Path $logDirectory | Out-Null
  $apiLog = Join-Path $logDirectory 'api.stdout.log'
  $apiErrorLog = Join-Path $logDirectory 'api.stderr.log'
  $api = Start-Process -FilePath 'dotnet' -ArgumentList @('run','--no-build','--project',$apiProject,'--launch-profile','https') -WorkingDirectory $root -WindowStyle Hidden -PassThru -RedirectStandardOutput $apiLog -RedirectStandardError $apiErrorLog
  Start-Sleep -Seconds 3
  if ($api.HasExited) { throw "API stopped during startup. Inspect $apiLog" }
  $frontArgs = "/path:`"$frontend`" /port:5500 /systray:false"
  $web = Start-Process -FilePath $iis -ArgumentList $frontArgs -WindowStyle Hidden -PassThru
  Start-Sleep -Seconds 2
  if ($web.HasExited) { throw 'IIS Express exited. Verify its local HTTPS certificate and port availability.' }
  Write-Host 'Rafeeq El Khair Development is running:' -ForegroundColor Green
  Write-Host ' Website: http://localhost:5500'
  Write-Host ' API:     https://localhost:7292'
  Write-Host ' Health:  https://localhost:7292/health'
  Write-Host ' API logs: Backend\Rafeeq.API\App_Data\logs\api.stdout.log and api.stderr.log'
  Write-Host 'Stop the API and IIS Express processes from Windows Task Manager when finished.'
} finally { Pop-Location }
