namespace Kafe.Media;

[StaticKafeType]
public record VideoConversionShardLink(
    Hrib? VideoConversionId
) : IGeneratedFromShardLink
{
    public static string Moniker => "video-conversion";
}
