using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kafe.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Kafe;

public class ShardAnalysisFactory(
    KafeTypeRegistry typeRegistry,
    IServiceProvider serviceProvider
)
{
    public async ValueTask<Err<ShardAnalysis>> Analyze(
        Type shardType,
        Uri shardUri,
        string? mimeType,
        string? fileName,
        CancellationToken ct = default
    )
    {
        var kafeType = typeRegistry.RequireType(shardType);
        var typeMetadata = typeRegistry.RequireMetadata(kafeType);
        var shardTypeMetadata = typeMetadata.RequireExtension<ShardPayloadTypeMetadata>();
        var analysisContext = new ShardAnalyzerContext(
            ShardType: shardType,
            ShardUri: shardUri,
            MimeType: mimeType,
            FileName: fileName
        );
        if (shardTypeMetadata.AnalyzerTypes.IsDefaultOrEmpty)
        {
            return Err.Fail<ShardAnalysis>(new NoAnalysisAvailableDiagnostic(shardType, AnalyzerType: null));
        }

        var diagnostics = ImmutableArray.CreateBuilder<Diagnostic>();
        foreach (var analyzerType in shardTypeMetadata.AnalyzerTypes)
        {
            var analyzer = serviceProvider.GetService(analyzerType)
                ?? ActivatorUtilities.CreateInstance(serviceProvider, analyzerType);
            if (analyzer is not IShardAnalyzer shardAnalyzer)
            {
                throw new InvalidOperationException(
                    $"Could not obtain an instance of the "
                    + $"'{analyzerType.FullName}' shard analyzer."
                );
            }

            var analysis = await shardAnalyzer.Analyze(analysisContext, ct);
            if (analysis.HasError)
            {
                diagnostics.Add(new Diagnostic(
                    new ShardAnalysisFailedDiagnostic(shardType, analyzerType),
                    severityOverride: DiagnosticSeverity.Error,
                    children: [analysis.Diagnostic.Value]));
                continue;
            }

            var result = analysis.Value;
            if (analysis.Diagnostic is null && result.Payload is null)
            {
                diagnostics.Add(new Diagnostic(
                    new NoAnalysisAvailableDiagnostic(shardType, analyzerType),
                    severityOverride: DiagnosticSeverity.Error));
                continue;
            }

            if (string.IsNullOrWhiteSpace(result.ShardAnalyzerName))
            {
                result.ShardAnalyzerName = analyzerType.FullName;
            }

            if (result.Payload?.GetType() != typeMetadata.DotnetType)
            {
                throw new InvalidOperationException(
                    $"The '{analyzer.GetType().FullName}' analyzer"
                    + $" produced a shard of type '{result.Payload?.GetType().FullName}' "
                    + $"but '{typeMetadata.DotnetType.FullName}' was required. "
                    + "The shard type's analyzers are likely misconfigured."
                );
            }

            if (diagnostics.Count > 0)
            {
                return new Err<ShardAnalysis>(
                    result,
                    new Diagnostic(
                        new ShardAnalysisIncompleteDiagnostic(shardType),
                        severityOverride: DiagnosticSeverity.Warning,
                        children: diagnostics.Select(d => d with
                        {
                            Severity = DiagnosticSeverity.Warning
                        }).ToImmutableArray()
                    ));
            }

            return result;
        }

        return diagnostics.Count > 0
            ? new Err<ShardAnalysis>(new Diagnostic(
                new ShardAnalysisIncompleteDiagnostic(shardType),
                children: diagnostics.ToImmutable()
            ))
            : Err.Fail<ShardAnalysis>(new NoAnalysisAvailableDiagnostic(shardType, AnalyzerType: null));
    }
}
