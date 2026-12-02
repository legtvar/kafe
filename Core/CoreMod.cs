using System;
using Kafe.Core.Diagnostics;
using Kafe.Diagnostics;

namespace Kafe.Core;

public sealed partial class CoreMod : IMod
{
    public static string Moniker => "core";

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

        c.AddDiagnosticPayload<AggregateDiagnostic>();
        c.AddDiagnosticPayload<GenericErrorDiagnostic>();
        c.AddDiagnosticPayload<ParameterDiagnostic>();
        c.AddDiagnosticPayload<BadHribDiagnostic>();
        c.AddDiagnosticPayload<AdditionalPropertiesNotAllowedDiagnostic>();
        c.AddDiagnosticPayload<MissingArtifactPropertyDiagnostic>();
        c.AddDiagnosticPayload<InternalErrorDiagnostic>(new DiagnosticPayloadRegistrationOptions
        {
            Moniker = "common-internal-error"
        });
    }
}
