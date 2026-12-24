using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Transactions;
using JasperFx.Core.Reflection;
using Kafe.Data;
using Kafe.Data.Documents;
using Marten;
using Marten.Schema;
using Marten.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Kafe.Legacy;

public class Corrector : IInitialData
{
    private static readonly HashSet<Assembly> correctionAssemblies = [];

    private readonly IServiceProvider services;
    private readonly ILogger<Corrector> logger;

    public Corrector(
        IServiceProvider services,
        ILogger<Corrector> logger
    )
    {
        this.services = services;
        this.logger = logger;
    }

    public static void RegisterCorrections(Assembly assembly)
    {
        lock (correctionAssemblies)
        {
            correctionAssemblies.Add(assembly);
        }
    }

    public async Task Populate(IDocumentStore store, CancellationToken ct)
    {
        Assembly[] assemblies;
        lock (correctionAssemblies)
        {
            assemblies = [.. correctionAssemblies];
        }

        var correctionTypes = assemblies
            .SelectMany(a => a.GetTypes())
            .Where(t => t.GetInterfaces().Contains(typeof(IEventCorrection))
                && t.HasAttribute<AutoCorrectionAttribute>())
            .Select(t =>
            {
                var attribute = t.GetAttribute<AutoCorrectionAttribute>()!;
                return (order: attribute.ImplementedOn, type: t);
            })
            .OrderBy(p => p.order)
            .ToList();

        var correctionListener = new CorrectionListener();
        await using var db = store.IdentitySession();
        var appliedCorrections = (await db.LoadManyAsync<EventCorrectionInfo>(correctionTypes.Select(t => t.type.Name)))
            .Select(i => i.Id)
            .ToHashSet();

        int lastAppliedCorrectionIndex = -1;
        for (var i = correctionTypes.Count - 1; i >= 0; i--)
        {
            var correctionType = correctionTypes[i];
            if (appliedCorrections.Contains(correctionType.type.Name))
            {
                if (lastAppliedCorrectionIndex < 0)
                {
                    lastAppliedCorrectionIndex = i;
                }
            }
            else if (lastAppliedCorrectionIndex > 0)
            {
                throw new InvalidOperationException(
                    $"Correction '{correctionType.type.Name}' is not applied although a newer "
                    + $"'{correctionTypes[lastAppliedCorrectionIndex].type.Name}' correction already is. "
                    + "Manual intervention is required.");
            }
        }

        if (lastAppliedCorrectionIndex > 0)
        {
            logger.LogInformation(
                "Last correction was '{LastCorrectionId}'.",
                correctionTypes[lastAppliedCorrectionIndex].type.Name);
        }

        for (var i = lastAppliedCorrectionIndex + 1; i < correctionTypes.Count; i++)
        {
            var correctionType = correctionTypes[i].type;
            var correctionInstance = (IEventCorrection)ActivatorUtilities.CreateInstance(services, correctionType);
            // Corrections may save multiple times to establish event order. Keep those saves and the marker atomic.
            using var correctionTransaction = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled);
            var correctionSessionOptions = SessionOptions.ForCurrentTransaction();
            correctionSessionOptions.ListenAt(correctionListener);
            await using var correctionDb = store.IdentitySession(correctionSessionOptions);

            logger.LogInformation("Applying correction '{CorrectionId}'.", correctionType.Name);
            await correctionInstance.Apply(correctionDb, ct);
            // Operations() excludes event streams, so both must be checked before writing correction info.
            if (correctionDb.PendingChanges.Streams().Any(s => s.Events.Count > 0 || s.AlwaysEnforceConsistency)
                || correctionDb.PendingChanges.Operations().Any())
            {
                await correctionDb.SaveChangesAsync(ct);
            }
            logger.LogDebug("Saving EventCorrectionInfo for '{CorrectionId}'.", correctionType.Name);
            correctionDb.Store(new EventCorrectionInfo(
                Id: correctionType.Name,
                AppliedOn: DateTimeOffset.UtcNow,
                AffectedStreams: correctionListener.AffectedStreams
            )
            {
                AppendedEvents = correctionListener.CommittedEvents
                    .Select(e => e.Id)
                    .ToImmutableHashSet()
            });
            await correctionDb.SaveChangesAsync(ct);
            correctionTransaction.Complete();
            correctionListener.Reset();
        }
    }
}
