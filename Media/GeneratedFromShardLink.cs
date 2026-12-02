namespace Kafe.Media;

[StaticKafeType]
public record GeneratedFromShardLink(
    Hrib? VideoConversionId
) : IShardLinkPayload
{
    public static string Moniker => "generated-from";
}
