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
    public async Task ShardAnalysisFactory_AllAnalyzersFail_ReturnsIncompleteDiagnosticWithAnalyzerFailures()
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
        var diagnostic = Assert.IsType<Diagnostic>(result.Diagnostic);
        var incomplete = Assert.IsType<ShardAnalysisIncompleteDiagnostic>(diagnostic.Payload);
        Assert.Equal(typeof(MediaInfo), incomplete.ShardType);
        Assert.Equal(2, diagnostic.Children.Length);
        AssertFailure(diagnostic.Children[0], typeof(FirstFailingAnalyzer), FirstFailingAnalyzer.ErrorMessage);
        AssertFailure(diagnostic.Children[1], typeof(SecondFailingAnalyzer), SecondFailingAnalyzer.ErrorMessage);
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
        var diagnostic = Assert.IsType<Diagnostic>(result.Diagnostic);
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.IsType<ShardAnalysisIncompleteDiagnostic>(diagnostic.Payload);
        AssertFailure(
            Assert.Single(diagnostic.Children),
            typeof(FirstFailingAnalyzer),
            FirstFailingAnalyzer.ErrorMessage
        );
    }

    [Fact]
    public async Task ShardAnalysisFactory_NoRegisteredAnalyzers_ReturnsNoAnalysisAvailable()
    {
        using var provider = new ServiceCollection().BuildServiceProvider();
        var factory = CreateFactory(provider, []);

        var result = await factory.Analyze(
            typeof(MediaInfo),
            new Uri("temp:///sample.ogg"),
            "application/ogg",
            "sample.ogg",
            TestContext.Current.CancellationToken);

        var diagnostic = Assert.IsType<NoAnalysisAvailableDiagnostic>(
            Assert.IsType<Diagnostic>(result.Diagnostic).Payload
        );
        Assert.Equal(typeof(MediaInfo), diagnostic.ShardType);
        Assert.Null(diagnostic.AnalyzerType);
    }

    [Fact]
    public async Task ShardAnalysisFactory_EmptyAnalyzerResult_ReportsNoAnalysisAvailable()
    {
        using var provider = new ServiceCollection().BuildServiceProvider();
        var factory = CreateFactory(provider, [typeof(EmptyAnalyzer)]);

        var result = await factory.Analyze(
            typeof(MediaInfo),
            new Uri("temp:///sample.ogg"),
            "application/ogg",
            "sample.ogg",
            TestContext.Current.CancellationToken);

        var diagnostic = Assert.IsType<Diagnostic>(result.Diagnostic);
        Assert.IsType<ShardAnalysisIncompleteDiagnostic>(diagnostic.Payload);
        var noAnalysis = Assert.IsType<NoAnalysisAvailableDiagnostic>(
            Assert.Single(diagnostic.Children).Payload
        );
        Assert.Equal(typeof(MediaInfo), noAnalysis.ShardType);
        Assert.Equal(typeof(EmptyAnalyzer), noAnalysis.AnalyzerType);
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
        var child = Assert.Single(diagnostic.Children);
        var inner = Assert.IsType<MediaAnalysisFailedDiagnostic>(child.Payload);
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

    private sealed class EmptyAnalyzer : IShardAnalyzer
    {
        public ValueTask<Err<ShardAnalysis>> Analyze(
            ShardAnalyzerContext context,
            CancellationToken token = default)
        {
            return ValueTask.FromResult(Err.Succeed(new ShardAnalysis()));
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
