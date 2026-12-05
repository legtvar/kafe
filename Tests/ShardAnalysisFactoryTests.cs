using System;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Kafe.Diagnostics;
using Kafe.Media;
using Kafe.Media.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Kafe.Tests;

public sealed class ShardAnalysisFactoryTests
{
    [Fact]
    public async Task ShardAnalysisFactory_AllAnalyzersFail_AggregatesFailuresWithAnalyzerTypes()
    {
        using var provider = new ServiceCollection().BuildServiceProvider();
        var factory = CreateFactory(
            provider,
            [typeof(FirstFailingAnalyzer), typeof(SecondFailingAnalyzer)]);

        var result = await factory.Analyze(
            typeof(MediaInfo),
            new Uri("temp:///sample.ogg"),
            "application/ogg",
            "sample.ogg",
            TestContext.Current.CancellationToken);

        Assert.True(result.HasError);
        var aggregate = Assert.IsType<AggregateDiagnostic>(result.Diagnostic.Payload);
        Assert.Equal(2, aggregate.Inner.Length);
        AssertFailure(aggregate.Inner[0], typeof(FirstFailingAnalyzer), FirstFailingAnalyzer.ErrorMessage);
        AssertFailure(aggregate.Inner[1], typeof(SecondFailingAnalyzer), SecondFailingAnalyzer.ErrorMessage);
    }

    [Fact]
    public async Task ShardAnalysisFactory_EarlierFailureThenSuccess_ReportsWarningAndSuccessfulAnalysis()
    {
        using var provider = new ServiceCollection().BuildServiceProvider();
        var factory = CreateFactory(provider, [typeof(FirstFailingAnalyzer), typeof(SuccessfulAnalyzer)]);

        var result = await factory.Analyze(
            typeof(MediaInfo),
            new Uri("temp:///sample.ogg"),
            "application/ogg",
            "sample.ogg",
            TestContext.Current.CancellationToken);

        Assert.False(result.HasError);
        Assert.IsType<MediaInfo>(result.Value.Payload);
        Assert.Equal(".ogg", result.Value.FileExtension);
        Assert.Equal(typeof(SuccessfulAnalyzer).FullName, result.Value.ShardAnalyzerName);
        Assert.Equal(DiagnosticSeverity.Warning, result.Diagnostic.Severity);
        AssertFailure(result.Diagnostic, typeof(FirstFailingAnalyzer), FirstFailingAnalyzer.ErrorMessage);
    }

    private static ShardAnalysisFactory CreateFactory(
        IServiceProvider provider,
        ImmutableArray<Type> analyzerTypes)
    {
        var registry = new KafeTypeRegistry();
        registry.Register(new KafeTypeMetadata(
            KafeType: MediaMod.Types.Shard.Media,
            DotnetType: typeof(MediaInfo),
            DotnetTypeAliases: [],
            Title: MediaInfo.Title,
            Converter: null,
            Extension: new ShardPayloadTypeMetadata(analyzerTypes)));
        return new ShardAnalysisFactory(registry, provider);
    }

    private static void AssertFailure(
        Diagnostic diagnostic,
        Type expectedAnalyzerType,
        string expectedErrorMessage)
    {
        var wrapper = Assert.IsType<ShardAnalysisFailedDiagnostic>(diagnostic.Payload);
        Assert.Equal(expectedAnalyzerType, wrapper.AnalyzerType);
        var inner = Assert.IsType<MediaAnalysisFailedDiagnostic>(wrapper.Inner.Payload);
        Assert.Equal(expectedErrorMessage, inner.ErrorMessage);
    }

    private static MediaInfo CreateMediaInfo()
    {
        return new MediaInfo(
            ".ogg",
            "ogg",
            "application/ogg",
            123,
            TimeSpan.FromSeconds(1),
            128_000,
            [],
            [],
            []);
    }

    private sealed class FirstFailingAnalyzer : IShardAnalyzer
    {
        public const string ErrorMessage = "First media analysis error.";

        public ValueTask<Err<ShardAnalysis>> Analyze(
            ShardAnalyzerContext context,
            CancellationToken token = default)
        {
            return ValueTask.FromResult(Err.Fail<ShardAnalysis>(
                new MediaAnalysisFailedDiagnostic(ErrorMessage)));
        }
    }

    private sealed class SecondFailingAnalyzer : IShardAnalyzer
    {
        public const string ErrorMessage = "Second media analysis error.";

        public ValueTask<Err<ShardAnalysis>> Analyze(
            ShardAnalyzerContext context,
            CancellationToken token = default)
        {
            return ValueTask.FromResult(Err.Fail<ShardAnalysis>(
                new MediaAnalysisFailedDiagnostic(ErrorMessage)));
        }
    }

    private sealed class SuccessfulAnalyzer : IShardAnalyzer
    {
        public ValueTask<Err<ShardAnalysis>> Analyze(
            ShardAnalyzerContext context,
            CancellationToken token = default)
        {
            return ValueTask.FromResult(Err.Succeed(
                new ShardAnalysis(CreateMediaInfo(), ".ogg")));
        }
    }
}
