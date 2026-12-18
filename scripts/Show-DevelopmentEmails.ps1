[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
$root=(Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$env:DOTNET_CLI_HOME=Join-Path $root '.dotnet-cli';$env:NUGET_PACKAGES=Join-Path $root '.nuget\packages';$env:ASPNETCORE_ENVIRONMENT='Development'
$project=Join-Path $root 'Backend\Rafeeq.API\Rafeeq.API.csproj'
$start=[System.Diagnostics.ProcessStartInfo]::new();$start.FileName='dotnet';$start.Arguments="run --no-build --project `"$project`" --launch-profile https -- --show-development-email-inbox";$start.WorkingDirectory=$root;$start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
$process=[System.Diagnostics.Process]::new();$process.StartInfo=$start
if(-not $process.Start()){throw 'Could not read the encrypted Development email inbox.'}
$outTask=$process.StandardOutput.ReadToEndAsync();$errTask=$process.StandardError.ReadToEndAsync();$process.WaitForExit();$stdout=$outTask.GetAwaiter().GetResult();$stderr=$errTask.GetAwaiter().GetResult()
if($process.ExitCode -ne 0){throw "Could not read the encrypted email inbox. $($stderr.Trim())"}
Add-Type -AssemblyName System.Windows.Forms;Add-Type -AssemblyName System.Drawing
$emails=@()
foreach($line in ($stdout -split "`r?`n")){if($line.StartsWith('RAFE_EQ_DEV_EMAIL:')){$emails+=($line.Substring('RAFE_EQ_DEV_EMAIL:'.Length)|ConvertFrom-Json)}}
if(-not $emails.Count){[System.Windows.Forms.MessageBox]::Show('There are no Development email messages yet.','Rafeeq Development email inbox')|Out-Null;return}
$form=[System.Windows.Forms.Form]::new();$form.Text='Rafeeq Development email inbox';$form.StartPosition='CenterScreen';$form.Size=[System.Drawing.Size]::new(850,540);$form.MinimumSize=[System.Drawing.Size]::new(850,540);$form.Font=[System.Drawing.Font]::new('Segoe UI',10)
$list=[System.Windows.Forms.ListBox]::new();$list.SetBounds(15,15,250,440);$list.DisplayMember='Label';$form.Controls.Add($list)
$to=[System.Windows.Forms.TextBox]::new();$to.ReadOnly=$true;$to.SetBounds(280,15,535,28);$form.Controls.Add($to)
$subject=[System.Windows.Forms.TextBox]::new();$subject.ReadOnly=$true;$subject.SetBounds(280,52,535,28);$form.Controls.Add($subject)
$body=[System.Windows.Forms.TextBox]::new();$body.Multiline=$true;$body.ReadOnly=$true;$body.ScrollBars='Both';$body.WordWrap=$true;$body.SetBounds(280,90,535,365);$form.Controls.Add($body)
foreach($email in ($emails|Sort-Object sentAt -Descending)){$list.Items.Add([pscustomobject]@{Label="$($email.sentAt) · $($email.subject)";Message=$email})|Out-Null}
$list.Add_SelectedIndexChanged({if($list.SelectedItem){$m=$list.SelectedItem.Message;$to.Text=$m.email;$subject.Text=$m.subject;$body.Text=$m.body}})
$clear=[System.Windows.Forms.Button]::new();$clear.Text='Close and clear';$clear.SetBounds(665,465,150,32);$clear.Add_Click({$body.Clear();$to.Clear();$subject.Clear();$form.Close()});$form.Controls.Add($clear)
$list.SelectedIndex=0;[void]$form.ShowDialog();$stdout=$null;$stderr=$null;foreach($email in $emails){$email.body=$null}
