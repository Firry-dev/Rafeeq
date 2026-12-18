[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
$root=(Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$env:DOTNET_CLI_HOME=Join-Path $root '.dotnet-cli';$env:NUGET_PACKAGES=Join-Path $root '.nuget\packages';$env:ASPNETCORE_ENVIRONMENT='Development';$env:Paymob__Mode='Sandbox';$env:Paymob__IntegrationId='17';$env:Paymob__HmacSecret='internal-automated-webhook-test-secret-only'
$project=Join-Path $root 'Backend\Rafeeq.API\Rafeeq.API.csproj'
$apiBase='https://localhost:7293'
$dbName='RafeeqWorkflowTest_'+[guid]::NewGuid().ToString('N')
$vaultPath=Join-Path $env:TEMP ($dbName+'.credentials.protected')
$emailPath=Join-Path $env:TEMP ($dbName+'.emails.protected')
$testSecretPath=Join-Path $env:TEMP ($dbName+'.donation-test-secret.protected')
$backupPath=Join-Path $env:TEMP ($dbName+'.bak')
$env:ConnectionStrings__DefaultConnection="Server=(localdb)\MSSQLLocalDB;Database=$dbName;Trusted_Connection=True;TrustServerCertificate=True"
$env:DevelopmentCredentialVault__Path=$vaultPath
$env:DevelopmentEmailVault__Path=$emailPath
$env:DevelopmentDonationTestVault__Path=$testSecretPath
$apiProcess=$null;$apiStdoutTask=$null;$apiStderrTask=$null;$client=$null;$handler=$null;$vaultOutput=$null;$databaseCreated=$false
$script:csrfToken=$null
function Invoke-SetupProcess([string[]]$arguments){
  $info=[System.Diagnostics.ProcessStartInfo]::new();$info.FileName='dotnet';$info.Arguments=($arguments -join ' ');$info.WorkingDirectory=$root;$info.UseShellExecute=$false;$info.CreateNoWindow=$true;$info.RedirectStandardOutput=$true;$info.RedirectStandardError=$true
  $process=[System.Diagnostics.Process]::new();$process.StartInfo=$info
  if(-not $process.Start()){throw 'Could not launch Development database setup.'}
  $out=$process.StandardOutput.ReadToEndAsync();$err=$process.StandardError.ReadToEndAsync();$process.WaitForExit();$stdout=$out.GetAwaiter().GetResult();$stderr=$err.GetAwaiter().GetResult()
  if($process.ExitCode -ne 0){throw "Development test database setup failed. $($stderr.Trim())"}
  return $stdout
}
function Get-CsrfToken {
  if($script:csrfToken){return $script:csrfToken}
  $r=$client.GetAsync("$apiBase/api/auth/csrf").GetAwaiter().GetResult()
  if(-not $r.IsSuccessStatusCode){throw 'CSRF token could not be obtained.'}
  $script:csrfToken=($r.Content.ReadAsStringAsync().GetAwaiter().GetResult()|ConvertFrom-Json).requestToken
  return $script:csrfToken
}
function Invoke-Api([string]$method,[string]$path,$body=$null,[switch]$WithCsrf,[string]$TestSecret,[string]$IdempotencyKey){
  $request=[System.Net.Http.HttpRequestMessage]::new([System.Net.Http.HttpMethod]::new($method),"$apiBase$path")
  if($null -ne $body){$json=ConvertTo-Json -InputObject $body -Depth 10 -Compress;$request.Content=[System.Net.Http.StringContent]::new($json,[System.Text.Encoding]::UTF8,'application/json')}
  if($WithCsrf){$request.Headers.TryAddWithoutValidation('X-CSRF-TOKEN',(Get-CsrfToken))|Out-Null}
  if($TestSecret){$request.Headers.TryAddWithoutValidation('X-Rafeeq-Local-Test-Secret',$TestSecret)|Out-Null}
  if($IdempotencyKey){$request.Headers.TryAddWithoutValidation('Idempotency-Key',$IdempotencyKey)|Out-Null}
  $response=$client.SendAsync($request).GetAwaiter().GetResult();$content=$response.Content.ReadAsStringAsync().GetAwaiter().GetResult();$data=$null
  if([int]$response.StatusCode -ge 500){$content='Server error response body suppressed to protect request credentials.'}
  if($content -and $response.Content.Headers.ContentType.MediaType -match 'json'){try{$data=$content|ConvertFrom-Json}catch{}}
  return [pscustomobject]@{Status=[int]$response.StatusCode;Data=$data;Text=$content}
}
function Invoke-ConcurrentApi([int]$count,[string]$path,$body,[string]$idempotencyKey){
  $token=Get-CsrfToken
  $tasks=[System.Collections.Generic.List[System.Threading.Tasks.Task[System.Net.Http.HttpResponseMessage]]]::new()
  for($i=0;$i -lt $count;$i++){
    $request=[System.Net.Http.HttpRequestMessage]::new([System.Net.Http.HttpMethod]::Post,"$apiBase$path")
    $json=ConvertTo-Json -InputObject $body -Depth 10 -Compress
    $request.Content=[System.Net.Http.StringContent]::new($json,[System.Text.Encoding]::UTF8,'application/json')
    $request.Headers.TryAddWithoutValidation('X-CSRF-TOKEN',$token)|Out-Null
    $request.Headers.TryAddWithoutValidation('Idempotency-Key',$idempotencyKey)|Out-Null
    $tasks.Add($client.SendAsync($request))
  }
  $responses=[System.Threading.Tasks.Task]::WhenAll($tasks.ToArray()).GetAwaiter().GetResult()
  foreach($response in $responses){
    $content=$response.Content.ReadAsStringAsync().GetAwaiter().GetResult();$data=$null
    if($response.IsSuccessStatusCode){try{$data=$content|ConvertFrom-Json}catch{}}
    elseif([int]$response.StatusCode -ge 500){$content='Server error response body suppressed.'}
    [pscustomobject]@{Status=[int]$response.StatusCode;Data=$data;Text=$content}
    $response.Dispose()
  }
  foreach($task in $tasks){$task.Dispose()}
}
function Sign-In($email,$role,$route,$accounts){
  $result=Invoke-Api 'POST' '/api/auth/login' @{email=$email;password=$accounts[$email].Password;rememberMe=$false} -WithCsrf
  if($result.Status -ne 200 -or $result.Data.role -ne $role -or $result.Data.dashboardPath -ne $route){throw "Login or role routing check failed for $role."}
  $script:csrfToken=$null
  $me=Invoke-Api 'GET' '/api/auth/me'
  if($me.Status -ne 200 -or $me.Data.role -ne $role){throw "Authenticated identity check failed for $role (HTTP $($me.Status), observed role '$($me.Data.role)')."}
}
function Sign-Out {
  $result=Invoke-Api 'POST' '/api/auth/logout' @{} -WithCsrf
  if($result.Status -ne 200){throw 'CSRF-protected logout failed.'}
  $script:csrfToken=$null
}
function Demo-Sign-In($role,$route){
  $result=Invoke-Api 'POST' '/api/auth/demo-login' @{role=$role} -WithCsrf
  if($result.Status -ne 200 -or $result.Data.role -ne $role -or $result.Data.dashboardPath -ne $route){throw "Development one-click Identity sign-in failed for $role."}
  $script:csrfToken=$null
  $identity=Invoke-Api 'GET' '/api/auth/me'
  if($identity.Status -ne 200 -or $identity.Data.role -ne $role){throw "Development demo session did not receive the assigned $role role."}
  Sign-Out
  $anonymous=Invoke-Api 'GET' '/api/auth/me'
  if($anonymous.Status -ne 401){throw "Logout did not clear the $role demo session."}
}
function Get-DevelopmentMessage([string]$email,[string]$subject){
  $raw=Invoke-SetupProcess @('run','--no-build','--project',"`"$project`"",'--launch-profile','https','--','--show-development-email-inbox')
  foreach($line in ($raw -split "`r?`n")){
    if($line.StartsWith('RAFE_EQ_DEV_EMAIL:')){$message=$line.Substring('RAFE_EQ_DEV_EMAIL:'.Length)|ConvertFrom-Json;if($message.email -eq $email -and $message.subject -eq $subject){$raw=$null;return $message}}
  }
  $raw=$null;throw 'Expected Development email message was not found in the encrypted test inbox.'
}
function Get-VerificationLink([string]$body){
  $userId=$null
  if($body -match 'userId=([^&\s"<>]+)'){$userId=[Uri]::UnescapeDataString($Matches[1])}
  if($body -notmatch 'token=([^&\s"<>]+)'){throw 'Development email did not contain a verification/reset link.'}
  return @{UserId=$userId;Token=[Uri]::UnescapeDataString($Matches[1])}
}
function Get-InternalWebhookHmac($obj){
  $values=@([string]$obj.amount_cents,[string]$obj.created_at,[string]$obj.currency,([bool]$obj.error_occured).ToString().ToLowerInvariant(),([bool]$obj.has_parent_transaction).ToString().ToLowerInvariant(),[string]$obj.id,[string]$obj.integration_id,([bool]$obj.is_3d_secure).ToString().ToLowerInvariant(),([bool]$obj.is_auth).ToString().ToLowerInvariant(),([bool]$obj.is_capture).ToString().ToLowerInvariant(),([bool]$obj.is_refunded).ToString().ToLowerInvariant(),([bool]$obj.is_standalone_payment).ToString().ToLowerInvariant(),([bool]$obj.is_voided).ToString().ToLowerInvariant(),[string]$obj.order.id,[string]$obj.owner,([bool]$obj.pending).ToString().ToLowerInvariant(),[string]$obj.source_data.pan,[string]$obj.source_data.sub_type,[string]$obj.source_data.type,([bool]$obj.success).ToString().ToLowerInvariant())
  $algorithm=[System.Security.Cryptography.HMACSHA512]::new([System.Text.Encoding]::UTF8.GetBytes($env:Paymob__HmacSecret))
  try{return ([BitConverter]::ToString($algorithm.ComputeHash([System.Text.Encoding]::UTF8.GetBytes([string]::Concat($values)))).Replace('-','')).ToLowerInvariant()}finally{$algorithm.Dispose()}
}
try{
  if(-not (Get-Command sqllocaldb -ErrorAction SilentlyContinue)){throw 'SQL Server LocalDB is required.'}
  sqllocaldb start MSSQLLocalDB | Out-Null
  $dbNameExists=$false
  $setupOutput=Invoke-SetupProcess @('run','--no-build','--project',"`"$project`"",'--launch-profile','https','--','--setup-development')
  $databaseCreated=$true

  $env:ASPNETCORE_URLS=$apiBase
  $start=[System.Diagnostics.ProcessStartInfo]::new();$start.FileName='dotnet';$start.Arguments="run --no-build --no-launch-profile --project `"$project`"";$start.WorkingDirectory=$root;$start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
  $apiProcess=[System.Diagnostics.Process]::new();$apiProcess.StartInfo=$start
  if(-not $apiProcess.Start()){throw 'Could not start the isolated test API.'}
  $apiStdoutTask=$apiProcess.StandardOutput.ReadToEndAsync();$apiStderrTask=$apiProcess.StandardError.ReadToEndAsync()
  Start-Sleep -Seconds 3
  if($apiProcess.HasExited){throw 'The isolated test API exited during startup.'}

  $credentialOutput=Invoke-SetupProcess @('run','--no-build','--project',"`"$project`"",'--launch-profile','https','--','--show-development-test-credentials')
  $accounts=@{};$testSecret=$null
  foreach($line in ($credentialOutput -split "`r?`n")){
    if($line -match '^(Admin|Donor|Organization Manager|Finance Manager) \| (admin@test\.com|donor@test\.com|org@test\.com|finance@test\.com) \| (.+)$'){$accounts[$Matches[2]]=[pscustomobject]@{Role=$Matches[1];Password=$Matches[3]}}
    if($line -match '^DONATION_TEST_SECRET \| (.+)$'){$testSecret=$Matches[1]}
  }
  if($accounts.Count -ne 4 -or -not $testSecret){throw 'Isolated test account credentials or local donation testing secret were not provisioned into protected storage.'}

  Add-Type -AssemblyName System.Net.Http
  $handler=[System.Net.Http.HttpClientHandler]::new();$handler.ServerCertificateCustomValidationCallback=[System.Net.Http.HttpClientHandler]::DangerousAcceptAnyServerCertificateValidator
  $client=[System.Net.Http.HttpClient]::new($handler);$client.DefaultRequestHeaders.TryAddWithoutValidation('Origin','http://localhost:5500')|Out-Null

  $public=Invoke-Api 'GET' '/api/projects'
  if($public.Status -ne 200 -or @($public.Data|Where-Object {$_.title -in @('After-School Reading Circle','Community Garden Tools')}).Count){throw 'Project catalog exposes a pending or rejected project.'}
  $health=$public.Data|Where-Object {$_.title -eq 'Mobile Health Visits for Families'}|Select-Object -First 1
  if(-not $health -or [decimal]$health.confirmedDonations -ne 19500 -or [decimal]$health.approvedExpenses -ne 18500 -or [decimal]$health.remainingBalance -ne 1000){throw 'Confirmed/approved financial calculations are incorrect.'}
  $anonymousDonor=Invoke-Api 'GET' '/api/donor/dashboard'
  if($anonymousDonor.Status -ne 401){throw 'Anonymous access to donor dashboard was not rejected.'}
  Write-Host 'PASS: public project visibility, real seeded summaries, and anonymous dashboard restriction.' -ForegroundColor Green
  $demoOptions=Invoke-Api 'GET' '/api/auth/demo-login/options'
  if($demoOptions.Status -ne 200 -or @($demoOptions.Data.roles).Count -ne 4){throw 'Development demo-login role options are missing or incomplete.'}
  Demo-Sign-In 'Admin' '/admin/dashboard.html'
  Demo-Sign-In 'Donor' '/donor/dashboard.html'
  Demo-Sign-In 'Organization Manager' '/organization/dashboard.html'
  Demo-Sign-In 'Finance Manager' '/finance/dashboard.html'
  $invalidDemoRole=Invoke-Api 'POST' '/api/auth/demo-login' @{role='Super Admin'} -WithCsrf
  if($invalidDemoRole.Status -ne 400){throw 'Development demo-login accepted an unsupported role.'}
  Write-Host 'PASS: one-click demo sign-in, assigned Identity roles, role switching, logout, and invalid-role rejection.' -ForegroundColor Green

  Sign-In 'admin@rafeeq.test' 'Admin' '/admin/dashboard.html' $accounts
  $adminDenied=Invoke-Api 'GET' '/api/donor/dashboard'
  if($adminDenied.Status -ne 403){throw 'Admin was not denied Donor-only dashboard access.'}
  Sign-Out;Write-Host 'PASS: Admin Identity login and Donor-role denial.' -ForegroundColor Green

  Sign-In 'finance@rafeeq.test' 'Finance Manager' '/finance/dashboard.html' $accounts
  $financeDenied=Invoke-Api 'GET' '/api/donor/dashboard'
  if($financeDenied.Status -ne 403){throw 'Finance Manager was not denied Donor-only dashboard access.'}
  Sign-Out;Write-Host 'PASS: Finance Manager Identity login and Donor-role denial.' -ForegroundColor Green

  Sign-In 'organization@rafeeq.test' 'Organization Manager' '/organization/dashboard.html' $accounts
  $orgGroupDenied=Invoke-Api 'POST' "/api/groups/for-project/$($health.projectId)" @{title='Permission check group';description='Role test';targetAmount=20;startDate=[DateTimeOffset]::UtcNow.ToString('o');endDate=[DateTimeOffset]::UtcNow.AddDays(1).ToString('o')} -WithCsrf
  if($orgGroupDenied.Status -ne 403){throw 'Organization Manager was not denied donor-only Group Donation creation.'}
  Sign-Out;Write-Host 'PASS: Organization Manager Identity login and donor-only operation denial.' -ForegroundColor Green

  Sign-In 'donor@rafeeq.test' 'Donor' '/donor/dashboard.html' $accounts
  $seedHistory=Invoke-Api 'GET' '/api/donations/mine'
  $paymentDonation=$seedHistory.Data|Where-Object {$_.status -eq 'Pending'}|Select-Object -First 1
  if(-not $paymentDonation){throw 'No seeded Pending donation was available for the Sandbox configuration check.'}
  $paymentKey=Invoke-Api 'GET' "/api/payments/paymob/idempotency-key?donationId=$($paymentDonation.donationId)"
  if($paymentKey.Status -ne 200){throw 'Development Sandbox did not issue a backend payment-attempt idempotency key.'}
  $missingProviderCredentials=Invoke-Api 'POST' '/api/payments/paymob/start' @{donationId=$paymentDonation.donationId} -WithCsrf -IdempotencyKey $paymentKey.Data.idempotencyKey
  $historyAfterUnavailableCheckout=Invoke-Api 'GET' '/api/donations/mine'
  $paymentDonationAfter=$historyAfterUnavailableCheckout.Data|Where-Object {$_.donationId -eq $paymentDonation.donationId}|Select-Object -First 1
  if($missingProviderCredentials.Status -ne 503 -or @($paymentDonationAfter.paymentAttempts).Count -ne @($paymentDonation.paymentAttempts).Count){throw 'Missing Paymob Sandbox credentials created a payment attempt or were not reported as unavailable.'}
  $callbackObj=@{amount_cents='100';created_at='2026-01-01T00:00:00';currency='EGP';error_occured=$false;has_parent_transaction=$false;id='internal-test-tx';integration_id=17;is_3d_secure=$false;is_auth=$false;is_capture=$false;is_refunded=$false;is_standalone_payment=$true;is_voided=$false;order=@{id='internal-test-order'};owner=1;pending=$false;source_data=@{pan='0000';sub_type='MasterCard';type='card'};success=$true}
  $internalPayload=@{type='TRANSACTION';obj=$callbackObj}
  $invalidSignature=Invoke-Api 'POST' (('/api/webhooks/paymob?hmac=')+('0'*128)) $internalPayload
  $keyValues=@('100','2026-01-01T00:00:00','EGP','false','false','internal-test-tx','17','false','false','false','false','true','false','internal-test-order','1','false','0000','MasterCard','card','true')
  $hmacProvider=[System.Security.Cryptography.HMACSHA512]::new([System.Text.Encoding]::UTF8.GetBytes($env:Paymob__HmacSecret))
  try{$internalHmac=([BitConverter]::ToString($hmacProvider.ComputeHash([System.Text.Encoding]::UTF8.GetBytes([string]::Concat($keyValues)))).Replace('-','')).ToLowerInvariant()}finally{$hmacProvider.Dispose()}
  $validInternalSignature=Invoke-Api 'POST' "/api/webhooks/paymob?hmac=$internalHmac" $internalPayload
  if($invalidSignature.Status -ne 401 -or $validInternalSignature.Status -ne 404){throw 'Internal webhook HMAC checks failed: invalid signatures must be unauthorized and valid test signatures must reach unknown-order lookup.'}
  Write-Host 'PASS: internal synthetic webhook-signature checks and no-credential Sandbox guard; these tests do not represent Paymob-generated events.' -ForegroundColor Green
  $before=Invoke-Api 'GET' "/api/projects/$($health.projectId)/transparency"
  $missingDonationKey=Invoke-Api 'POST' '/api/donations' @{projectId=$health.projectId;amount=123.45;isAnonymous=$false} -WithCsrf
  if($missingDonationKey.Status -ne 400){throw 'Donation creation did not require a backend-issued idempotency key.'}
  $directKeyResponse=Invoke-Api 'GET' "/api/donations/idempotency-key?projectId=$($health.projectId)"
  $concurrentDirect=@(Invoke-ConcurrentApi 8 '/api/donations' @{projectId=$health.projectId;amount=123.45;isAnonymous=$false} $directKeyResponse.Data.idempotencyKey)
  $createdIds=@($concurrentDirect|Where-Object{$_.Data.donationId}|ForEach-Object{$_.Data.donationId}|Select-Object -Unique)
  if($concurrentDirect.Count -ne 8 -or @($concurrentDirect|Where-Object{$_.Status -notin @(200,201) -or -not $_.Data.donationId}).Count -gt 0 -or $createdIds.Count -ne 1){throw 'Concurrent requests with one direct-donation idempotency key produced errors or duplicate donations.'}
  $direct=$concurrentDirect|Select-Object -First 1
  Write-Host 'PASS: eight simultaneous identical donation requests produced one database donation.' -ForegroundColor Green
  if($direct.Status -notin @(200,201) -or $direct.Data.status -ne 'Pending'){throw 'Direct donation was not recorded as Pending.'}
  $internalOrder='internal-success-order-'+[guid]::NewGuid().ToString('N')
  $attemptId=0
  $attemptInsert="SET ANSI_NULLS ON; SET ANSI_PADDING ON; SET ANSI_WARNINGS ON; SET ARITHABORT ON; SET CONCAT_NULL_YIELDS_NULL ON; SET QUOTED_IDENTIFIER ON; SET NUMERIC_ROUNDABORT OFF; SET NOCOUNT ON; INSERT INTO dbo.DonationPaymentAttempt (DonationId,Provider,ProviderOrderReference,ProviderTransactionReference,PaymentStatus,IdempotencyKey,CreatedAt,UpdatedAt) OUTPUT INSERTED.PaymentAttemptId VALUES ($($direct.Data.donationId),N'PaymobSandbox',N'$internalOrder',NULL,N'Pending',N'internal:$([guid]::NewGuid().ToString('N'))',TODATETIMEOFFSET(SYSUTCDATETIME(),'+00:00'),TODATETIMEOFFSET(SYSUTCDATETIME(),'+00:00'))"
  $attemptIdOutput=& sqlcmd -S '(localdb)\MSSQLLocalDB' -E -d $dbName -h -1 -W -Q $attemptInsert 2>&1;$attemptInsertExit=$LASTEXITCODE
  if($attemptInsertExit -ne 0 -or -not [int]::TryParse(($attemptIdOutput -join '').Trim(),[ref]$attemptId)){$sqlMessage=($attemptIdOutput|Where-Object {$_ -match '^(Msg \d+|Sqlcmd:|Incorrect syntax|Invalid object|Cannot insert|Violation)' }|Select-Object -First 2)-join ' ';throw "Internal payment-attempt fixture could not be created in the isolated workflow database (sqlcmd $attemptInsertExit). $sqlMessage"}
  $callbackObj=@{amount_cents='12345';created_at='2026-01-01T00:00:00';currency='EGP';error_occured=$false;has_parent_transaction=$false;id='internal-success-tx-'+[guid]::NewGuid().ToString('N');integration_id=17;is_3d_secure=$false;is_auth=$true;is_capture=$true;is_refunded=$false;is_standalone_payment=$true;is_voided=$false;order=@{id=$internalOrder};owner=1;pending=$false;source_data=@{pan='0000';sub_type='MasterCard';type='card'};success=$true}
  $callbackPayload=@{type='TRANSACTION';obj=$callbackObj};$callbackHmac=Get-InternalWebhookHmac $callbackObj
  $callbackResult=Invoke-Api 'POST' "/api/webhooks/paymob?hmac=$callbackHmac" $callbackPayload
  $callbackRepeat=Invoke-Api 'POST' "/api/webhooks/paymob?hmac=$callbackHmac" $callbackPayload
  $attemptResult=Invoke-Api 'GET' "/api/payments/paymob/attempts/$attemptId"
  $donationAfterProviderSuccess=Invoke-Api 'GET' '/api/donations/mine'|ForEach-Object { $_.Data|Where-Object {$_.donationId -eq $direct.Data.donationId}|Select-Object -First 1 }
  if($callbackResult.Status -ne 200 -or $callbackResult.Data.paymentStatus -ne 'Succeeded' -or $callbackResult.Data.donationStatus -ne 'Pending' -or $callbackRepeat.Status -ne 200 -or -not $callbackRepeat.Data.duplicate -or $attemptResult.Data.paymentStatus -ne 'Succeeded' -or $donationAfterProviderSuccess.status -ne 'Pending'){throw 'Internal successful callback handling, duplicate idempotency, or donation/payment status separation failed.'}
  $tamperedPayload=@{type='TRANSACTION';obj=($callbackObj.Clone())};$tamperedPayload.obj.amount_cents='1';$tamperedHmac=Get-InternalWebhookHmac $tamperedPayload.obj
  $mismatchedAmount=Invoke-Api 'POST' "/api/webhooks/paymob?hmac=$tamperedHmac" $tamperedPayload
  if($mismatchedAmount.Status -ne 400){throw 'A correctly signed but mismatched transaction amount was not rejected.'}
  $internalFailOrder='internal-failure-order-'+[guid]::NewGuid().ToString('N')
  $failureAttemptId=0
  $failInsert="SET ANSI_NULLS ON; SET ANSI_PADDING ON; SET ANSI_WARNINGS ON; SET ARITHABORT ON; SET CONCAT_NULL_YIELDS_NULL ON; SET QUOTED_IDENTIFIER ON; SET NUMERIC_ROUNDABORT OFF; SET NOCOUNT ON; INSERT INTO dbo.DonationPaymentAttempt (DonationId,Provider,ProviderOrderReference,ProviderTransactionReference,PaymentStatus,IdempotencyKey,CreatedAt,UpdatedAt) OUTPUT INSERTED.PaymentAttemptId VALUES ($($direct.Data.donationId),N'PaymobSandbox',N'$internalFailOrder',NULL,N'Pending',N'internal:$([guid]::NewGuid().ToString('N'))',TODATETIMEOFFSET(SYSUTCDATETIME(),'+00:00'),TODATETIMEOFFSET(SYSUTCDATETIME(),'+00:00'))"
  $failureAttemptOutput=& sqlcmd -S '(localdb)\MSSQLLocalDB' -E -d $dbName -h -1 -W -Q $failInsert 2>&1;$failureInsertExit=$LASTEXITCODE
  if($failureInsertExit -ne 0 -or -not [int]::TryParse(($failureAttemptOutput -join '').Trim(),[ref]$failureAttemptId)){$sqlMessage=($failureAttemptOutput|Where-Object {$_ -match '^(Msg \d+|Sqlcmd:|Incorrect syntax|Invalid object|Cannot insert|Violation)' }|Select-Object -First 2)-join ' ';throw "Internal failed-payment fixture could not be created (sqlcmd $failureInsertExit). $sqlMessage"}
  $failureObj=$callbackObj.Clone();$failureObj.order=@{id=$internalFailOrder};$failureObj.id='internal-failure-tx-'+[guid]::NewGuid().ToString('N');$failureObj.is_auth=$false;$failureObj.is_capture=$false;$failureObj.success=$false
  $failureHmac=Get-InternalWebhookHmac $failureObj;$failureResponse=Invoke-Api 'POST' "/api/webhooks/paymob?hmac=$failureHmac" @{type='TRANSACTION';obj=$failureObj}
  $failureAttempt=Invoke-Api 'GET' "/api/payments/paymob/attempts/$failureAttemptId"
  if($failureResponse.Status -ne 200 -or $failureResponse.Data.paymentStatus -ne 'Failed' -or $failureResponse.Data.donationStatus -ne 'Pending' -or $failureAttempt.Data.paymentStatus -ne 'Failed'){throw 'Internal failure handling did not update only the payment-attempt status.'}
  Write-Host 'PASS: internal successful/failed callback status handling, nested HMAC, amount validation, duplicate webhook safety, and separation from Donation status. These are automated internal tests, not Paymob-generated outcomes.' -ForegroundColor Green
  $directRetry=Invoke-Api 'POST' '/api/donations' @{projectId=$health.projectId;amount=123.45;isAnonymous=$false} -WithCsrf -IdempotencyKey $directKeyResponse.Data.idempotencyKey
  if($directRetry.Status -ne 200 -or $directRetry.Data.donationId -ne $direct.Data.donationId){throw 'Repeated direct donation request created a duplicate instead of returning its original donation.'}
  $after=Invoke-Api 'GET' "/api/projects/$($health.projectId)/transparency"
  if([decimal]$before.Data.confirmedDonations -ne [decimal]$after.Data.confirmedDonations){throw 'Pending direct donation incorrectly changed the confirmed total.'}
  $invalidDonation=Invoke-Api 'POST' '/api/donations' @{projectId=$health.projectId;amount=0;isAnonymous=$false} -WithCsrf
  if($invalidDonation.Status -ne 400){throw 'Server-side donation amount validation did not reject zero.'}
  $statusNoSecret=Invoke-Api 'POST' "/api/dev/donation-status/$($direct.Data.donationId)" @{status='Confirmed'} -WithCsrf
  if($statusNoSecret.Status -ne 401){throw 'Development donation-status control was not protected by its local secret.'}
  $confirmedTest=Invoke-Api 'POST' "/api/dev/donation-status/$($direct.Data.donationId)" @{status='Confirmed'} -WithCsrf -TestSecret $testSecret
  if($confirmedTest.Status -ne 200 -or $confirmedTest.Data.status -ne 'Confirmed'){throw 'Protected Development status helper could not set a donation Confirmed.'}
  $confirmedSummary=Invoke-Api 'GET' "/api/projects/$($health.projectId)/transparency"
  if([decimal]$confirmedSummary.Data.confirmedDonations -ne ([decimal]$before.Data.confirmedDonations+123.45)){throw 'Development-confirmed donation did not update confirmed public totals.'}
  $rejectedTest=Invoke-Api 'POST' "/api/dev/donation-status/$($direct.Data.donationId)" @{status='Rejected'} -WithCsrf -TestSecret $testSecret
  if($rejectedTest.Status -ne 200 -or $rejectedTest.Data.status -ne 'Rejected'){throw 'Protected Development status helper could not set a donation Rejected.'}
  $rejectedSummary=Invoke-Api 'GET' "/api/projects/$($health.projectId)/transparency"
  if([decimal]$rejectedSummary.Data.confirmedDonations -ne [decimal]$before.Data.confirmedDonations){throw 'Rejected test donation remained in confirmed public totals.'}
  $follow=Invoke-Api 'POST' "/api/projects/$($health.projectId)/follow" @{} -WithCsrf
  if($follow.Status -ne 200){throw 'Donor could not follow an approved project.'}
  $projectDetails=Invoke-Api 'GET' "/api/projects/$($health.projectId)"
  if(-not $projectDetails.Data.isFollowed){throw 'Project follow association was not persisted.'}
  $start=[DateTimeOffset]::UtcNow.AddSeconds(-30).ToString('o');$end=[DateTimeOffset]::UtcNow.AddDays(2).ToString('o')
  $group=Invoke-Api 'POST' "/api/groups/for-project/$($health.projectId)" @{title='Phase 2 workflow test';description='Temporary isolated workflow test group';targetAmount=900;startDate=$start;endDate=$end} -WithCsrf
  if($group.Status -ne 201 -or $group.Data.shareUrl -notmatch 'group.html\?id='){throw "Donor group creation or share URL generation failed (HTTP $($group.Status)). $($group.Text)"}
  $groupPublic=Invoke-Api 'GET' "/api/groups/$($group.Data.groupDonationId)"
  if($groupPublic.Status -ne 200){throw 'Created group share page is not publicly readable.'}
  $contributionKey=Invoke-Api 'GET' "/api/groups/$($group.Data.groupDonationId)/contributions/idempotency-key"
  $contribution=Invoke-Api 'POST' "/api/groups/$($group.Data.groupDonationId)/contributions" @{amount=50;isAnonymous=$false} -WithCsrf -IdempotencyKey $contributionKey.Data.idempotencyKey
  if($contribution.Status -ne 200 -or $contribution.Data.status -ne 'Pending'){throw 'Group contribution was not recorded as Pending.'}
  $contributionRetry=Invoke-Api 'POST' "/api/groups/$($group.Data.groupDonationId)/contributions" @{amount=50;isAnonymous=$false} -WithCsrf -IdempotencyKey $contributionKey.Data.idempotencyKey
  if($contributionRetry.Status -ne 200 -or $contributionRetry.Data.donationId -ne $contribution.Data.donationId){throw 'Repeated group contribution request created a duplicate donation.'}
  $groupAfter=Invoke-Api 'GET' "/api/groups/$($group.Data.groupDonationId)"
  if([decimal]$groupAfter.Data.confirmedTotal -ne 0){throw 'Pending group contribution incorrectly changed confirmed group totals.'}
  $expiredProject=$public.Data|Where-Object {$_.title -eq 'A Safer Classroom for Every Child'}|Select-Object -First 1
  $expiredGroups=Invoke-Api 'GET' "/api/groups/for-project/$($expiredProject.projectId)"
  $expired=$expiredGroups.Data|Where-Object {$_.title -eq 'Classroom Reading Corner'}|Select-Object -First 1
  $expiredKey=Invoke-Api 'GET' "/api/groups/$($expired.groupDonationId)/contributions/idempotency-key"
  $spareKey=Invoke-Api 'GET' "/api/groups/$($group.Data.groupDonationId)/contributions/idempotency-key"
  $expiredPost=Invoke-Api 'POST' "/api/groups/$($expired.groupDonationId)/contributions" @{amount=10;isAnonymous=$false} -WithCsrf -IdempotencyKey $spareKey.Data.idempotencyKey
  if($expired.canContribute -or $expiredKey.Status -ne 409 -or $expiredPost.Status -ne 409){throw 'Expired group contribution was not blocked by backend validation.'}
  $dashboard=Invoke-Api 'GET' '/api/donor/dashboard'
  if($dashboard.Status -ne 200 -or [decimal]$dashboard.Data.confirmedTotal -ne 25000){throw 'Donor dashboard totals included pending data or missed recorded confirmed donations.'}
  Sign-Out
  Write-Host 'PASS: Donor direct donation, follows, group creation/share/contribution, expiration and validation.' -ForegroundColor Green
  Write-Host 'PASS: backend-issued donation idempotency keys replay the same direct donation and group contribution without duplicates.' -ForegroundColor Green
  Write-Host 'PASS: pending direct and group donations remained excluded from confirmed totals and progress.' -ForegroundColor Green

  Sign-In 'organization@rafeeq.test' 'Organization Manager' '/organization/dashboard.html' $accounts
  $orgDashboard=Invoke-Api 'GET' '/api/organization/dashboard'
  if($orgDashboard.Status -ne 200 -or -not $orgDashboard.Data.hasOrganization -or @($orgDashboard.Data.projects).Count -lt 1 -or @($orgDashboard.Data.projectSummaries).Count -lt 1 -or $null -eq $orgDashboard.Data.confirmedDonations){throw 'Organization dashboard did not return its own projects, funding progress, and milestone summary data.'}
  $ownedProject=$orgDashboard.Data.projects|Where-Object {$_.approvalStatus -eq 'Approved'}|Select-Object -First 1
  if(-not $ownedProject){throw 'Organization Manager fixture has no approved project to manage.'}
  $financeForbidden=Invoke-Api 'GET' '/api/finance/dashboard'
  if($financeForbidden.Status -ne 403){throw 'Organization Manager accessed Finance dashboard.'}
  $milestone=Invoke-Api 'POST' "/api/organization/projects/$($ownedProject.projectId)/milestones" @{title='Workflow test milestone';description='Created by isolated verification.';startDate=[DateTimeOffset]::UtcNow.AddMinutes(-1).ToString('o');dueDate=[DateTimeOffset]::UtcNow.AddDays(4).ToString('o');displayOrder=99} -WithCsrf
  if($milestone.Status -ne 201){throw "Organization Manager could not create an owned-project milestone (HTTP $($milestone.Status)). $($milestone.Text)"}
  $milestoneEdit=Invoke-Api 'PUT' "/api/organization/milestones/$($milestone.Data.milestoneId)" @{title='Edited workflow milestone';description='Updated by isolated verification.';startDate=[DateTimeOffset]::UtcNow.AddMinutes(-1).ToString('o');dueDate=[DateTimeOffset]::UtcNow.AddDays(5).ToString('o');displayOrder=100} -WithCsrf
  if($milestoneEdit.Status -ne 200 -or $milestoneEdit.Data.title -ne 'Edited workflow milestone'){throw 'Organization Manager could not edit its own project milestone.'}
  $statusChange=Invoke-Api 'PUT' "/api/organization/milestones/$($milestone.Data.milestoneId)/status" 'InProgress' -WithCsrf
  if($statusChange.Status -ne 200 -or $statusChange.Data.status -ne 'InProgress'){throw 'Organization Manager could not update milestone status.'}
  $update=Invoke-Api 'POST' "/api/organization/milestones/$($milestone.Data.milestoneId)/updates" @{description='Progress update created by isolated workflow verification.'} -WithCsrf
  if($update.Status -ne 201){throw 'Organization Manager could not publish an update for its milestone.'}
  $png=[Convert]::FromBase64String('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jS9sAAAAASUVORK5CYII=')
  $multipart=[System.Net.Http.MultipartFormDataContent]::new();$imageContent=[System.Net.Http.ByteArrayContent]::new($png);$imageContent.Headers.ContentType=[System.Net.Http.Headers.MediaTypeHeaderValue]::Parse('image/png');$multipart.Add($imageContent,'file','pixel.png');$multipart.Add([System.Net.Http.StringContent]::new('Verification milestone photo'),'caption')
  $mediaRequest=[System.Net.Http.HttpRequestMessage]::new([System.Net.Http.HttpMethod]::Post,"$apiBase/api/organization/updates/$($update.Data.updateId)/media");$mediaRequest.Content=$multipart;$mediaRequest.Headers.TryAddWithoutValidation('X-CSRF-TOKEN',(Get-CsrfToken))|Out-Null
  $mediaResponse=$client.SendAsync($mediaRequest).GetAwaiter().GetResult();$mediaText=$mediaResponse.Content.ReadAsStringAsync().GetAwaiter().GetResult();if([int]$mediaResponse.StatusCode -ne 201){throw "Organization Manager media upload failed (HTTP $([int]$mediaResponse.StatusCode))."};$mediaData=$mediaText|ConvertFrom-Json
  $publicMedia=Invoke-Api 'GET' $mediaData.fileUrl
  if($publicMedia.Status -ne 200){throw 'Published milestone media cannot be retrieved through its public media endpoint.'}
  $ownedExpenses=Invoke-Api 'GET' '/api/organization/expenses'
  $ownedDocId=$ownedExpenses.Data|ForEach-Object {$_.documents}|Where-Object {$_}|Select-Object -First 1 -ExpandProperty documentId
  if($ownedDocId){$ownedDoc=Invoke-Api 'GET' "/api/finance/documents/$ownedDocId";if($ownedDoc.Status -ne 200){throw 'Organization Manager could not retrieve its own private expense document.'}}
  $notOwner=Invoke-Api 'GET' '/api/organization/projects/2147483000/milestones'
  if($notOwner.Status -ne 404){throw 'Organization Manager received data for a project it does not own.'}
  $dateNow=[DateTimeOffset]::UtcNow.ToString('yyyy-MM-dd')
  $newProject=Invoke-Api 'POST' '/api/organization/projects' @{categoryId=$public.Data[0].categoryId;title='Isolated review workflow project';description='A sufficiently detailed project description created by the isolated test.';targetAmount=1000;coverImageUrl=$null;startDate=$dateNow+'T00:00:00Z';endDate=[DateTimeOffset]::UtcNow.AddDays(20).ToString('o')} -WithCsrf
  if($newProject.Status -ne 201){throw "Organization Manager project submission failed (HTTP $($newProject.Status)). $($newProject.Text)"}
  $rejectedProject=Invoke-Api 'POST' '/api/organization/projects' @{categoryId=$public.Data[0].categoryId;title='Isolated project rejection workflow';description='A sufficiently detailed second project for testing an Admin rejection decision.';targetAmount=1500;coverImageUrl=$null;startDate=$dateNow+'T00:00:00Z';endDate=[DateTimeOffset]::UtcNow.AddDays(25).ToString('o')} -WithCsrf
  if($rejectedProject.Status -ne 201){throw 'Organization Manager could not submit a second isolated project for rejection testing.'}
  $expenseForm=[System.Net.Http.MultipartFormDataContent]::new();$expenseForm.Add([System.Net.Http.StringContent]::new('Additional isolated expense for rejection workflow.'),'description');$expenseForm.Add([System.Net.Http.StringContent]::new('123.45'),'amount');$expenseForm.Add([System.Net.Http.StringContent]::new([DateTimeOffset]::UtcNow.ToString('o')),'expenseDate')
  $expenseRequest=[System.Net.Http.HttpRequestMessage]::new([System.Net.Http.HttpMethod]::Post,"$apiBase/api/organization/projects/$($ownedProject.projectId)/expenses");$expenseRequest.Content=$expenseForm;$expenseRequest.Headers.TryAddWithoutValidation('X-CSRF-TOKEN',(Get-CsrfToken))|Out-Null
  $expenseResponse=$client.SendAsync($expenseRequest).GetAwaiter().GetResult();$expenseText=$expenseResponse.Content.ReadAsStringAsync().GetAwaiter().GetResult();if([int]$expenseResponse.StatusCode -ne 201){throw 'Organization Manager could not submit a second isolated expense for rejection testing.'};$rejectionExpense=$expenseText|ConvertFrom-Json;$expenseResponse.Dispose();$expenseRequest.Dispose()
  Sign-Out;Write-Host 'PASS: Organization Manager dashboard, ownership checks, milestone/status/update/media upload, private documents, and pending project submission.' -ForegroundColor Green

  Sign-In 'admin@rafeeq.test' 'Admin' '/admin/dashboard.html' $accounts
  $adminDashboard=Invoke-Api 'GET' '/api/admin/dashboard'
  if($adminDashboard.Status -ne 200){throw 'Admin dashboard is unavailable.'}
  $organizationRows=Invoke-Api 'GET' '/api/admin/organizations'
  $pendingOrganization=$organizationRows.Data|Where-Object {$_.verificationStatus -eq 'Pending'}|Select-Object -First 1
  if(-not $pendingOrganization){throw 'Isolated Development data did not provide an organization awaiting Admin review.'}
  $organizationReview=Invoke-Api 'POST' "/api/admin/organizations/$($pendingOrganization.organizationId)/review" @{approved=$true} -WithCsrf
  $organizationRowsAfter=Invoke-Api 'GET' '/api/admin/organizations'
  $reviewedOrganization=$organizationRowsAfter.Data|Where-Object {$_.organizationId -eq $pendingOrganization.organizationId}|Select-Object -First 1
  if($organizationReview.Status -ne 200 -or $organizationReview.Data.verificationStatus -ne 'Approved' -or $reviewedOrganization.verificationStatus -ne 'Approved'){throw 'Admin organization approval was not persisted and returned by the review API.'}
  $adminDenied=Invoke-Api 'GET' '/api/finance/dashboard'
  if($adminDenied.Status -ne 403){throw 'Admin unexpectedly accessed Finance Manager dashboard.'}
  $reviewProject=Invoke-Api 'POST' "/api/admin/projects/$($newProject.Data.projectId)/review" @{approved=$true;reason=$null} -WithCsrf
  if($reviewProject.Status -ne 200 -or $reviewProject.Data.approvalStatus -ne 'Approved'){throw 'Admin could not approve the submitted project.'}
  $missingProjectReason=Invoke-Api 'POST' "/api/admin/projects/$($rejectedProject.Data.projectId)/review" @{approved=$false;reason=''} -WithCsrf
  $rejectProject=Invoke-Api 'POST' "/api/admin/projects/$($rejectedProject.Data.projectId)/review" @{approved=$false;reason='The proposal needs a clearer activity plan.'} -WithCsrf
  $adminProjects=Invoke-Api 'GET' '/api/admin/projects'
  $rejectedProjectRecord=$adminProjects.Data|Where-Object {$_.projectId -eq $rejectedProject.Data.projectId}|Select-Object -First 1
  if($missingProjectReason.Status -ne 400 -or $rejectProject.Status -ne 200 -or $rejectProject.Data.approvalStatus -ne 'Rejected' -or $rejectProject.Data.rejectionReason -ne 'The proposal needs a clearer activity plan.' -or $rejectedProjectRecord.approvalStatus -ne 'Rejected'){throw 'Admin project rejection did not enforce or persist a required reason.'}
  $visible=Invoke-Api 'GET' '/api/projects'
  if(@($visible.Data|Where-Object {$_.projectId -eq $newProject.Data.projectId}).Count -ne 1){throw 'Approved project did not become publicly visible.'}
  $category=Invoke-Api 'POST' '/api/admin/categories' @{name='Isolated test category';description='Category used by end-to-end verification.'} -WithCsrf
  if($category.Status -ne 201){throw 'Admin could not create a project category.'}
  $categoryEdit=Invoke-Api 'PUT' "/api/admin/categories/$($category.Data.categoryId)" @{name='Edited isolated category';description='Updated category for workflow verification.'} -WithCsrf
  if($categoryEdit.Status -ne 200 -or $categoryEdit.Data.name -ne 'Edited isolated category'){throw 'Admin could not edit a project category.'}
  $usedDelete=Invoke-Api 'DELETE' "/api/admin/categories/$($health.categoryId)" $null -WithCsrf
  if($usedDelete.Status -ne 409){throw 'Admin permanently deleted a category assigned to a project.'}
  $deactivated=Invoke-Api 'PUT' "/api/admin/categories/$($health.categoryId)/active" @{isActive=$false} -WithCsrf
  $inactiveCategories=Invoke-Api 'GET' '/api/categories'
  $existingProject=Invoke-Api 'GET' "/api/projects?categoryId=$($health.categoryId)"
  if($deactivated.Status -ne 200 -or @($inactiveCategories.Data|Where-Object {$_.categoryId -eq $health.categoryId}).Count -ne 0 -or @($existingProject.Data|Where-Object {$_.projectId -eq $health.projectId}).Count -ne 1){throw 'Category deactivation did not preserve existing projects while removing the category from new selections.'}
  $reactivated=Invoke-Api 'PUT' "/api/admin/categories/$($health.categoryId)/active" @{isActive=$true} -WithCsrf
  if($reactivated.Status -ne 200 -or -not $reactivated.Data.isActive){throw 'Admin could not reactivate a project category.'}
  $unusedOff=Invoke-Api 'PUT' "/api/admin/categories/$($category.Data.categoryId)/active" @{isActive=$false} -WithCsrf
  $unusedDelete=Invoke-Api 'DELETE' "/api/admin/categories/$($category.Data.categoryId)" $null -WithCsrf
  if($unusedOff.Status -ne 200 -or $unusedDelete.Status -ne 204){throw 'Admin could not deactivate and permanently delete an unused category.'}
  $logs=Invoke-Api 'GET' '/api/admin/audit-logs'
  if($logs.Status -ne 200 -or @($logs.Data|Where-Object {$_.action -eq 'OrganizationApproved'}).Count -lt 1 -or @($logs.Data|Where-Object {$_.action -eq 'ProjectRejected'}).Count -lt 1){throw 'Admin audit logs did not record organization and project review actions.'}
  Sign-Out;Write-Host 'PASS: Admin dashboard, project approval/publication, category management, audit log, and role denial.' -ForegroundColor Green

  Sign-In 'finance@rafeeq.test' 'Finance Manager' '/finance/dashboard.html' $accounts
  $financeDashboard=Invoke-Api 'GET' '/api/finance/dashboard'
  $pendingRows=Invoke-Api 'GET' '/api/finance/expenses?status=Pending'
  if($financeDashboard.Status -ne 200 -or @($pendingRows.Data).Count -lt 1 -or $financeDashboard.Data.approvedExpenseCount -lt 1 -or $financeDashboard.Data.rejectedExpenseCount -lt 1){throw 'Finance dashboard does not show seeded pending, approved, and rejected expense statistics.'}
  $docList=Invoke-Api 'GET' '/api/finance/expenses'
  $documentId=$docList.Data|ForEach-Object {$_.documents}|Where-Object {$_}|Select-Object -First 1 -ExpandProperty documentId
  if($documentId){$privateDoc=Invoke-Api 'GET' "/api/finance/documents/$documentId";if($privateDoc.Status -ne 200){throw 'Finance Manager could not access its authorized private expense document.'}}
  $expenseId=$pendingRows.Data[0].expenseId
  $deniedReview=Invoke-Api 'POST' "/api/finance/expenses/$expenseId/review" @{approved=$false;reason=''} -WithCsrf
  if($deniedReview.Status -ne 400){throw 'Finance expense rejection did not require a decision reason.'}
  $review=Invoke-Api 'POST' "/api/finance/expenses/$expenseId/review" @{approved=$true;reason=$null} -WithCsrf
  if($review.Status -ne 200 -or $review.Data.approvalStatus -ne 'Approved'){throw 'Finance Manager could not approve a pending expense.'}
  $rejectedExpense=Invoke-Api 'POST' "/api/finance/expenses/$($rejectionExpense.expenseId)/review" @{approved=$false;reason='The invoice does not itemize the purchased materials.'} -WithCsrf
  $financeHistory=Invoke-Api 'GET' '/api/finance/expenses'
  $rejectedExpenseRow=$financeHistory.Data|Where-Object {$_.expenseId -eq $rejectionExpense.expenseId}|Select-Object -First 1
  if($rejectedExpense.Status -ne 200 -or $rejectedExpense.Data.approvalStatus -ne 'Rejected' -or $rejectedExpense.Data.rejectionReason -ne 'The invoice does not itemize the purchased materials.' -or $rejectedExpenseRow.approvalStatus -ne 'Rejected'){throw 'Finance Manager rejection and history did not persist the required reason.'}
  $financeDashboardAfter=Invoke-Api 'GET' '/api/finance/dashboard'
  $rejectedSummary=Invoke-Api 'GET' "/api/projects/$($ownedProject.projectId)/transparency"
  if($financeDashboardAfter.Status -ne 200 -or $rejectedSummary.Status -ne 200 -or [decimal]$rejectedSummary.Data.approvedExpenses -ne 18500){throw 'Finance rejection affected the public approved-expense summary or financial dashboard failed.'}
  $financeDenied=Invoke-Api 'GET' '/api/admin/dashboard'
  if($financeDenied.Status -ne 403){throw 'Finance Manager accessed Admin dashboard.'}
  Sign-Out;Write-Host 'PASS: Finance review queue, private document access, approval, reason-required rejection and review history, approved-only public totals, and Admin-role denial.' -ForegroundColor Green

  Write-Host 'Running isolated Development registration activation and password-reset checks.' -ForegroundColor Cyan
  $lifecycleEmail='workflow-'+[guid]::NewGuid().ToString('N')+'@test.com'
  $lifecyclePassword='Aa1!'+[guid]::NewGuid().ToString('N')
  $register=Invoke-Api 'POST' '/api/auth/register' @{fullName='Lifecycle Verification';email=$lifecycleEmail;role='Donor';password=$lifecyclePassword} -WithCsrf
  $publicAdminRole=Invoke-Api 'POST' '/api/auth/register' @{fullName='Must Not Be Admin';email=('blocked-admin-'+[guid]::NewGuid().ToString('N')+'@test.com');role='Admin';password=$lifecyclePassword} -WithCsrf
  $publicFinanceRole=Invoke-Api 'POST' '/api/auth/register' @{fullName='Must Not Be Finance';email=('blocked-finance-'+[guid]::NewGuid().ToString('N')+'@test.com');role='Finance Manager';password=$lifecyclePassword} -WithCsrf
  if($register.Status -ne 200 -or $register.Data.role -ne 'Donor' -or $register.Data.dashboardPath -ne '/donor/dashboard.html' -or $publicAdminRole.Status -ne 400 -or $publicFinanceRole.Status -ne 400){throw 'Development registration did not confirm and sign in the Donor immediately, or restricted-role assignment behavior changed.'}
  $registrationIdentity=Invoke-Api 'GET' '/api/auth/me'
  if($registrationIdentity.Status -ne 200 -or $registrationIdentity.Data.email -ne $lifecycleEmail -or $registrationIdentity.Data.role -ne 'Donor'){throw 'New Development account did not receive an authenticated Identity session with its assigned role.'}
  $emailInboxOutput=Invoke-SetupProcess @('run','--no-build','--project',"`"$project`"",'--launch-profile','https','--','--show-development-email-inbox')
  foreach($emailLine in ($emailInboxOutput -split "`r?`n")){
    if($emailLine.StartsWith('RAFE_EQ_DEV_EMAIL:')){$emailRecord=$emailLine.Substring('RAFE_EQ_DEV_EMAIL:'.Length)|ConvertFrom-Json;if($emailRecord.email -eq $lifecycleEmail -and $emailRecord.subject -eq 'Verify your Rafeeq account'){throw 'Development registration unexpectedly sent a verification email.'}}
  }
  $emailInboxOutput=$null;$emailRecord=$null
  Sign-Out
  $loginAfterRegistration=Invoke-Api 'POST' '/api/auth/login' @{email=$lifecycleEmail;password=$lifecyclePassword;rememberMe=$false} -WithCsrf
  if($loginAfterRegistration.Status -ne 200 -or $loginAfterRegistration.Data.role -ne 'Donor'){throw 'New Development account could not sign in immediately after registration.'}
  $script:csrfToken=$null
  Sign-Out
  $forgot=Invoke-Api 'POST' '/api/auth/forgot-password' @{email=$lifecycleEmail} -WithCsrf
  if($forgot.Status -ne 200){throw 'Password recovery endpoint did not return its non-enumerating response.'}
  $resetMessage=Get-DevelopmentMessage $lifecycleEmail 'Reset your Rafeeq password';$resetLink=Get-VerificationLink $resetMessage.body
  $newLifecyclePassword='Bb2!'+[guid]::NewGuid().ToString('N')
  $reset=Invoke-Api 'POST' '/api/auth/reset-password' @{email=$lifecycleEmail;token=$resetLink.Token;newPassword=$newLifecyclePassword} -WithCsrf
  $oldPasswordLogin=Invoke-Api 'POST' '/api/auth/login' @{email=$lifecycleEmail;password=$lifecyclePassword;rememberMe=$false} -WithCsrf
  $newPasswordLogin=Invoke-Api 'POST' '/api/auth/login' @{email=$lifecycleEmail;password=$newLifecyclePassword;rememberMe=$false} -WithCsrf
  if($reset.Status -ne 200 -or $oldPasswordLogin.Status -ne 401 -or $newPasswordLogin.Status -ne 200){throw 'Password reset did not replace the prior password securely.'}
  $script:csrfToken=$null
  Sign-Out;$lifecyclePassword=$null;$newLifecyclePassword=$null;$resetMessage=$null;$resetLink=$null
  Write-Host 'PASS: Development registration activation and sign-in, no verification email, restricted Admin/Finance role assignment, and password recovery.' -ForegroundColor Green

  if(-not (Get-Command sqlcmd -ErrorAction SilentlyContinue)){throw 'SQL Server sqlcmd utility is required for the isolated backup/restore drill.'}
  $backupQuery="BACKUP DATABASE [$dbName] TO DISK = N'$backupPath' WITH COPY_ONLY"
  & sqlcmd -S '(localdb)\MSSQLLocalDB' -E -b -Q $backupQuery *> $null
  if($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $backupPath)){throw 'Backup of the isolated workflow database failed.'}
  Stop-Process -Id $apiProcess.Id -Force -ErrorAction SilentlyContinue;$apiProcess=$null
  $restoreQuery="ALTER DATABASE [$dbName] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; RESTORE DATABASE [$dbName] FROM DISK = N'$backupPath' WITH REPLACE, RECOVERY; ALTER DATABASE [$dbName] SET MULTI_USER"
  & sqlcmd -S '(localdb)\MSSQLLocalDB' -E -b -Q $restoreQuery *> $null
  if($LASTEXITCODE -ne 0){throw 'Restore of the isolated workflow database failed.'}
  $verifyQuery="SET NOCOUNT ON; SELECT COUNT(*) FROM dbo.AspNetUsers WHERE NormalizedEmail = N'$( $lifecycleEmail.ToUpperInvariant() )'"
  $restoredCount=& sqlcmd -S '(localdb)\MSSQLLocalDB' -E -d $dbName -h -1 -W -Q $verifyQuery 2>$null
  if($LASTEXITCODE -ne 0 -or ($restoredCount -join '').Trim() -ne '1'){throw "Restored isolated database identity verification failed (sqlcmd exit $LASTEXITCODE, row count '$($restoredCount -join '')')."}
  Write-Host 'PASS: SQL Server backup and restore drill on the isolated test database; verified sample identity data survived restore.' -ForegroundColor Green

  Write-Host 'All isolated role workflow and internal payment-security checks passed.' -ForegroundColor Green
}
catch {
  if($apiProcess -and -not $apiProcess.HasExited){Stop-Process -Id $apiProcess.Id -Force -ErrorAction SilentlyContinue}
  try{$logs=($apiStderrTask.GetAwaiter().GetResult()+"`n"+$apiStdoutTask.GetAwaiter().GetResult());$summary=$logs -split "`r?`n"|Where-Object {$_ -match 'Exception|failed|Unhandled|error' -and $_ -notmatch 'Cookie|Authorization|X-CSRF'}|Select-Object -Last 8;if($summary){Write-Host ('Sanitized API diagnostic: '+($summary -join ' '))}}catch{}
  throw
}
finally{
  if($client){$client.Dispose()};if($handler){$handler.Dispose()}
  if($apiProcess -and -not $apiProcess.HasExited){Stop-Process -Id $apiProcess.Id -Force -ErrorAction SilentlyContinue}
  if($accounts){foreach($account in $accounts.Values){$account.Password=$null};$accounts.Clear()}
  $testSecret=$null;$credentialOutput=$null;$vaultOutput=$null;$setupOutput=$null
  # Only the randomly named database created by this run is dropped; the persistent Development DB is untouched.
  if($databaseCreated -and (Get-Command sqlcmd -ErrorAction SilentlyContinue)){
    $dropQuery="IF DB_ID(N'$dbName') IS NOT NULL BEGIN ALTER DATABASE [$dbName] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$dbName]; END"
    try{& sqlcmd -S '(localdb)\MSSQLLocalDB' -C -E -b -Q $dropQuery *> $null}catch{Write-Warning 'The isolated workflow database cleanup failed; it did not target the persistent Development database.'}
  }
  if(Test-Path -LiteralPath $vaultPath){Remove-Item -LiteralPath $vaultPath -Force -ErrorAction SilentlyContinue}
  if(Test-Path -LiteralPath $emailPath){Remove-Item -LiteralPath $emailPath -Force -ErrorAction SilentlyContinue}
  if(Test-Path -LiteralPath $testSecretPath){Remove-Item -LiteralPath $testSecretPath -Force -ErrorAction SilentlyContinue}
  if(Test-Path -LiteralPath $backupPath){Remove-Item -LiteralPath $backupPath -Force -ErrorAction SilentlyContinue}
  Remove-Item Env:ConnectionStrings__DefaultConnection,Env:DevelopmentCredentialVault__Path,Env:DevelopmentEmailVault__Path,Env:DevelopmentDonationTestVault__Path,Env:Paymob__Mode,Env:Paymob__IntegrationId,Env:Paymob__HmacSecret,Env:ASPNETCORE_URLS -ErrorAction SilentlyContinue
}
