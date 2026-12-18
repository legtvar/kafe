namespace Kafe.Media;

[StaticKafeType]
public record VideoConversionShardLink(
    Hrib? VideoConversionId
) : IGeneratedShardLink
{
    public static string Moniker => "video-conversion";
}
