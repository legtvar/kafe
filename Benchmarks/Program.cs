using System.Linq;
using System.Threading.Tasks;
using BenchmarkDotNet.Running;
using Kafe.Benchmarks;

if (args.Contains("--prepare"))
{
    await ProjectionComparisonHost.PrepareDatabaseAsync(ProjectionComparisonHost.Entity);
    await ProjectionComparisonHost.PrepareDatabaseAsync(ProjectionComparisonHost.Trickling);
    return;
}
if (args.Contains("--validate-only"))
{
    ProjectionComparisonValidation.ValidateIdenticalDocuments();
    return;
}
if (args.Contains("--rebuild-only"))
{
    BenchmarkRunner.Run<ProjectionComparisonBenchmark>();
    return;
}

await ProjectionComparisonHost.PrepareDatabaseAsync(ProjectionComparisonHost.Entity);
await ProjectionComparisonHost.PrepareDatabaseAsync(ProjectionComparisonHost.Trickling);
BenchmarkRunner.Run<ProjectionComparisonBenchmark>();
ProjectionComparisonValidation.ValidateIdenticalDocuments();
