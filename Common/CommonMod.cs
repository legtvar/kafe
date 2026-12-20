using Kafe.Diagnostics;

namespace Kafe;

public sealed partial class CommonMod : IMod
{
    public static string Moniker => "common";

    public void Configure(ModContext c)
    {
        c.AddEntity<IArtifact>(new EntityRegistrationOptions { Moniker = "artifact" });
        c.AddDiagnosticPayload<GenericErrorDiagnostic>();
        c.AddDiagnosticPayload<UninitializedErrDiagnostic>();
        c.AddDiagnosticPayload<BadHribDiagnostic>();
        c.AddDiagnosticPayload<AdditionalPropertiesNotAllowedDiagnostic>();
        c.AddDiagnosticPayload<MissingArtifactPropertyDiagnostic>();
        c.AddDiagnosticPayload<InternalErrorDiagnostic>();
    }
}
