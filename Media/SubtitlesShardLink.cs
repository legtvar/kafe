namespace Kafe.Media;

[StaticKafeType]
public record SubtitlesShardLink : IShardLinkPayload
{
    public static string Moniker => "subtitles";
}
