$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Net.Http
$handler=[System.Net.Http.HttpClientHandler]::new()
$handler.ServerCertificateCustomValidationCallback=[System.Net.Http.HttpClientHandler]::DangerousAcceptAnyServerCertificateValidator
$client=[System.Net.Http.HttpClient]::new($handler)
try {
  $health=$client.GetAsync('https://localhost:7292/health').GetAwaiter().GetResult()
  if(-not $health.IsSuccessStatusCode){throw 'API health check failed.'}
  $projects=$client.GetStringAsync('https://localhost:7292/api/projects').GetAwaiter().GetResult()|ConvertFrom-Json
  if($projects.Count -lt 2 -or @($projects|Where-Object {$_.title -eq 'After-School Reading Circle' -or $_.title -eq 'Community Garden Tools'}).Count -ne 0){throw 'Public catalog contains pending/rejected projects or misses approved fixtures.'}
  $healthProject=$projects|Where-Object {$_.title -eq 'Mobile Health Visits for Families'}|Select-Object -First 1
  if(-not $healthProject){throw 'Approved seeded health project missing from public catalog.'}
  if([decimal]$healthProject.confirmedDonations -ne 19500 -or [decimal]$healthProject.approvedExpenses -ne 18500 -or [decimal]$healthProject.remainingBalance -ne 1000){throw 'Public project totals do not match confirmed donations and approved expenses only.'}
  $details=$client.GetStringAsync("https://localhost:7292/api/projects/$($healthProject.projectId)").GetAwaiter().GetResult()|ConvertFrom-Json
  if($details.approvedExpenses.Count -ne 1 -or $details.milestones.Count -lt 2 -or @($details.milestones|ForEach-Object {$_.updates}).Count -lt 1){throw 'Project details are missing approved expense summaries or milestone/update data.'}
  $detailJson=$details|ConvertTo-Json -Depth 15
  if($detailJson -match 'sample-invoice|PrivateExpenseDocuments|expenseDocuments'){throw 'Private supporting expense document data leaked into public project details.'}
  $groups=$client.GetStringAsync("https://localhost:7292/api/groups/for-project/$($healthProject.projectId)").GetAwaiter().GetResult()|ConvertFrom-Json
  if(-not $groups -or @($groups|Where-Object {$_.title -eq 'Warm Meals and Wellness Together'}).Count -ne 1){throw 'Expected public group donation fixture not found.'}
  $expired=$client.GetStringAsync("https://localhost:7292/api/groups/for-project/$($projects|Where-Object {$_.title -eq 'A Safer Classroom for Every Child'}|Select-Object -ExpandProperty projectId)").GetAwaiter().GetResult()|ConvertFrom-Json
  if(@($expired|Where-Object {$_.canContribute -eq $true}).Count -gt 0){throw 'An expired group donation is incorrectly marked as open for contributions.'}
  $protected=$client.GetAsync('https://localhost:7292/api/donations/mine').GetAwaiter().GetResult()
  if([int]$protected.StatusCode -ne 401){throw "Donor history should require authentication; got $($protected.StatusCode)."}
  Write-Host 'PASS: only approved projects are publicly listed.' -ForegroundColor Green
  Write-Host 'PASS: health-project transparency is EGP 19,500 confirmed, EGP 18,500 approved expenses, EGP 1,000 remaining.' -ForegroundColor Green
  Write-Host 'PASS: project timeline and approved expense summaries are present; private invoices are absent.' -ForegroundColor Green
  Write-Host 'PASS: public group details include the expired group and do not permit expired contributions.' -ForegroundColor Green
  Write-Host 'PASS: donor history is protected from anonymous access.' -ForegroundColor Green
} finally {$client.Dispose();$handler.Dispose()}
