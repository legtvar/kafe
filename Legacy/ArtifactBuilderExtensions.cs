using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Kafe.Data;
using Kafe.Data.Aggregates;
using Kafe.Legacy.Aggregates;
using Kafe.Legacy.Corrections;
using Kafe.Requirements;

namespace Kafe.Legacy;

internal static class ArtifactBuilderExtensions
{
    extension(ArtifactBuilder ab)
    {
        public ArtifactBuilder SetShardRefArrayProperty(
            string propertyName,
            IEnumerable<LegacyShardInfoBase> shards,
            BlueprintInfo? blueprint = null
        )
        {
            var preferSingleReference = blueprint?.Properties.TryGetValue(propertyName, out var property) == true
                && property.Requirements.Any(r => r.Value is TypeRequirement requirement
                    && requirement.Include.Contains(CommonMod.Types.Scalar.ShardRef));

            var orderedReferences = shards
                .DistinctBy(s => s.Id)
                .OrderBy(s => s.CreatedAt)
                .ThenBy(s => s.Id, StringComparer.Ordinal)
                .Select(s => new ShardReference(s.Id))
                .ToImmutableArray();

            if (orderedReferences.Length == 0)
            {
                if (!preferSingleReference)
                {
                    ab.SetProperty(propertyName, ImmutableArray<ShardReference>.Empty);
                }

                return ab;
            }

            if (preferSingleReference && orderedReferences.Length == 1)
            {
                if (preferSingleReference)
                {
                    ab.SetProperty(propertyName, orderedReferences[0]);
                }

                return ab;
            }

            ab.SetProperty(propertyName, orderedReferences);
            return ab;
        }

        public ArtifactBuilder SetAuthorRefArrayProperty(
            string propertyName,
            IEnumerable<LegacyProjectInfo.ProjectAuthorInfo> authors
        )
        {
            var objects = authors
                .Select(a => new AuthorReference(a.Id, name: null, a.Roles))
                .ToImmutableArray();
            ab.SetProperty(propertyName, objects);
            return ab;
        }
    }
}
