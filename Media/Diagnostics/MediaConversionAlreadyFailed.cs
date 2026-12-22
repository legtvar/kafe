using System;

namespace Kafe.Media.Diagnostics;

[StaticKafeType]
public class MediaConversionAlreadyFailed(
    Hrib ConversionId
) : IDiagnosticPayload
{
    public static string Moniker => "media-conversion-already-failed";
    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Media Conversion Has Already Failed"),
        (Const.CzechCulture, "Konverze média již selhala"),
        (Const.SlovakCulture, "Konverzia média už zlyhala")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (
            Const.InvariantCulture,
            "Cannot perform conversion '{ConversionId}' because it has already failed. Please create another conversion."
        ),
        (
            Const.CzechCulture,
            "Konverzi média '{ConversionId}' nelze provést, jelikož již selhala. Prosím, zahajte konverzi znovu."
        ),
        (
            Const.SlovakCulture,
            "Konverziu média '{ConversionId}' nie je možné vykonať, keďže už zlyhala. Prosím, začnite konverziu znova."
        )
    );
}
