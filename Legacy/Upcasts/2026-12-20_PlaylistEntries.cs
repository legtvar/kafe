#pragma warning disable 0618

using System;
using System.Collections.Immutable;
using System.Linq;
using Marten.Services.Json.Transformations;

namespace Kafe.Data.Events
{
    [Obsolete("Use PlaylistEntriesSet with structured PlaylistEntry values instead.")]
    public sealed record LegacyPlaylistEntriesSet(
        [Hrib] string PlaylistId,
        ImmutableArray<string> EntryIds
    );
}

namespace Kafe.Data.Events.Upcasts
{
    internal sealed class LegacyPlaylistEntriesSetUpcaster
        : EventUpcaster<LegacyPlaylistEntriesSet, PlaylistEntriesSet>
    {
        public override string EventTypeName => "playlist_entries_set";

        protected override PlaylistEntriesSet Upcast(LegacyPlaylistEntriesSet oldEvent)
        {
            return new PlaylistEntriesSet(
                oldEvent.PlaylistId,
                oldEvent.EntryIds
                    .Select(id => new PlaylistEntry(id, PlaylistEntry.DefaultPropertyName))
                    .ToImmutableArray()
            );
        }
    }
}
