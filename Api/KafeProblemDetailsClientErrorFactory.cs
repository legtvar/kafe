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

        var result = pdFactory.CreateDiagnostic(actionContext);
        return result.HasError
            ? pdFactory.CreateProblemDetails(result.Diagnostic.Value).ToActionResult()
            : null;
    }
}
