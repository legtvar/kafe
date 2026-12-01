using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace Kafe.Api;

public class KafeProblemDetailsClientErrorFactory(
    KafeProblemDetailsFactory pdFactory
) : IClientErrorFactory
{
    public IActionResult? GetClientError(ActionContext actionContext, IClientErrorActionResult clientError)
    {
        if (clientError.StatusCode is int statusCode and not 400)
        {
            return pdFactory.CreateProblemDetails(pdFactory.CreateDiagnostic(statusCode)).ToActionResult();
        }

        return pdFactory.CreateProblemDetails(pdFactory.CreateDiagnostic(actionContext.ModelState)).ToActionResult();
    }
}
