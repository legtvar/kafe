using System.Threading;
using System.Threading.Tasks;
using Kafe;
using Kafe.Data;
using Kafe.Data.Aggregates;
using Kafe.Data.Events;
using Kafe.Legacy.Corrections;
using Marten;

namespace Kafe.Tests;

/// <summary>
/// Seeds organizations that legacy blueprint factories reference.
/// </summary>
public static class TestOrganizationSeeding
{
    /// <summary>
    /// Seeds the organization with the given ID unless it already exists.
    /// The permission projection resolves a blueprint's parent organization when it processes
    /// <see cref="BlueprintCreated"/>, so any test that seeds a blueprint must seed its
    /// organization first, or the projection fails with "No permission info exists".
    /// </summary>
    public static async Task EnsureAsync(
        IDocumentStore store,
        string organizationId,
        CancellationToken ct
    )
    {
        await using var session = store.IdentitySession();
        var existing = await session.Events.AggregateStreamAsync<OrganizationInfo>(
            organizationId,
            token: ct
        );
        if (existing is not null)
        {
            return;
        }

        session.Events.KafeStartStream<OrganizationInfo>(
            Hrib.Parse(organizationId),
            new OrganizationCreated(
                organizationId,
                CreationMethod.Correction,
                LocalizedString.CreateInvariant(organizationId)
            )
        );
        await session.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Seeds the organizations the legacy blueprint factories reference (Lemma and MATE),
    /// so <see cref="LegacyBlueprintsCorrection"/> creates the blueprints that belong to them.
    /// </summary>
    public static async Task EnsureLegacyOrganizationsAsync(
        IDocumentStore store,
        CancellationToken ct
    )
    {
        await EnsureAsync(store, LegacyBlueprintsCorrection.LemmaOrgId.ToString(), ct);
        await EnsureAsync(store, LegacyBlueprintsCorrection.MateOrgId.ToString(), ct);
    }
}