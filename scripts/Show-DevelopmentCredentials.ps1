[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$env:DOTNET_CLI_HOME = Join-Path $root '.dotnet-cli'
$env:NUGET_PACKAGES = Join-Path $root '.nuget\packages'
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$project = Join-Path $root 'Backend\Rafeeq.API\Rafeeq.API.csproj'
$buildOutput = Join-Path $root '.credential-view-build\'
& dotnet build $project --no-restore "-p:BaseOutputPath=$buildOutput" -p:UseAppHost=false | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Could not build the read-only credential viewer. No database or Identity account was changed.' }
$assembly = Join-Path $buildOutput 'Debug\net10.0\Rafeeq.API.dll'
$apiContentRoot = Join-Path $root 'Backend\Rafeeq.API'
$start = [System.Diagnostics.ProcessStartInfo]::new()
$start.FileName = 'dotnet'
$start.Arguments = "`"$assembly`" --contentRoot `"$apiContentRoot`" --show-development-test-credentials"
$start.WorkingDirectory = $root
$start.UseShellExecute = $false
$start.CreateNoWindow = $true
$start.RedirectStandardOutput = $true
$start.RedirectStandardError = $true
$process = [System.Diagnostics.Process]::new()
$process.StartInfo = $start
if (-not $process.Start()) { throw 'Could not read the protected Development credential vault.' }
$stdoutTask = $process.StandardOutput.ReadToEndAsync()
$stderrTask = $process.StandardError.ReadToEndAsync()
$process.WaitForExit()
$stdout = $stdoutTask.GetAwaiter().GetResult()
$stderr = $stderrTask.GetAwaiter().GetResult()
if ($process.ExitCode -ne 0) { throw "Could not read the credential vault. $($stderr.Trim())" }
$accounts = @()
foreach ($line in ($stdout -split "`r?`n")) {
  if ($line -match '^(Admin|Donor|Organization Manager|Finance Manager) \| (admin@rafeeq\.test|donor@rafeeq\.test|organization@rafeeq\.test|finance@rafeeq\.test) \| (.+)$') {
    $accounts += [pscustomobject]@{ Role=$Matches[1]; Email=$Matches[2]; Password=$Matches[3] }
  }
}
if ($accounts.Count -notin @(0,4)) { throw 'The protected credential vault did not contain all four passwords. No account or password was changed.' }
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
$form = [System.Windows.Forms.Form]::new()
$form.Text = 'Rafeeq Development Test Accounts'
$form.StartPosition = 'CenterScreen'
$form.Size = [System.Drawing.Size]::new(730,370)
$form.MinimumSize = [System.Drawing.Size]::new(730,370)
$form.MaximizeBox = $false
$form.FormBorderStyle = 'FixedDialog'
$form.Font = [System.Drawing.Font]::new('Segoe UI',10)
$title = [System.Windows.Forms.Label]::new()
$title.Text = if($accounts.Count -eq 4){'Credentials are decrypted only in this local window and are never written to source or logs.'}else{'The protected vault has no readable passwords. No Identity data was changed; ask before any password reset.'}
$title.AutoSize = $false
$title.SetBounds(18,15,680,38)
$form.Controls.Add($title)
$y=62
foreach($account in $accounts){
  $roleLabel=[System.Windows.Forms.Label]::new();$roleLabel.Text=$account.Role;$roleLabel.SetBounds(18,$y,145,27);$roleLabel.TextAlign='MiddleLeft';$form.Controls.Add($roleLabel)
  $emailBox=[System.Windows.Forms.TextBox]::new();$emailBox.Text=$account.Email;$emailBox.ReadOnly=$true;$emailBox.SetBounds(165,$y,205,27);$form.Controls.Add($emailBox)
  $passwordBox=[System.Windows.Forms.TextBox]::new();$passwordBox.Text=$account.Password;$passwordBox.ReadOnly=$true;$passwordBox.UseSystemPasswordChar=$true;$passwordBox.SetBounds(380,$y,220,27);$form.Controls.Add($passwordBox)
  $show=[System.Windows.Forms.CheckBox]::new();$show.Text='Show';$show.SetBounds(605,$y,65,27);$show.Add_CheckedChanged({$passwordBox.UseSystemPasswordChar=-not $show.Checked}.GetNewClosure());$form.Controls.Add($show)
  $y+=42
}
$clear = [System.Windows.Forms.Button]::new()
$clear.Text='Close and clear'
$clear.SetBounds(560,292,150,32)
$clear.Add_Click({$form.Close()})
$form.Controls.Add($clear)
[void]$form.ShowDialog()
foreach($control in $form.Controls){if($control -is [System.Windows.Forms.TextBox]){$control.Clear()}}
foreach($account in $accounts){$account.Password=$null}
$stdout=$null;$stderr=$null
