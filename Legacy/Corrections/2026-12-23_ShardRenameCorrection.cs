#pragma warning disable 0618

using System;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using EmojiToolkit;
using Kafe.Data;
using Kafe.Data.Aggregates;
using Kafe.Data.Events;
using Kafe.Legacy.Aggregates;
using Marten;

namespace Kafe.Legacy.Corrections;

[AutoCorrection("2026-12-23")]
public sealed partial class ShardRenameCorrection : IEventCorrection
{
    public static readonly Regex LegacyFilenameRegex = GetLegacyFilenameRegex();

    public async Task Apply(IDocumentSession db, CancellationToken ct = default)
    {
        // Archived artifacts remain ordinary Marten documents, so their current (post-migration) names are available
        // here too. Historical names are only needed for artifacts without a current document.
        var currentArtifacts = (await db.Query<ArtifactInfo>().ToListAsync(ct))
            .ToImmutableDictionary(a => (Hrib)a.Id);
        var historicalArtifacts = await LegacyArtifactDataModel
            .AggregateAll<LegacyArtifactInfo, ArtifactCreated>(db, ct);
        var shards = await LegacyArtifactDataModel.AggregateAllShards(db, ct);

        var shardsByArtifact = shards.Values
            .GroupBy(s => (Hrib)s.ArtifactId)
            .OrderBy(g => g.Key.ToString(), StringComparer.Ordinal);
        foreach (var artifactShards in shardsByArtifact)
        {
            var artifactId = artifactShards.Key;
            var artifactName = currentArtifacts.GetValueOrDefault(artifactId)?.Name
                ?? historicalArtifacts.GetValueOrDefault(artifactId)?.Name
                ?? LocalizedString.CreateInvariant(artifactId.ToString());
            var orderedShards = artifactShards
                .OrderBy(s => s.CreatedAt)
                .ThenBy(s => s.Id, StringComparer.Ordinal)
                .ToImmutableArray();
            for (var i = 0; i < orderedShards.Length; i++)
            {
                RenameShard(
                    db,
                    orderedShards[i],
                    artifactName,
                    orderedShards.Length > 1 ? i + 1 : null
                );
            }
        }

        await db.SaveChangesAsync(ct);
    }

    private static void RenameShard(
        IDocumentSession db,
        LegacyShardInfoBase shard,
        LocalizedString artifactName,
        int? index
    )
    {
        // the path that preserves existing filenames
        if (shard.OriginalFileName is not null && !LegacyFilenameRegex.IsMatch(shard.OriginalFileName))
        {
            return;
        }

        var fileName = !LocalizedString.IsNullOrEmpty(artifactName)
            ? artifactName.Invariant
            : shard.Id;

        fileName = SanitizeShardFileName(fileName);
        if (string.IsNullOrEmpty(fileName))
        {
            fileName = shard.Id;
        }

        if (index is not null)
        {
            fileName += $"_{index}";
        }

        fileName += shard.FileExtension ?? Const.FallbackFileExtension;

        db.Events.KafeAppend(
            shard.Id,
            new ShardInfoChanged(
                ShardId: shard.Id,
                FileName: fileName,
                FileLength: null,
                MimeType: null
            )
        );
    }

    private static string SanitizeShardFileName(string name)
    {
        var withEmojiNames = new StringBuilder(name.Length);
        var textElements = StringInfo.GetTextElementEnumerator(name);
        while (textElements.MoveNext())
        {
            var textElement = textElements.GetTextElement();
            var emoji = Emoji.Get(textElement);
            withEmojiNames.Append(emoji is null ? textElement : $" {emoji.Name} ");
        }

        var normalized = withEmojiNames.ToString().Normalize(NormalizationForm.FormD);
        var result = new StringBuilder(normalized.Length);
        var hasPendingSpace = false;
        foreach (var c in normalized)
        {
            if (char.IsWhiteSpace(c) || c == '.')
            {
                hasPendingSpace = result.Length > 0;
                continue;
            }

            if (char.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (!char.IsAsciiLetterOrDigit(c) && !"-_".Contains(c))
            {
                continue;
            }

            if (hasPendingSpace)
            {
                result.Append('_');
                hasPendingSpace = false;
            }

            result.Append(c);
        }

        return result.ToString().Normalize(NormalizationForm.FormC);
    }

    [GeneratedRegex(@"^\w{11}(?:_(?:sd|hd|fullhd))?(?:\.webm)?$")]
    private static partial Regex GetLegacyFilenameRegex();
}
