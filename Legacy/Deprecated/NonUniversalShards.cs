using System;
using System.Collections.Immutable;
using Kafe.Data;
using Kafe.Data.Events;
using Kafe.Media;

namespace Kafe.Data
{
    [Obsolete("Use the new universal shard events instead.")]
    public enum ShardKind
    {
        Unknown = 0,
        Video = 1,
        Image = 2,
        Subtitles = 3,
        Blend = 4,
        Blob = 5
    }

    [Obsolete("Use the new universal shard events instead.")]
    public static class ShardCompat
    {
        public static ShardKind ToShardKind(Type shardPayloadType)
        {
            // NB: Switch on FullName because Data doesn't (and shouldn't) reference Media and Mate.
            return shardPayloadType.FullName switch
            {
                "Kafe.Media.MediaInfo" => ShardKind.Video,
                "Kafe.Media.ImageInfo" => ShardKind.Image,
                "Kafe.Media.SubtitlesInfo" => ShardKind.Subtitles,
                "Kafe.Mate.BlendInfo" => ShardKind.Blend,
                "Kafe.BlobShard" => ShardKind.Blob,
                _ => throw new NotSupportedException(
                    $"Cannot convert '{shardPayloadType.FullName}' cannot be converted to ShardKind."
                )
            };
        }

        public static Type ToType(ShardKind kind)
        {
            var result = kind switch
            {
                ShardKind.Video => Type.GetType("Kafe.Media.MediaInfo, Kafe.Media"),
                ShardKind.Image => Type.GetType("Kafe.Media.ImageInfo, Kafe.Media"),
                ShardKind.Subtitles => Type.GetType("Kafe.Media.SubtitlesInfo, Kafe.Media"),
                ShardKind.Blend => Type.GetType("Kafe.Mate.BlendInfo, Kafe.Mate"),
                ShardKind.Blob => typeof(BlobShard),
                _ => null
            };

            if (result is null)
            {
                throw new NotSupportedException($"Could not obtain a System.Type for the '{kind}' shard kind.");
            }

            return result;
        }
    }
}

namespace Kafe.Media.Deprecated
{
    [Obsolete("Use `Kafe.Mate.BlendInfo` instead.")]
    public record BlendInfo(
        string FileExtension,
        string MimeType,
        ImmutableArray<PigeonsTestInfo>? Tests,
        string? Error
    );

    [Obsolete("Use `Kafe.Mate.PigeonsTestInfo` instead.")]
    public record PigeonsTestInfo(
        string? Label,
        string? State,
        string? Datablock,
        string? Message,
        string? Traceback
    );

    [Obsolete("Use `Kafe.BlobShard` instead.")]
    public record BlobInfo(
        string FileExtension,
        string MimeType,
        long FileLength
    );

    [Obsolete("Use `Kafe.Media.VideoStreamInfo` instead.")]
    public record VideoStreamInfo(
        string? Codec,
        long? Bitrate,
        int? Width,
        int? Height,
        double Framerate
    );

    [Obsolete("Use `Kafe.Media.AudioStreamInfo` instead.")]
    public record AudioStreamInfo(
        string? Codec,
        long? Bitrate,
        int? Channels,
        int? SampleRate
    );

    [Obsolete("Use `Kafe.Media.SubtitleStreamInfo` instead.")]
    public record SubtitleStreamInfo(
        string? Language,
        string? Codec,
        long? Bitrate
    );

    [Obsolete("Use `Kafe.Media.MediaInfo` instead.")]
    public record MediaInfo(
        string FileExtension,
        string FormatName,
        string MimeType,
        long FileLength,
        TimeSpan Duration,
        long? Bitrate,
        ImmutableArray<VideoStreamInfo> VideoStreams,
        ImmutableArray<AudioStreamInfo> AudioStreams,
        ImmutableArray<SubtitleStreamInfo> SubtitleStreams,
        bool IsCorrupted = false,
        string? Error = null
    );

    [Obsolete("Use `Kafe.Media.ImageInfo` instead.")]
    public record ImageInfo(
        string FileExtension,
        string MimeType,
        string FormatName,
        int Width,
        int Height,
        bool IsCorrupted = false
    );

