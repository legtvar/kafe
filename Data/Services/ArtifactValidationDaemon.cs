using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kafe.Data.Aggregates;
using Kafe.Data.Documents;
using Kafe.Data.Events;
using Kafe.Diagnostics;
using Marten;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Kafe.Data.Services;

public sealed class ArtifactValidationDaemon(
    IServiceProvider serviceProvider,
    ILogger<ArtifactValidationDaemon> logger
) : BackgroundService
{
    private static readonly TimeSpan ScanInterval = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ValidatePendingArtifacts(stoppingToken);
            }
            catch (Exception error)
            {
                logger.LogError(error, "Artifact validation scan failed.");
            }

            try
            {
                await Task.Delay(ScanInterval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    public async Task ValidatePendingArtifacts(CancellationToken ct = default)
    {
        await using var scope = serviceProvider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IDocumentSession>();
        var validation = scope.ServiceProvider.GetRequiredService<RequirementValidator>();
        var blueprintService = scope.ServiceProvider.GetRequiredService<BlueprintService>();
        var artifacts = await db.Query<ArtifactInfo>()
            .Where(a => !a.IsArchived)
            .ToListAsync(ct);
        foreach (var artifact in artifacts)
        {
            var latest = await db.Events.QueryAllRawEvents()
                .Where(e => e.StreamKey == artifact.Id)
                .OrderByDescending(e => e.Sequence)
                .FirstOrDefaultAsync(ct);
            if (latest is null)
            {
                continue;
            }

            var previous = await db.LoadAsync<ArtifactValidationInfo>(artifact.Id, ct);
            if (previous?.EventId >= latest.Sequence)
            {
                continue;
            }

            var project = await db.Query<ProjectInfo>()
                .Where(p => p.ArtifactId == artifact.Id)
                .FirstOrDefaultAsync(ct);
            if (project is null)
            {
                continue;
            }

            var group = await db.KafeLoadAsync<ProjectGroupInfo>(project.ProjectGroupId, ct);
            if (group.HasError || group.Value.BlueprintId is null)
            {
                continue;
            }

            var changedProperties = previous is null
                ? null
                : await GetChangedProperties(db, artifact.Id, previous.EventId, latest.Sequence, ct);
            try
            {
                await ValidateArtifact(
                    artifact,
                    group.Value.BlueprintId,
                    latest.Sequence,
                    changedProperties,
                    validation,
                    blueprintService,
                    db,
                    ct
                );
            }
            catch (Exception error)
            {
                logger.LogError(error, "Validation of artifact '{ArtifactId}' failed.", artifact.Id);
            }
        }
    }

    public async Task<ArtifactValidationInfo> ValidateArtifact(
        ArtifactInfo artifact,
        Hrib blueprintId,
        long eventId,
        IReadOnlySet<string>? changedProperties,
        RequirementValidator requirementValidator,
        BlueprintService blueprintService,
        IDocumentSession db,
        CancellationToken ct = default
    )
    {
        var previous = await db.LoadAsync<ArtifactValidationInfo>(artifact.Id, ct);
        if (previous?.EventId >= eventId)
        {
            return previous;
        }


        var blueprint = (await blueprintService.Load(blueprintId, ct)).Unwrap();
        var report = await requirementValidator.ValidateArtifact(
            artifact,
            blueprint,
            ct,
            changedProperties,
            validateAdditionalProperties: true
        );

        var diagnostics = previous is null
            ? report.Diagnostics
            : previous.Diagnostics
                .Where(d => ShouldRetain(d, changedProperties))
                .Concat(report.Diagnostics)
                .ToImmutableArray();
        var current = await db.LoadAsync<ArtifactValidationInfo>(artifact.Id, ct);
        if (current?.EventId >= eventId)
        {
            return current;
        }

        var result = ArtifactValidationInfo.FromReport(report, eventId) with
        {
            Diagnostics = diagnostics
        };
        db.Store(result);
        await db.SaveChangesAsync(ct);
        return result;
    }

    private static bool ShouldRetain(Diagnostic diagnostic, IReadOnlySet<string>? changedProperties)
    {
        if (diagnostic.Payload is AdditionalPropertiesNotAllowedDiagnostic)
        {
            return false;
        }
        if (changedProperties is null)
        {
            return false;
        }

        var propertyName = GetPropertyName(diagnostic.ParameterPath);
        return propertyName is null || !changedProperties.Contains(propertyName);
    }

    private static string? GetPropertyName(DiagnosticParameterPath? path)
    {
        const string prefix = "/Properties/";
        var pointer = path?.ToJsonPointer();
        if (pointer?.StartsWith(prefix) != true)
        {
            return null;
        }

        return pointer[prefix.Length..].Split('/')[0];
    }

    private static async Task<IReadOnlySet<string>?> GetChangedProperties(
        IDocumentSession db,
        string artifactId,
        long previousEventId,
        long latestEventId,
        CancellationToken ct
    )
    {
        var events = await db.Events.QueryAllRawEvents()
            .Where(e => e.StreamKey == artifactId && e.Sequence > previousEventId && e.Sequence <= latestEventId)
            .ToListAsync(ct);
        var changed = events
            .Select(e => e.Data)
            .OfType<ArtifactPropertiesSet>()
            .SelectMany(e => e.Properties.Keys)
            .ToImmutableHashSet();
        return changed.Count == 0 ? null : changed;
    }
}
