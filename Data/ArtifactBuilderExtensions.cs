using System;
using System.Collections.Immutable;
using Kafe.Data.Events;

namespace Kafe.Data;

public static class ArtifactBuilderExtensions
{
    extension(ArtifactBuilder ab)
    {
        public ArtifactCreated ToArtifactCreated(CreationMethod creationMethod)
        {
            if (!ab.Id.IsValidNonEmpty)
            {
                throw new InvalidOperationException("The ID of the built artifact must be valid.");
            }

            return new ArtifactCreated(
                ArtifactId: ab.Id.ToString(),
                CreationMethod: creationMethod,
                Name: ab.Name,
                AddedOn: ab.AddedOn ?? DateTimeOffset.UtcNow
            );
        }

        public ArtifactPropertiesSet ToArtifactPropertiesSet(
            ExistingValueHandling existingValueHandling = ExistingValueHandling.OverwriteExisting
        )
        {
            if (!ab.Id.IsValidNonEmpty)
            {
                throw new InvalidOperationException("The ID of the built artifact must be valid.");
            }

            var propertySetters = ab.PropertiesBuilder.ToImmutableDictionary(
                p => p.Key,
                p => new ArtifactPropertySetter(p.Value, existingValueHandling)
            );

            return new ArtifactPropertiesSet(
                ArtifactId: ab.Id.ToString(),
                Properties: propertySetters
            );
        }
    }
}
