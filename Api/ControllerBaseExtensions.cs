using System;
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

        public ActionResult KafeErrorResult(Diagnostic? diagnostic)
        {
            if (diagnostic is null)
            {
                throw new ArgumentNullException(nameof(diagnostic), "An error result cannot contain a null diagnostic.");
            }

            return controller.KafeErrorResult(diagnostic.Value);
        }

        public ActionResult KafeErrorResult(Diagnostic diagnostic)
        {
            var factory = controller.HttpContext.RequestServices.GetRequiredService<KafeProblemDetailsFactory>();
            return factory.CreateProblemDetails(diagnostic).ToActionResult();
        }
    }
}
