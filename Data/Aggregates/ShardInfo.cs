using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using JasperFx.Events;
using JasperFx.Core;
using System.Linq;
using System.Text.Json.Serialization;
using Kafe.Data.Events;
using Marten.Events.Aggregation;
using Marten.Events.CodeGeneration;

namespace Kafe.Data.Aggregates;

[StaticKafeType]
public record ShardInfo(
    [Hrib]
    string Id,
    string FileName,
    CreationMethod CreationMethod,
    DateTimeOffset CreatedAt,
    string MimeType,
    long FileLength,
    KafeObject Payload,
    ImmutableHashSet<ShardLink> Links
) : IShard
{
    public static readonly ShardInfo Invalid = new();

    public ShardInfo() : this(
        Id: Hrib.InvalidValue,
        FileName: string.Empty,
        CreationMethod: CreationMethod.Unknown,
        CreatedAt: default,
        FileLength: -1,
        MimeType: Const.InvalidMimeType,
        Payload: KafeObject.Invalid,
        Links: []
    )
    {
    }

    [MartenIgnore]
    [JasperFxIgnore]
    public static ShardInfo Create(string fileName)
    {
        return new ShardInfo()
        {
            Id = Hrib.EmptyValue,
            FileName = fileName
        };
    }

    Hrib IEntity.Id => Id;

    IReadOnlySet<IShardLink> IShard.Links => Links.Cast<IShardLink>().ToImmutableHashSet();

    [JsonIgnore]
    public ImmutableDictionary<Type, ImmutableArray<IShardLink>> LinksByType
        => Links.GroupBy(l => l.Payload.Value.GetType()).ToImmutableDictionary(
            g => g.Key,
            g => g.Cast<IShardLink>().ToImmutableArray()
        );
}

public readonly record struct ShardLink(
    [Hrib]
    string DestinationId,
    KafeObject Payload
) : IShardLink
{
    Hrib IShardLink.DestinationId => DestinationId;
}

public class ShardInfoProjection(
    KafeObjectFactory factory
) : SingleStreamProjection<ShardInfo, string>
{
    public static ShardInfo Create(IEvent<ShardCreated> e)
    {
        return new(
            Id: e.Data.ShardId,
            FileName: e.Data.FileName,
            CreationMethod: e.Data.CreationMethod,
            CreatedAt: e.Data.CreatedAt ?? e.Timestamp,
            FileLength: e.Data.FileLength ?? -1,
            MimeType: e.Data.MimeType ?? Const.InvalidMimeType,
            Payload: e.Data.Payload,
            Links: []
        );
    }

    public ShardInfo Apply(ShardInfoChanged e, ShardInfo s)
    {
        return s with
        {
            FileName = e.FileName ?? s.FileName,
            FileLength = e.FileLength ?? s.FileLength,
            MimeType = e.MimeType ?? s.MimeType
        };
    }

    public ShardInfo Apply(ShardPayloadSet e, ShardInfo s)
    {
        var payload = factory.Set(s.Payload, e.Payload, e.ExistingValueHandling, out var error);
        if (error is not null || payload is null)
        {
            throw new InvalidOperationException(
                error?.ToString() ?? $"The payload of shard '{s.Id}' cannot be unset."
            );
        }

        return s with { Payload = payload.Value };
    }

    public ShardInfo Apply(ShardLinkAdded e, ShardInfo s)
    {
        return s with
        {
            Links = s.Links.Add(new ShardLink(e.DestinationShardId, e.LinkPayload))
        };
    }

    public ShardInfo Apply(ShardLinkRemoved e, ShardInfo s)
    {
        var links = s.Links.ToBuilder();
        if (e.DestinationShardId is not null && e.LinkPayload is not null)
        {
            links.Remove(new ShardLink(e.DestinationShardId, e.LinkPayload.Value));
        }

        if (e.LinkPayload is not null)
        {
            links.ExceptWith(links.Where(l => l.Payload == e.LinkPayload));
        }
        else if (e.DestinationShardId is not null)
        {
            links.ExceptWith(links.Where(l => l.DestinationId == e.DestinationShardId));
        }

        return s with
        {
            Links = links.ToImmutable()
        };
    }
}
