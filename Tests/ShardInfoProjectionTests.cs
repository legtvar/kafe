using System;
using System.Collections.Immutable;
using JasperFx.Events;
using Kafe.Data;
using Kafe.Data.Aggregates;
using Kafe.Data.Events;
using Kafe.Media;
using Xunit;

namespace Kafe.Tests;

public class ShardInfoProjectionTests
{
    [Fact]
    public void ShardInfoProjection_PayloadSet_ReplacesPayloadWithoutLosingOtherState()
    {
        var projection = new ShardInfoProjection(new KafeObjectFactory(new KafeTypeRegistry()));
        var shardId = Hrib.Parse("primitive01");
        var originalPayload = new KafeObject(
            MediaMod.Types.Shard.Media,
            CreateMediaInfo(fileLength: 1));
        var shard = ShardInfoProjection.Create(new Event<ShardCreated>(new ShardCreated(
            shardId.ToString(),
            "original.mp4",
            CreationMethod.Api,
            1,
            "video/mp4",
            originalPayload)));
        var updatedPayload = new KafeObject(
            MediaMod.Types.Shard.Media,
            CreateMediaInfo(fileLength: 2));

        var result = projection.Apply(
            new ShardPayloadSet(shardId.ToString(), updatedPayload, ExistingValueHandling.OverwriteExisting),
            shard);

        Assert.Equal("original.mp4", result.FileName);
        Assert.Equal(1, result.FileLength);
        Assert.Equal("video/mp4", result.MimeType);
        Assert.Equal(updatedPayload, result.Payload);
    }

    [Fact]
    public void ShardInfoProjection_LinkChanges_RecomputeLinksByType()
    {
        var projection = new ShardInfoProjection(new KafeObjectFactory(new KafeTypeRegistry()));
        var shardId = Hrib.Parse("primitive01");
        var destinationId = Hrib.Parse("primitive02");
        var shard = ShardInfoProjection.Create(new Event<ShardCreated>(new ShardCreated(
            shardId.ToString(),
            "original.mp4",
            CreationMethod.Api,
            1,
            "video/mp4",
            new KafeObject(MediaMod.Types.Shard.Media, CreateMediaInfo(1)))));
        var linkPayload = new KafeObject(
            MediaMod.Types.ShardLink.Variant,
            new VariantShardLink { Preset = "sd" });

        var withLink = projection.Apply(
            new ShardLinkAdded(shardId.ToString(), destinationId.ToString(), linkPayload),
            shard);
        var withoutLink = projection.Apply(
            new ShardLinkRemoved(shardId.ToString(), destinationId.ToString(), linkPayload),
            withLink);

        Assert.Single(withLink.LinksByType[typeof(VariantShardLink)]);
        Assert.Empty(withoutLink.LinksByType);
    }

    private static MediaInfo CreateMediaInfo(long fileLength)
    {
        return new MediaInfo(
            ".mp4",
            "mp4",
            "video/mp4",
            fileLength,
            TimeSpan.FromSeconds(1),
            1,
            ImmutableArray<VideoStreamInfo>.Empty,
            ImmutableArray<AudioStreamInfo>.Empty,
            ImmutableArray<SubtitleStreamInfo>.Empty);
    }
}
