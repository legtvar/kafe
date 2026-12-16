using System;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Kafe.Api;

public class ConfigureApiBehaviorOptions : IConfigureOptions<ApiBehaviorOptions>
{
    public void Configure(ApiBehaviorOptions o)
    {
        o.InvalidModelStateResponseFactory = ctx =>
        {
            var factory = ctx.HttpContext.RequestServices.GetRequiredService<KafeProblemDetailsFactory>();
            var result = factory.CreateDiagnostic(
                ctx,
                skipFrames: 2 // skip the Create method and this lambda
            );
            if (result.HasError)
            {
                return factory.CreateProblemDetails(result.Diagnostic.Value).ToActionResult();
            }

            throw new InvalidOperationException(
                "The invalid model state response factory was invoked with a valid model state."
            );
        };
    }
}
