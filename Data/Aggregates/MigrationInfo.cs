using System;
using System.Collections.Immutable;
using JasperFx.Events;
using Kafe.Data.Events;
using Marten.Events;
using Marten.Events.Aggregation;
using Marten.Events.CodeGeneration;

namespace Kafe.Data.Aggregates;

public record MigrationInfo(
    [Hrib] string Id,
    [Hrib] string EntityId,
    string OriginalStorageName,
    object OriginalId,
    ImmutableDictionary<string, object> MigrationMetadata,
    DateTimeOffset MigratedOn,
    DateTimeOffset ChangedOn)
    : IEntity
{
    public static readonly MigrationInfo Invalid = new();

    public MigrationInfo() : this(
        Id: Hrib.InvalidValue,
        EntityId: Hrib.InvalidValue,
        OriginalStorageName: string.Empty,
        OriginalId: string.Empty,
        MigrationMetadata: ImmutableDictionary<string, object>.Empty,
        MigratedOn: default,
        ChangedOn: default
    )
    {
    }

    Hrib IEntity.Id => Id;

    /// <summary>
    /// Creates a bare-bones but valid <see cref="MigrationInfo"/>.
    /// </summary>
    [MartenIgnore]
    public static MigrationInfo Create(string originalStorageName, object originalId, Hrib migratedEntityId)
    {
        return new MigrationInfo
        {
            Id = Hrib.EmptyValue,
            OriginalStorageName = originalStorageName,
            OriginalId = originalId,
            EntityId = migratedEntityId.RawValue
        };
    }
}

public class MigrationInfoProjection : SingleStreamProjection<MigrationInfo, string>
{
    public MigrationInfoProjection()
    {
    }

    public static MigrationInfo Create(IEvent<MigrationCreated> e)
    {
        return new MigrationInfo(
            Id: e.Data.MigrationId,
            EntityId: e.Data.EntityId,
            OriginalStorageName: e.Data.OriginalStorageName,
            OriginalId: e.Data.OriginalId,
            MigrationMetadata: e.Data.MigrationMetadata ?? ImmutableDictionary<string, object>.Empty,
            MigratedOn: e.Timestamp,
            ChangedOn: e.Timestamp);
    }

    public MigrationInfo Apply(IEvent<MigrationAmended> e, MigrationInfo m)
    {
        return m with
        {
            OriginalStorageName = e.Data.OriginalStorageName ?? m.OriginalStorageName,
            OriginalId = e.Data.OriginalId ?? m.OriginalId,
            MigrationMetadata = m.MigrationMetadata.SetItems(
                e.Data.MigrationMetadata ?? ImmutableDictionary<string, object>.Empty),
            ChangedOn = e.Timestamp
        };
    }

    public MigrationInfo Apply(IEvent<MigrationRetargeted> e, MigrationInfo m)
    {
        return m with
        {
            EntityId = e.Data.RetargetedEntityId,
            ChangedOn = e.Timestamp
        };
    }
}
