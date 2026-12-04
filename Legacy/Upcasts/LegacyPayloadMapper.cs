#pragma warning disable 0618

using System.Linq;

namespace Kafe.Legacy.Upcasts;

internal static class LegacyPayloadMapper
{
    public static KafeObject Map(Media.Deprecated.MediaInfo info)
    {
        return new KafeObject(
            Media.MediaMod.Types.Shard.Media,
            new Media.MediaInfo(
                info.FileExtension,
                info.FormatName,
                info.MimeType,
                info.FileLength,
                info.Duration,
                info.Bitrate,
                [.. info.VideoStreams.Select(s => new Media.VideoStreamInfo(
                    s.Codec,
                    s.Bitrate,
                    s.Width,
                    s.Height,
                    s.Framerate
                ))],
                [.. info.AudioStreams.Select(s => new Media.AudioStreamInfo(
                    s.Codec,
                    s.Bitrate,
                    s.Channels,
                    s.SampleRate
                ))],
                [.. info.SubtitleStreams.Select(s => new Media.SubtitleStreamInfo(
                    s.Language,
                    s.Codec,
                    s.Bitrate
                ))],
                info.IsCorrupted,
                info.Error
            )
        );
    }

    public static KafeObject Map(Media.Deprecated.ImageInfo info)
    {
        return new KafeObject(
            Media.MediaMod.Types.Shard.Image,
            new Media.ImageInfo(
                info.FileExtension,
                info.MimeType,
                info.FormatName,
                info.Width,
                info.Height,
                info.IsCorrupted
            )
        );
    }

    public static KafeObject Map(Media.Deprecated.SubtitlesInfo info)
    {
        return new KafeObject(
            Media.MediaMod.Types.Shard.Subtitles,
            new Media.SubtitlesInfo(
                info.FileExtension,
                info.MimeType,
                info.Language,
                info.Codec,
                info.Bitrate,
                info.IsCorrupted
            )
        );
    }

    public static KafeObject Map(Media.Deprecated.BlendInfo info)
    {
        return new KafeObject(
            Mate.MateMod.Types.Shard.Blend,
            new Mate.BlendInfo(
                info.FileExtension,
                info.MimeType,
                Tests: null,
                info.Error
            )
        );
    }

    public static KafeObject Map(Media.Deprecated.BlobInfo info)
    {
        return new KafeObject(CommonMod.Types.Shard.Blob, new BlobShard());
    }
}
