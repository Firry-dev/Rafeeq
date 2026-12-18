[CmdletBinding()]
param(
  [ValidateRange(1,1000)][int]$RequestsPerEndpoint=50,
  [ValidateRange(1,100)][int]$Concurrency=10
)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Net.Http
$handler=[System.Net.Http.HttpClientHandler]::new()
$handler.ServerCertificateCustomValidationCallback=[System.Net.Http.HttpClientHandler]::DangerousAcceptAnyServerCertificateValidator
$client=[System.Net.Http.HttpClient]::new($handler)
$client.Timeout=[TimeSpan]::FromSeconds(30)
try{
  foreach($path in @('/health','/api/projects')){
    $batchSizes=[System.Collections.Generic.List[double]]::new()
    $statuses=[System.Collections.Generic.List[int]]::new()
    $remaining=$RequestsPerEndpoint
    while($remaining -gt 0){
      $batch=[Math]::Min($Concurrency,$remaining)
      $tasks=[System.Collections.Generic.List[System.Threading.Tasks.Task[System.Net.Http.HttpResponseMessage]]]::new()
      for($i=0;$i -lt $batch;$i++){$tasks.Add($client.GetAsync("https://localhost:7292$path"))}
      $timer=[Diagnostics.Stopwatch]::StartNew()
      $responses=[System.Threading.Tasks.Task]::WhenAll($tasks.ToArray()).GetAwaiter().GetResult()
      $timer.Stop();$batchSizes.Add($timer.Elapsed.TotalMilliseconds)
      foreach($response in $responses){$statuses.Add([int]$response.StatusCode);$response.Dispose()}
      foreach($task in $tasks){$task.Dispose()}
      $remaining-=$batch
    }
    if(@($statuses|Where-Object{$_ -ne 200}).Count){$distribution=($statuses|Group-Object|ForEach-Object{"$($_.Name)=$($_.Count)"})-join ', ';throw "Read-only API smoke load returned non-200 statuses for $path ($distribution)."}
    $ordered=@($batchSizes|Sort-Object);$p95Index=[Math]::Min($ordered.Count-1,[Math]::Ceiling($ordered.Count*0.95)-1)
    $total=($batchSizes|Measure-Object -Sum).Sum
    Write-Host ("PASS {0}: {1} responses, batches up to {2}, total {3:N0} ms, p95 batch {4:N0} ms; all HTTP 200." -f $path,$statuses.Count,$Concurrency,$total,$ordered[$p95Index]) -ForegroundColor Green
  }
}finally{$client.Dispose();$handler.Dispose()}
