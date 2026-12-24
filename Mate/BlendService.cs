using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using Kafe.Data;
using Kafe.Data.Aggregates;
using Kafe.Data.Services;
using Kafe.Mate.Diagnostics;
using Marten;
using Marten.Linq;

namespace Kafe.Mate;

public class BlendService(
    IHttpClientFactory httpClientFactory
)
{
    public const string TestEndpoint = "/test";

    public async Task<Err<PigeonsTestResponse>> TestBlend(PigeonsTestRequest testRequest, CancellationToken ct)
    {
        var client = httpClientFactory.CreateClient("Pigeons");
        var response = await client.PostAsJsonAsync(TestEndpoint, testRequest, cancellationToken: ct);
        var content = await response.Content.ReadFromJsonAsync<PigeonsTestResponse>(cancellationToken: ct);
        if (content is null)
        {
            return Err.Fail(new PigeonsFailedToRunDiagnostic("Could not read test results."));
        }

        return content;
    }

    private static DiagnosticSeverity StatusToDiagnosticKind(string status)
    {
        return status switch
        {
            "INIT" or "OK" or "SKIPPED" => DiagnosticSeverity.Info,
            "WARNING" => DiagnosticSeverity.Warning,
            "ERROR" or "CRASHED" => DiagnosticSeverity.Error,
            _ => DiagnosticSeverity.Info
        };
    }


    public static Err<bool> ValidatePigeons(PigeonsTestResponse response)
    {
        var diagnostics = ImmutableArray.CreateBuilder<Diagnostic>();
        if (response.Error is not null)
        {
            diagnostics.Add(Diagnostic.Fail(new PigeonsFailedToRunDiagnostic(response.Error)));
        }
        else if (response.Tests is null)
        {
            diagnostics.Add(Diagnostic.Fail(new MissingPigeonsTestResultDiagnostic()));
        }

        diagnostics.AddRange((response.Tests ?? []).Select(t => new Diagnostic(
            new PigeonsTestDiagnostic(
                Label: t.Label,
                Datablock: t.Datablock,
                InnerMessage: t.Message,
                Traceback: t.Traceback
            ),
            severityOverride: StatusToDiagnosticKind(t.State ?? string.Empty)
        )));
        if (diagnostics.Count > 0)
        {
            return new Diagnostic(
                new PigeonsValidationFailedDiagnostic(),
                children: diagnostics.ToImmutable()
            );
        }

        return true;
    }
}
