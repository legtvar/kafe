using System;
using Kafe.Diagnostics;

namespace Kafe;

public sealed partial class CommonMod : IMod
{
    public static string Moniker => "common";

    public void Configure(ModContext c)
    {
        // CLR builtins and diagnostic payloads owned by Kafe.Common cannot be assigned
        // to a mod through assembly-local source generation.
        c.AddScalar<LocalizedString>(new ScalarRegistrationOptions
        {
            Title = LocalizedString.Create(
                (Const.InvariantCulture, "Localized string"),
                (Const.CzechCulture, "Lokalizovaný řetězec")
            ),
            Converter = new LocalizedStringJsonConverter(),
        });
        c.AddScalar(typeof(DateTimeOffset?), new ScalarRegistrationOptions
        {
            Moniker = "date-time",
            Title = LocalizedString.Create(
                (Const.InvariantCulture, "Date-time"),
                (Const.CzechCulture, "Datum/čas")
            )
        });
        c.AddScalar(typeof(string), new ScalarRegistrationOptions
        {
            Moniker = "string",
            Title = LocalizedString.Create(
                (Const.InvariantCulture, "String"),
                (Const.CzechCulture, "Řetězec")
            )
        });
        c.AddScalar(typeof(decimal?), new ScalarRegistrationOptions
        {
            Moniker = "number",
            Title = LocalizedString.Create(
                (Const.InvariantCulture, "Number"),
                (Const.CzechCulture, "Číslo")
            )
        });
        c.AddScalar(typeof(bool), new ScalarRegistrationOptions
        {
            Moniker = "boolean",
            Title = LocalizedString.Create(
                (Const.InvariantCulture, "Boolean"),
                (Const.CzechCulture, "Pravdivostní hodnota")
            )
        });

        c.AddDiagnosticPayload<AggregateDiagnostic>();
        c.AddDiagnosticPayload<GenericErrorDiagnostic>();
        c.AddDiagnosticPayload<ParameterDiagnostic>();
        c.AddDiagnosticPayload<BadHribDiagnostic>();
        c.AddDiagnosticPayload<AdditionalPropertiesNotAllowedDiagnostic>();
        c.AddDiagnosticPayload<MissingArtifactPropertyDiagnostic>();
        c.AddDiagnosticPayload<InternalErrorDiagnostic>();
    }
}
