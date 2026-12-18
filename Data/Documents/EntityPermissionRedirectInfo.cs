using Kafe.Data.Aggregates;

namespace Kafe.Data.Documents;

/// <summary>
/// Redirects permission reads for an entity to another entity's permission document.
/// </summary>
/// <remarks>
/// This is a supplementary document managed by <see cref="Projections.EntityPermissionEventProjection"/>.
/// When an entity also has an <see cref="EntityPermissionInfo"/>, this redirect takes precedence for permission reads.
/// </remarks>
[StaticKafeType]
public record EntityPermissionRedirectInfo(
    [Hrib] string Id,
    [Hrib] string TargetId
) : IEntity
{
    Hrib IEntity.Id => Id;
}
