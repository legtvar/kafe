#pragma warning disable 0618

using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kafe.Data.Aggregates;
using Marten;

namespace Kafe.Data.Events.Corrections;

/// <summary>
/// If there are any events prior to the date of the correction, adds a `legacy--org` organization that becomes the
/// owner of all pre-existing project groups and playlists.
/// </summary>
[AutoCorrection("2024-07-02")]
internal class LegacyOrganizationCorrection : IEventCorrection
{
    public static readonly Hrib LegacyOrganizationId = (Hrib)"legacy--org";
    public static readonly LocalizedString LegacyOrganizationName
        = LocalizedString.CreateInvariant("Legacy Organization");

    public async Task Apply(IDocumentSession db, CancellationToken ct = default)
    {
        db.Events.KafeStartStream<OrganizationInfo>(LegacyOrganizationId, new OrganizationCreated(
            OrganizationId: LegacyOrganizationId.ToString(),
            CreationMethod: CreationMethod.Correction,
            Name: LegacyOrganizationName
        ));

        // NB: Marten writes appends to existing streams before new streams. Save the organization first.
        await db.SaveChangesAsync(ct);

        var events = await db.Events.QueryAllRawEvents()
            .Where(e =>
                e.EventTypeName == "playlist_created"
                || e.EventTypeName == "project_group_created")
            .ToListAsync(token: ct);
        foreach (var @event in events)
        {
            if (@event.EventType == typeof(PlaylistCreated))
            {
                db.Events.Append(@event.StreamKey!, new PlaylistMovedToOrganization(
                    PlaylistId: @event.StreamKey!,
                    OrganizationId: LegacyOrganizationId.ToString()
                ));
            }
            else if (@event.EventType == typeof(ProjectGroupCreated))
            {
                db.Events.Append(@event.StreamKey!, new ProjectGroupMovedToOrganization(
                    ProjectGroupId: @event.StreamKey!,
                    OrganizationId: LegacyOrganizationId.ToString()
                ));
            }
        }

        await db.SaveChangesAsync(ct);
    }
}

