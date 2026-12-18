[CmdletBinding()]
param(
  [ValidateRange(2,30)][int]$DurationMinutes=10,
  [ValidateRange(1,20)][int]$ConcurrencyPerEndpoint=5,
  [ValidateRange(2,60)][int]$CycleSeconds=5
)
$ErrorActionPreference='Stop'
Add-Type -ReferencedAssemblies 'System.Net.Http' -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;

public sealed class RafeeqLoadSample
{
    public string Path { get; set; }
    public int Status { get; set; }
    public double Milliseconds { get; set; }
}

public static class RafeeqSustainedLoad
{
    private static async Task<RafeeqLoadSample> SendAsync(HttpClient client, string path)
    {
        var timer = Stopwatch.StartNew();
        try
        {
            using (var response = await client.GetAsync("https://localhost:7292" + path))
                return new RafeeqLoadSample { Path = path, Status = (int)response.StatusCode, Milliseconds = timer.Elapsed.TotalMilliseconds };
        }
        catch
        {
            return new RafeeqLoadSample { Path = path, Status = 0, Milliseconds = timer.Elapsed.TotalMilliseconds };
        }
    }

    public static async Task<RafeeqLoadSample[]> RunAsync(int durationMinutes, int concurrencyPerEndpoint, int cycleSeconds)
    {
        var handler = new HttpClientHandler();
        handler.ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator;
        using (var client = new HttpClient(handler))
        {
            client.Timeout = TimeSpan.FromSeconds(20);
            var samples = new List<RafeeqLoadSample>();
            var paths = new[] { "/health", "/api/projects" };
            var overall = Stopwatch.StartNew();
            var duration = TimeSpan.FromMinutes(durationMinutes);
            var cycle = TimeSpan.FromSeconds(cycleSeconds);
            var lastProgress = 0;
            while (overall.Elapsed < duration)
            {
                var cycleTimer = Stopwatch.StartNew();
                var tasks = paths.SelectMany(path => Enumerable.Range(0, concurrencyPerEndpoint)
                    .Select(_ => SendAsync(client, path))).ToArray();
                samples.AddRange(await Task.WhenAll(tasks));
                var minute = (int)overall.Elapsed.TotalMinutes;
                if (minute > lastProgress)
                {
                    lastProgress = minute;
                    Console.WriteLine("SUSTAINED_PROGRESS minutes=" + minute + " samples=" + samples.Count);
                }
                var remaining = cycle - cycleTimer.Elapsed;
                if (remaining > TimeSpan.Zero) await Task.Delay(remaining);
            }
            return samples.ToArray();
        }
    }
}
'@

$client=[System.Net.Http.HttpClient]::new()
try{
  $baseStatus=$client.GetAsync('http://localhost:5500/').GetAwaiter().GetResult().StatusCode
  if([int]$baseStatus -ne 200){throw 'Frontend host is not reachable; start the local application first.'}
}finally{$client.Dispose()}
$secondsPerMinute=[double]$ConcurrencyPerEndpoint*2*60/$CycleSeconds
if($secondsPerMinute -ge 180){throw 'The configured request rate would reach the API’s global limiter; lower concurrency or increase cycle seconds.'}
Write-Host ("Starting {0}-minute read-only sustained load: {1} concurrent requests per endpoint every {2} seconds (~{3:N0} requests/minute, below the configured global limiter)." -f $DurationMinutes,$ConcurrencyPerEndpoint,$CycleSeconds,$secondsPerMinute) -ForegroundColor Cyan
$started=[DateTimeOffset]::UtcNow
$samples=[RafeeqSustainedLoad]::RunAsync($DurationMinutes,$ConcurrencyPerEndpoint,$CycleSeconds).GetAwaiter().GetResult()
$elapsed=[DateTimeOffset]::UtcNow-$started
foreach($path in @('/health','/api/projects')){
  $current=@($samples|Where-Object{$_.Path -eq $path})
  $latencies=@($current|ForEach-Object{$_.Milliseconds}|Sort-Object)
  $failures=@($current|Where-Object{$_.Status -ne 200})
  if(-not $latencies.Count){throw "No requests completed for $path."}
  $p50=$latencies[[int][Math]::Floor(($latencies.Count-1)*0.50)]
  $p95=$latencies[[int][Math]::Floor(($latencies.Count-1)*0.95)]
  $max=$latencies[-1]
  $throughput=$current.Count/$elapsed.TotalSeconds
  Write-Host ("{0}: requests={1}, errors={2}, throughput={3:N2}/s, p50={4:N1}ms, p95={5:N1}ms, max={6:N1}ms." -f $path,$current.Count,$failures.Count,$throughput,$p50,$p95,$max) -ForegroundColor $(if($failures.Count){'Red'}else{'Green'})
  if($failures.Count){$dist=($failures|Group-Object Status|ForEach-Object{"$($_.Name)=$($_.Count)"})-join ', ';Write-Host "  Non-200 HTTP status counts: $dist" -ForegroundColor Red}
}
Write-Host ("Completed {0:N0} read-only requests over {1:N1} minutes. Results are descriptive measurements; the SRS defines no numeric latency or load acceptance threshold." -f $samples.Count,$elapsed.TotalMinutes) -ForegroundColor Cyan
if(@($samples|Where-Object{$_.Status -ne 200}).Count){throw 'Sustained load returned non-200 responses; see the status counts above.'}
