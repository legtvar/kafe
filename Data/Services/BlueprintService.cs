using Kafe.Diagnostics;
using Kafe.Data.Aggregates;
using Kafe.Data.Events;
using Kafe.Data.Metadata;
using Marten;
using Marten.Linq;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Kafe.Data.Services;

public class BlueprintService(
    IDocumentSession db,
    OrganizationService organizationService,
    EntityMetadataProvider entityMetadataProvider
)
{
    public async Task<Err<BlueprintInfo>> Upsert(BlueprintInfo blueprint, CancellationToken ct = default)
    {
        var idErr = Hrib.TryParseValid(blueprint.Id, shouldReplaceEmpty: true);
        if (idErr.HasError)
        {
            return new Err<BlueprintInfo>(idErr.Diagnostic).ForParameter(b => b.Id);
        }
        var id = idErr.Value;

        var existingErr = await db.Events.KafeFetchForWriting<BlueprintInfo>(id, ct);
        if (existingErr is { HasError: true, Diagnostic.Payload: not EntityNotFoundDiagnostic })
        {
            return existingErr.Diagnostic;
        }

        if (existingErr is { HasError: true, Diagnostic.Payload: EntityNotFoundDiagnostic })
        {
            if (blueprint.OrganizationId is not null)
            {
                var organizationIdErr = Hrib.TryParseValid(blueprint.OrganizationId);
                if (organizationIdErr.HasError)
                {
                    return new Err<BlueprintInfo>(organizationIdErr.Diagnostic)
                        .ForParameter(b => b.OrganizationId);
                }

                var organizationErr = await organizationService.Load(organizationIdErr.Value, ct);
                if (organizationErr.HasError)
                {
                    return organizationErr.Diagnostic;
                }
            }

            var created = new BlueprintCreated(
                BlueprintId: id.ToString(),
                CreationMethod: blueprint.CreationMethod is not CreationMethod.Unknown
                    ? blueprint.CreationMethod
                    : CreationMethod.Api,
                OrganizationId: blueprint.OrganizationId,
                Name: blueprint.Name
            );
            db.Events.KafeStartStream<BlueprintInfo>(id, created);
            await db.SaveChangesAsync(ct);
            existingErr = await db.Events.KafeFetchForWriting<BlueprintInfo>(id, ct);
        }

        if (existingErr.HasError)
        {
            return existingErr.Diagnostic;
        }

        var existing = existingErr.Value;
        blueprint = blueprint with { OrganizationId = existing.Aggregate!.OrganizationId };
        if ((LocalizedString)existing.Aggregate.Name != blueprint.Name
            || (LocalizedString?)existing.Aggregate.Description != blueprint.Description
            || existing.Aggregate.AllowAdditionalProperties != blueprint.AllowAdditionalProperties)
        {
            existing.AppendOne(new BlueprintInfoChanged(
                BlueprintId: id.ToString(),
                Name: blueprint.Name,
                Description: blueprint.Description,
                AllowAdditionalProperties: blueprint.AllowAdditionalProperties
            ));
        }

        if (existing.Aggregate.Properties != blueprint.Properties)
        {
            existing.AppendOne(new BlueprintPropertiesSet(
                BlueprintId: id.ToString(),
                Properties: blueprint.Properties
            ));
        }

        await db.SaveChangesAsync(ct);
        return await db.Events.KafeAggregateRequiredStream<BlueprintInfo>(id, token: ct);
    }

    public async Task<Err<BlueprintInfo>> Load(Hrib id, CancellationToken token = default)
    {
        return await db.KafeLoadAsync<BlueprintInfo>(id, token);
    }

    public async Task<Err<ImmutableArray<BlueprintInfo>>> LoadMany(
        IReadOnlyList<Hrib> ids,
        CancellationToken token = default
    )
    {
        return await db.KafeLoadManyAsync<BlueprintInfo>(ids, token);
    }

    /// <summary>
    /// Filter of blueprints.
    /// </summary>
    /// <param name="AccessingAccountId">
    /// <list type="bullet">
    /// <item> If null, doesn't filter by account access at all.</item>
    /// <item>
    ///     If <see cref="Hrib.Empty"/> assumes the account is an anonymous user
    ///     and filters only by global permissions.
    /// </item>
    /// <item> If <see cref="Hrib.Invalid"/>, throws an exception. </item>
    /// </list>
    /// </param>
    public record BlueprintFilter(
        Hrib? AccessingAccountId = null,
        Hrib? OrganizationId = null,
        LocalizedString? Name = null
    );

    public async Task<ImmutableArray<BlueprintInfo>> List(
        BlueprintFilter? filter = null,
        string? sort = null,
        CancellationToken token = default
    )
    {
        var query = db.Query<BlueprintInfo>();
        if (filter?.AccessingAccountId is not null)
        {
            query = (IMartenQueryable<BlueprintInfo>)query
                .WhereAccountHasPermission(
                    db.DocumentStore.Options.Schema,
                    Permission.Read,
                    filter.AccessingAccountId);
        }

        if (filter?.OrganizationId == Hrib.System)
        {
            query = (IMartenQueryable<BlueprintInfo>)query.Where(b => b.OrganizationId == null);
        }
        else if (filter?.OrganizationId is not null)
        {
            query = (IMartenQueryable<BlueprintInfo>)query
                .Where(b => b.OrganizationId == filter.OrganizationId.ToString());
        }

        if (filter?.Name is not null)
        {
            query = (IMartenQueryable<BlueprintInfo>)query
                .WhereContainsLocalized(nameof(BlueprintInfo.Name), filter.Name);
        }

        if (!string.IsNullOrEmpty(sort))
        {
            query = (IMartenQueryable<BlueprintInfo>)query.OrderBySortString(entityMetadataProvider, sort);
        }

        return (await query.ToListAsync(token)).ToImmutableArray();
    }
}
