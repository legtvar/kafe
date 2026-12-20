using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace Kafe.Mate;

[StaticKafeType, ShardAnalyzer(typeof(BlendShardAnalyzer))]
public record BlendInfo(
    string FileExtension = Const.BlendFileExtension,
    string MimeType = Const.BlendMimeType,
    string? Error = null
): IShardPayload
{
    public static string Moniker => "blend";

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Blender scene"),
        (Const.CzechCulture, "Blender scéna")
    );

    public static BlendInfo CreateInvalid(string? errorMessage = null)
    {
        return new BlendInfo(
            FileExtension: Const.InvalidFileExtension,
            MimeType: Const.InvalidMimeType,
            Error: errorMessage ?? "This BlendInfo is Invalid."
        );
    }
}
