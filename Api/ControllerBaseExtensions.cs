using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Kafe.Api;

public static class ControllerBaseExtensions
{
    extension(ControllerBase controller)
    {
        public ActionResult KafeErrResult<T>(Err<T> err)
        {
            if (err.HasError)
            {
                var factory = controller.HttpContext.RequestServices.GetRequiredService<KafeProblemDetailsFactory>();
                return factory.CreateProblemDetails(err.Diagnostic.Value).ToActionResult();
            }

            return new OkObjectResult(err.Value);
        }

        public ActionResult KafeErrorResult(params ImmutableArray<Diagnostic?> diagnostics)
        {
            var nonNullDiagnostics = diagnostics.Select(d => d ?? throw new ArgumentException(
                "An error result cannot contain a null diagnostic.",
                nameof(diagnostics)
            ));
            return controller.KafeErrorResult(nonNullDiagnostics);
        }

        public ActionResult KafeErrorResult(params IEnumerable<Diagnostic> diagnostics)
        {
            var diagnostic = Diagnostic.Aggregate(diagnostics);
            var factory = controller.HttpContext.RequestServices.GetRequiredService<KafeProblemDetailsFactory>();
            return factory.CreateProblemDetails(diagnostic).ToActionResult();
        }
    }
}
