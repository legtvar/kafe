using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Kafe.Media;

[StaticKafeType, ShardAnalyzer(typeof(ImageShardAnalyzer))]
public record ImageInfo(
    string FileExtension,
    string MimeType,
    string FormatName,
    int Width,
    int Height,
    bool IsCorrupted = false
) : IShardPayload
{
    public static string Moniker => "image";

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Image"),
        (Const.CzechCulture, "Obrázek")
    );

    public static ImageInfo Invalid { get; } = new(
        FileExtension: Const.InvalidFileExtension,
        MimeType: Const.InvalidMimeType,
        FormatName: Const.InvalidFormatName,
        Width: -1,
        Height: -1,
        IsCorrupted: true
    );
}