    [Obsolete("Use `Kafe.Media.SubtitlesInfo` instead.")]
    public record SubtitlesInfo(
        string FileExtension,
        string MimeType,
        string? Language,
        string? Codec,
        long? Bitrate,
        bool IsCorrupted
    );
}

namespace Kafe.Data.Aggregates
{
    [Obsolete("Use the new universal ShardInfo projection instead.")]
    public interface IShardEntity : IEntity
    {
        ShardKind Kind { get; }

        [Hrib]
        string ArtifactId { get; }
    }

    [Obsolete("Use the new universal ShardInfo projection instead.")]
    public abstract record ShardInfoBase(
        [Hrib]
        string Id,
        CreationMethod CreationMethod,
        [Hrib] string ArtifactId,
        DateTimeOffset CreatedAt,
        string? FileName = null
    ) : IShardEntity
    {
        public abstract ShardKind Kind { get; }

        Hrib IEntity.Id => Id;
    }

    [Obsolete("Use the new universal ShardInfo projection instead.")]
    public record VideoShardInfo(
        [Hrib]
        string Id,
        CreationMethod CreationMethod,
        DateTimeOffset CreatedAt,
        [Hrib] string ArtifactId,
        ImmutableDictionary<string, MediaInfo> Variants,
        string? FileName = null
    ) : ShardInfoBase(Id, CreationMethod, ArtifactId, CreatedAt, FileName)
    {
        public override ShardKind Kind => ShardKind.Video;
    }

    [Obsolete("Use the new universal ShardInfo projection instead.")]
    public record ImageShardInfo(
        [Hrib]
        string Id,
        CreationMethod CreationMethod,
        [Hrib]
        string ArtifactId,
        DateTimeOffset CreatedAt,
        ImmutableDictionary<string, ImageInfo> Variants,
        string? FileName = null
    ) : ShardInfoBase(Id, CreationMethod, ArtifactId, CreatedAt, FileName)
    {
        public override ShardKind Kind => ShardKind.Image;
    }

    [Obsolete("Use the new universal ShardInfo projection instead.")]
    public record SubtitlesShardInfo(
        [Hrib]
        string Id,
        CreationMethod CreationMethod,
        [Hrib]
        string ArtifactId,
        DateTimeOffset CreatedAt,
        ImmutableDictionary<string, SubtitlesInfo> Variants,
        string? FileName = null
    ) : ShardInfoBase(Id, CreationMethod, ArtifactId, CreatedAt, FileName)
    {
        public override ShardKind Kind => ShardKind.Subtitles;
    }

    [Obsolete("Use the new universal ShardInfo projection instead.")]
    public record BlendShardInfo(
        [Hrib]
        string Id,
        string? FileName,
        CreationMethod CreationMethod,
        DateTimeOffset CreatedAt,
        [Hrib] string ArtifactId,
        ImmutableDictionary<string, Media.Deprecated.BlendInfo> Variants
    ) : ShardInfoBase(Id, CreationMethod, ArtifactId, CreatedAt, FileName)
    {
        public override ShardKind Kind => ShardKind.Blend;
    }
}

namespace Kafe.Data.Events
{
    [Obsolete("Use shard links instead.")]
    public record ShardVariantAdded(
        [Hrib] string ShardId,
        string Name,
        KafeObject Metadata,
        ExistingValueHandling ExistingValueHandling
    );

    [Obsolete("Use shard links instead.")]
    public record ShardVariantRemoved(
        [Hrib] string ShardId,
        string Name
    );
}

namespace Kafe.Legacy.Events
{
    internal sealed record LegacyShardCreated<TInfo>(
        string ShardId,
        string FileName,
        CreationMethod CreationMethod,
        long? FileLength,
        string? MimeType,
        KafeObject Payload,
        string ArtifactId,
        TInfo OriginalVariantInfo,
        string? OriginalFileName
    ) : ShardCreated(ShardId, FileName, CreationMethod, FileLength, MimeType, Payload);

    internal sealed record LegacyShardVariantAdded<TInfo>(
        string ShardId,
        string Name,
        KafeObject Metadata,
        TInfo Info
    ) : ShardVariantAdded(ShardId, Name, Metadata, ExistingValueHandling.MergeOrKeep);

    internal sealed record LegacyShardVariantRemoved(string ShardId, string Name)
        : ShardVariantRemoved(ShardId, Name);
}
