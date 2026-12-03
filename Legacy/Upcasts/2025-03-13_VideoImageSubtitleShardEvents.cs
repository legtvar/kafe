#pragma warning disable 0618

using System;
using Kafe.Media;
using Kafe.Media.Deprecated;
using Marten.Services.Json.Transformations;
using SubtitlesInfo = Kafe.Media.Deprecated.SubtitlesInfo;
using MediaInfo = Kafe.Media.Deprecated.MediaInfo;
using ImageInfo = Kafe.Media.Deprecated.ImageInfo;
using BlobInfo = Kafe.Media.Deprecated.BlobInfo;

namespace Kafe.Data.Events
{
    [Obsolete("Use the new shard universal shard events instead.")]
    public interface IShardEvent
    {
        [Hrib]
        string ShardId { get; }
    }

    [Obsolete("Use the new shard universal shard events instead.")]
    public interface IShardCreated : IShardEvent
    {
        CreationMethod CreationMethod { get; }

        [Hrib]
        string ArtifactId { get; }
    }

    [Obsolete("Use the new shard universal shard events instead.")]
    public interface IShardVariantAdded : IShardEvent
    {
        string Name { get; }
    }

    [Obsolete("Use the new shard universal shard events instead.")]
    public interface IShardVariantRemoved : IShardEvent
    {
        string Name { get; }
    }

    [Obsolete("Use the new shard universal shard events instead.")]
    public interface ISubtitlesShardEvent : IShardEvent
    {
    }

    [Obsolete("Use the new shard universal shard events instead.")]
    public record SubtitlesShardCreated(
        [Hrib] string ShardId,
        CreationMethod CreationMethod,
        [Hrib] string ArtifactId,
        SubtitlesInfo OriginalVariantInfo,
        string? FileName = null
    ) : ISubtitlesShardEvent, IShardCreated;

    [Obsolete("Use the new shard universal shard events instead.")]
    public record SubtitlesShardVariantsAdded(
        [Hrib] string ShardId,
        string Name,
        SubtitlesInfo Info
    ) : ISubtitlesShardEvent, IShardVariantAdded;

    [Obsolete("Use the new shard universal shard events instead.")]
    public record SubtitlesShardVariantsRemoved(
        [Hrib] string ShardId,
        string Name
    ) : ISubtitlesShardEvent, IShardVariantRemoved;

    [Obsolete("Use the new shard universal shard events instead.")]
    public interface IVideoShardEvent : IShardEvent
    {
    }

    [Obsolete("Use the new shard universal shard events instead.")]
    public record VideoShardCreated(
        [Hrib] string ShardId,
        CreationMethod CreationMethod,
        [Hrib] string ArtifactId,
        MediaInfo OriginalVariantInfo,
        string? FileName = null
    ) : IVideoShardEvent, IShardCreated;

    [Obsolete("Use the new shard universal shard events instead.")]
    public record VideoShardVariantAdded(
        [Hrib] string ShardId,
        string Name,
        MediaInfo Info
    ) : IVideoShardEvent, IShardVariantAdded;

    [Obsolete("Use the new shard universal shard events instead.")]
    public record VideoShardVariantRemoved(
        [Hrib] string ShardId,
        string Name
    ) : IVideoShardEvent, IShardVariantRemoved;

    [Obsolete("Use the new shard universal shard events instead.")]
    public interface IImageShardEvent : IShardEvent
    {
    }

    [Obsolete("Use the new shard universal shard events instead.")]
    public record ImageShardCreated(
        [Hrib] string ShardId,
        CreationMethod CreationMethod,
        [Hrib] string ArtifactId,
        ImageInfo OriginalVariantInfo,
        string? FileName = null
    ) : IImageShardEvent, IShardCreated;

    [Obsolete("Use the new shard universal shard events instead.")]
    public record ImageShardVariantsAdded(
        [Hrib] string ShardId,
        string Name,
        ImageInfo Info
    ) : IImageShardEvent, IShardVariantAdded;

    [Obsolete("Use the new shard universal shard events instead.")]
    public record ImageShardVariantsRemoved(
        [Hrib] string ShardId,
        string Name
    ) : IImageShardEvent, IShardVariantRemoved;

    [Obsolete("Use the new shard universal shard events instead.")]
    public interface IBlendShardEvent : IShardEvent
    {
    }

