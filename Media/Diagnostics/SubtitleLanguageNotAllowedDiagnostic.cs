namespace Kafe.Media.Diagnostics;

[StaticKafeType]
public record SubtitleLanguageNotAllowedDiagnostic(
    string ShardName,
    Hrib ShardId,
    string? Language,
    string RequiredLanguage
) : IDiagnosticPayload
{
    public static string Moniker => "subtitle-language-not-allowed";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Subtitle Language Not Allowed"),
        (Const.CzechCulture, "Nepovolený jazyk titulků")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (
            Const.InvariantCulture,
            "Shard '{ShardName}' contains subtitles in '{Language}', but only '{RequiredLanguage}' is allowed."
        ),
        (
            Const.CzechCulture,
            "Střípek '{ShardName}' obsahuje titulky v jazyce '{Language}', ale povolen je pouze jazyk '{RequiredLanguage}'."
        )
    );
}
