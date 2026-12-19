namespace Kafe.Media;

[StaticKafeType]
public record SubtitlesShardLink : IInheritingShardLink
{
    public static string Moniker => "subtitles";
}
