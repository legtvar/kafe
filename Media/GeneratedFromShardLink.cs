namespace Kafe.Media;

[StaticKafeType]
public record GeneratedFromShardLink(
    Hrib? ConversionId
) : IShardLinkPayload
{
    public static string Moniker => "generated-from";
}
