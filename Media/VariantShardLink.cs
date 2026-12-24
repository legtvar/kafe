namespace Kafe.Media;

[StaticKafeType]
public record VariantShardLink : IShardLinkPayload
{
    public static string Moniker => "variant";

    public string? Preset { get; init; }
}