    [Obsolete("Use the new shard universal shard events instead.")]
    public record BlendShardCreated(
        [Hrib] string ShardId,
        CreationMethod CreationMethod,
        [Hrib] string ArtifactId,
        BlendInfo OriginalVariantInfo
    ) : IBlendShardEvent, IShardCreated;

    [Obsolete("Use the new shard universal shard events instead.")]
    public record BlendShardVariantAdded(
        [Hrib] string ShardId,
        string Name,
        BlendInfo Info
    ) : IBlendShardEvent, IShardVariantAdded;

    [Obsolete("Use the new shard universal shard events instead.")]
    public record BlendShardVariantRemoved(
        [Hrib] string ShardId,
        string Name
    ) : IBlendShardEvent, IShardVariantRemoved;

    [Obsolete("Use the new shard universal shard events instead.")]
    public interface IBlobShardEvent : IShardEvent
    {
    }

    [Obsolete("Use the new shard universal shard events instead.")]
    public record BlobShardCreated(
        [Hrib] string ShardId,
        string? FileName,
        CreationMethod CreationMethod,
        [Hrib] string ArtifactId,
        BlobInfo Info
    ) : IBlobShardEvent, IShardCreated;

}

namespace Kafe.Data.Events.Upcasts
{
    internal class BlobShardCreatedUpcaster : EventUpcaster<BlobShardCreated, ShardCreated>
    {
        protected override ShardCreated Upcast(BlobShardCreated oldEvent)
        {
            return new ShardCreated(
                ShardId: oldEvent.ShardId,
                FileName: oldEvent.FileName ?? $"{oldEvent.ShardId}{oldEvent.Info.FileExtension}",
                CreationMethod: oldEvent.CreationMethod,
                FileLength: oldEvent.Info.FileLength,
                MimeType: oldEvent.Info.MimeType,
                Payload: new KafeObject(
                    Type: global::Kafe.CommonMod.Types.Shard.Blob,
                    new Kafe.BlobShard()
                )
            );
        }
    }

    internal class VideoShardCreatedUpcaster : EventUpcaster<VideoShardCreated, ShardCreated>
    {
        protected override ShardCreated Upcast(VideoShardCreated oldEvent)
        {
            return new ShardCreated(
                ShardId: oldEvent.ShardId,
                FileName: oldEvent.FileName ?? $"{oldEvent.ShardId}{oldEvent.OriginalVariantInfo.FileExtension}",
                CreationMethod: oldEvent.CreationMethod,
                FileLength: oldEvent.OriginalVariantInfo.FileLength,
                MimeType: oldEvent.OriginalVariantInfo.MimeType,
                Payload: new KafeObject(
                    Type: new KafeType("media", "shard", "video", false),
                    oldEvent.OriginalVariantInfo
                )
            );
        }
    }

    internal class VideoShardVariantAddedUpcaster : EventUpcaster<VideoShardVariantAdded, ShardVariantAdded>
    {
        protected override ShardVariantAdded Upcast(VideoShardVariantAdded oldEvent)
        {
            return new ShardVariantAdded(
                ShardId: oldEvent.ShardId,
                Name: oldEvent.Name,
                ExistingValueHandling: ExistingValueHandling.MergeOrKeep,
                Metadata: new KafeObject(
                    Type: new KafeType("media", "shard", "video", false),
                    oldEvent.Info
                )
            );
        }
    }

    internal class VideoShardVariantRemovedUpcaster : EventUpcaster<VideoShardVariantRemoved, ShardVariantRemoved>
    {
        protected override ShardVariantRemoved Upcast(VideoShardVariantRemoved oldEvent)
        {
            return new ShardVariantRemoved(
                ShardId: oldEvent.ShardId,
                Name: oldEvent.Name
            );
        }
    }

    internal class ImageShardCreatedUpcaster : EventUpcaster<ImageShardCreated, ShardCreated>
    {
        protected override ShardCreated Upcast(ImageShardCreated oldEvent)
        {
            return new ShardCreated(
                ShardId: oldEvent.ShardId,
                FileName: oldEvent.FileName ?? $"{oldEvent.ShardId}{oldEvent.OriginalVariantInfo.FileExtension}",
                CreationMethod: oldEvent.CreationMethod,
                FileLength: null,
                MimeType: oldEvent.OriginalVariantInfo.MimeType,
                Payload: new KafeObject(
                    Type: new KafeType("media", "shard", "image", false),
                    oldEvent.OriginalVariantInfo
                )
            );
        }
    }

