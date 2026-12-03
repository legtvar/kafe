using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kafe.Legacy.Corrections;
using Marten;
using Marten.Schema;

namespace Kafe.Legacy;

/// <summary>
/// Updates the `mt_events.mt_dotnet_type` column for events that have been moved from `Kafe.Data` to `Kafe.Legacy`.
/// </summary>
public sealed class LegacyEventDotnetTypeInitializer : IInitialData
{
    public async Task Populate(IDocumentStore store, CancellationToken token)
    {
        await using var session = store.IdentitySession();
        var movedTypeNames = typeof(LegacyMod).Assembly.GetTypes()
            .Where(t => t.FullName?.StartsWith("Kafe.Data.Events.") == true)
            .Select(t => t.FullName!)
            .Distinct()
            .ToArray();
        if (movedTypeNames.Length == 0)
        {
            return;
        }

        foreach (var typeName in movedTypeNames)
        {
            session.QueueSqlCommand(
                $"UPDATE {store.Options.Events.DatabaseSchemaName}.mt_events "
                    + "SET mt_dotnet_type = ? WHERE mt_dotnet_type = ?",
                $"{typeName}, Kafe.Legacy",
                $"{typeName}, Kafe.Data"
            );
        }

        await session.SaveChangesAsync(token);
    }
}
