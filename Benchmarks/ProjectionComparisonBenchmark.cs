using System.Threading.Tasks;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Engines;
using BenchmarkDotNet.Jobs;
using Microsoft.Extensions.Hosting;
using IHost = Microsoft.Extensions.Hosting.IHost;

namespace Kafe.Benchmarks;

[MemoryDiagnoser]
[SimpleJob(RunStrategy.ColdStart, launchCount: 1, warmupCount: 0, iterationCount: 1)]
public class ProjectionComparisonBenchmark
{
    private IHost host = null!;

    [Params(ProjectionComparisonHost.Entity, ProjectionComparisonHost.Trickling)]
    public string Model { get; set; } = ProjectionComparisonHost.Entity;

    [GlobalSetup]
    public async Task Setup()
    {
        host = await ProjectionComparisonHost.StartHostAsync(Model);
    }


    [Benchmark]
    public Task RebuildPermissionProjection()
    {
        return ProjectionComparisonHost.RebuildPermissionProjectionAsync(host, Model);
    }


    [GlobalCleanup]
    public void Cleanup()
    {
        host.Dispose();
    }

}