    internal class ImageShardVariantsAddedUpcaster : EventUpcaster<ImageShardVariantsAdded, ShardVariantAdded>
    {
        protected override ShardVariantAdded Upcast(ImageShardVariantsAdded oldEvent)
        {
            return new ShardVariantAdded(
                ShardId: oldEvent.ShardId,
                Name: oldEvent.Name,
                ExistingValueHandling: ExistingValueHandling.MergeOrKeep,
                Metadata: new KafeObject(
                    Type: new KafeType("media", "shard", "image", false),
                    oldEvent.Info
                )
            );
        }
    }

    internal class ImageShardVariantsRemovedUpcaster : EventUpcaster<ImageShardVariantsRemoved, ShardVariantRemoved>
    {
        protected override ShardVariantRemoved Upcast(ImageShardVariantsRemoved oldEvent)
        {
            return new ShardVariantRemoved(
                ShardId: oldEvent.ShardId,
                Name: oldEvent.Name
            );
        }
    }

    internal class SubtitlesShardCreatedUpcaster : EventUpcaster<SubtitlesShardCreated, ShardCreated>
    {
        protected override ShardCreated Upcast(SubtitlesShardCreated oldEvent)
        {
            return new ShardCreated(
                ShardId: oldEvent.ShardId,
                FileName: oldEvent.FileName ?? $"{oldEvent.ShardId}{oldEvent.OriginalVariantInfo.FileExtension}",
                CreationMethod: oldEvent.CreationMethod,
                FileLength: null,
                MimeType: oldEvent.OriginalVariantInfo.MimeType,
                Payload: new KafeObject(
                    Type: new KafeType("media", "shard", "subtitles", false),
                    oldEvent.OriginalVariantInfo
                )
            );
        }
    }

    internal class SubtitlesShardVariantsAddedUpcaster : EventUpcaster<SubtitlesShardVariantsAdded, ShardVariantAdded>
    {
        protected override ShardVariantAdded Upcast(SubtitlesShardVariantsAdded oldEvent)
        {
            return new ShardVariantAdded(
                ShardId: oldEvent.ShardId,
                Name: oldEvent.Name,
                ExistingValueHandling: ExistingValueHandling.MergeOrKeep,
                Metadata: new KafeObject(
                    Type: new KafeType("media", "shard", "subtitles", false),
                    oldEvent.Info
                )
            );
        }
    }

    internal class SubtitlesShardVariantsRemovedUpcaster
        : EventUpcaster<SubtitlesShardVariantsRemoved, ShardVariantRemoved>
    {
        protected override ShardVariantRemoved Upcast(SubtitlesShardVariantsRemoved oldEvent)
        {
            return new ShardVariantRemoved(
                ShardId: oldEvent.ShardId,
                Name: oldEvent.Name
            );
        }
    }

    internal class BlendShardCreatedUpcaster : EventUpcaster<BlendShardCreated, ShardCreated>
    {
        protected override ShardCreated Upcast(BlendShardCreated oldEvent)
        {
            return new ShardCreated(
                ShardId: oldEvent.ShardId,
                FileName: $"{oldEvent.ShardId}{oldEvent.OriginalVariantInfo.FileExtension}",
                CreationMethod: oldEvent.CreationMethod,
                FileLength: null,
                MimeType: oldEvent.OriginalVariantInfo.MimeType,
                Payload: new KafeObject(
                    Type: new KafeType("mate", "shard", "blend", false),
                    oldEvent.OriginalVariantInfo
                )
            );
        }
    }

    internal class BlendShardVariantAddedUpcaster : EventUpcaster<BlendShardVariantAdded, ShardVariantAdded>
    {
        protected override ShardVariantAdded Upcast(BlendShardVariantAdded oldEvent)
        {
            return new ShardVariantAdded(
                ShardId: oldEvent.ShardId,
                Name: oldEvent.Name,
                ExistingValueHandling: ExistingValueHandling.MergeOrKeep,
                Metadata: new KafeObject(
                    Type: new KafeType("mate", "shard", "blend", false),
                    oldEvent.Info
                )
            );
        }
    }

    internal class BlendShardVariantRemovedUpcaster
        : EventUpcaster<BlendShardVariantRemoved, ShardVariantRemoved>
    {
        protected override ShardVariantRemoved Upcast(BlendShardVariantRemoved oldEvent)
        {
            return new ShardVariantRemoved(
                ShardId: oldEvent.ShardId,
                Name: oldEvent.Name
            );
        }
    }
}
