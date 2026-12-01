using System;
using System.Collections.Immutable;

namespace Kafe.Media;

[StaticKafeType, ShardAnalyzer(typeof(MediaShardAnalyzer))]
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
) : IShardPayload
{
    public static string Moniker => "video";

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Audiovisual file"),
        (Const.CzechCulture, "Audiovizuální soubor")
    );

    public static MediaInfo Invalid { get; } = new(
        FileExtension: Const.InvalidFileExtension,
        FormatName: Const.InvalidFormatName,
        MimeType: Const.InvalidMimeType,
        FileLength: -1,
        Duration: TimeSpan.Zero,
        Bitrate: 0,
        VideoStreams: ImmutableArray<VideoStreamInfo>.Empty,
        AudioStreams: ImmutableArray<AudioStreamInfo>.Empty,
        SubtitleStreams: ImmutableArray<SubtitleStreamInfo>.Empty,
        IsCorrupted: true,
        Error: null);
}
