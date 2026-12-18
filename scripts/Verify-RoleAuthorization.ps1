$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Net.Http
$handler = [System.Net.Http.HttpClientHandler]::new()
$handler.ServerCertificateCustomValidationCallback = [System.Net.Http.HttpClientHandler]::DangerousAcceptAnyServerCertificateValidator
$client = [System.Net.Http.HttpClient]::new($handler)
try {
  $response = $client.GetAsync('https://localhost:7292/api/dev/authorization/seeded-role-matrix').GetAwaiter().GetResult()
  if (-not $response.IsSuccessStatusCode) { throw "Role authorization matrix failed: $($response.StatusCode)" }
  $rows = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json
  $expected = @{
    'admin@rafeeq.test' = 'Admin'
    'donor@rafeeq.test' = 'Donor'
    'organization@rafeeq.test' = 'Organization Manager'
    'finance@rafeeq.test' = 'Finance Manager'
  }
  if ($rows.Count -ne 4) { throw "Expected four seeded role fixtures; received $($rows.Count)." }
  foreach ($row in $rows) {
    $role = $expected[$row.email]
    if (-not $role -or $row.assignedRole -ne $role) { throw "Unexpected database role for $($row.email)." }
    foreach ($target in $expected.Values) {
      $allowed = [bool]$row.authorization.$target
      if ($allowed -ne ($target -eq $role)) { throw "Authorization mismatch for $($row.email) against $target." }
    }
    Write-Host "PASS: $($row.email) is authorized only for $role routes." -ForegroundColor Green
  }
  Write-Host 'All four single-role authorization checks passed.' -ForegroundColor Green
} finally { $client.Dispose(); $handler.Dispose() }
