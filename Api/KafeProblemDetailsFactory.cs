using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Threading;
using Kafe.Api.Diagnostics;
using Kafe.Api.Options;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Options;

namespace Kafe.Api;

public class KafeProblemDetailsFactory(
    KafeTypeRegistry typeRegistry,
    IOptions<ApiBehaviorOptions> apiBehaviorOptions,
    IOptions<ApiOptions> apiOptions,
    IOptions<JsonOptions> jsonOptions,
    IHttpContextAccessor httpContextAccessor
) : ProblemDetailsFactory
{
    public KafeProblemDetails CreateProblemDetails(Diagnostic diagnostic)
    {
        // TODO: handle localization using Content-Language, Accept-Language, and the user's preferred language
        var diagnosticMessage = diagnostic.ToDiagnosticMessage(
            typeRegistry,
            Const.InvariantCulture,
            jsonOptions.Value.JsonSerializerOptions
        );
        var metadataUrl = $"/api/v1/metadata/diagnostic?type={WebUtility.UrlEncode(diagnosticMessage.Type.ToString())}";
        return new KafeProblemDetails
        {
            Type = new Uri(new Uri(apiOptions.Value.BaseUrl), metadataUrl).AbsoluteUri,
            Title = diagnosticMessage.Title,
            Detail = diagnosticMessage.Message,
            // NB: Child diagnostics are converted recursively by ToDiagnosticMessage.
            Diagnostic = diagnosticMessage,
            TraceId = Activity.Current?.Id ?? httpContextAccessor.HttpContext?.TraceIdentifier,
            Status = diagnostic.Payload is AspProblemDiagnostic aspProblem
                ? aspProblem.ProblemStatusCode
                : 400 // TODO: set proper status codes that fit the primary diagnostic payload
        };
    }


    public override KafeProblemDetails CreateProblemDetails(
        HttpContext httpContext,
        int? statusCode = null,
        string? title = null,
        string? type = null,
        string? detail = null,
        string? instance = null
    )
    {
        return CreateProblemDetails(CreateDiagnostic(statusCode ?? 500, title, type, detail, instance));
    }

    public override ValidationProblemDetails CreateValidationProblemDetails(
        HttpContext httpContext,
        ModelStateDictionary modelStateDictionary,
        int? statusCode = null,
        string? title = null,
        string? type = null,
        string? detail = null,
        string? instance = null
    )
    {
        throw new NotSupportedException(
            $"{nameof(KafeProblemDetailsFactory)} does not support {nameof(ValidationProblemDetails)}. "
            + "Use parameter-bound diagnostics instead."
        );
    }

    public Err<ModelStateDictionary> CreateDiagnostic(
        ActionContext actionContext,
        int skipFrames = 1
    )
    {
        var modelState = actionContext.ModelState;
        if (modelState.IsValid)
        {
            return modelState;
        }

        var errors = ImmutableArray.CreateBuilder<Diagnostic>();
        foreach (var (parameter, entry) in modelState)
        {
            var entryErrors = ImmutableArray.CreateBuilder<Diagnostic>();
            foreach (var validationError in entry.Errors)
            {
                entryErrors.Add(
                    new Diagnostic(
                        new MvcModelDiagnostic(validationError.ErrorMessage),
                        stackTrace: validationError.Exception?.StackTrace,
                        skipFrames: skipFrames + 1 // NB: The plus one account for the ctor itself.
                    )
                );
            }

            if (entryErrors.Count > 0)
            {
                TryCreateParameterPath(actionContext, parameter, out var parameterPath);
                foreach (var diagnostic in entryErrors)
                {
                    errors.Add(parameterPath is null
                        ? diagnostic
                        : diagnostic with { ParameterPath = parameterPath });
                }
            }
        }

        return new Diagnostic(
            new BadRequestDiagnostic(),
            children: errors.ToImmutable(),
            skipFrames: skipFrames + 1
        );
    }

    private static bool TryCreateParameterPath(
        ActionContext actionContext,
        string parameter,
        out DiagnosticParameterPath? parameterPath
    )
    {
        parameterPath = null;
        var segments = ParseParameter(parameter);
        if (segments is null)
        {
            return false;
        }

        foreach (var actionParameter in actionContext.ActionDescriptor.Parameters)
        {
            if (actionParameter.ParameterType == typeof(CancellationToken))
            {
                continue;
            }

            if (string.Equals(parameter, actionParameter.Name, StringComparison.OrdinalIgnoreCase))
            {
                parameterPath = DiagnosticParameterPath.Create(actionParameter.ParameterType);
                return true;
            }

            if (TryCreateParameterPath(actionParameter.ParameterType, segments, out parameterPath))
            {
                return true;
            }

            if (segments.Count > 0
                && string.Equals(segments[0], actionParameter.Name, StringComparison.OrdinalIgnoreCase)
                && TryCreateParameterPath(actionParameter.ParameterType, segments.Skip(1), out parameterPath))
            {
                return true;
            }
        }

        return false;
    }

    private static bool TryCreateParameterPath(
        Type rootType,
        IEnumerable<string> segments,
        out DiagnosticParameterPath? parameterPath
    )
    {
        try
        {
            parameterPath = DiagnosticParameterPath.Create(rootType, segments);
            return true;
        }
        catch (ArgumentException)
        {
            parameterPath = null;
            return false;
        }
    }

    private static List<string>? ParseParameter(string parameter)
    {
        if (parameter.Length == 0)
        {
            return [];
        }

        var segments = new List<string>();
        var start = 0;
        for (var i = 0; i < parameter.Length; i++)
        {
            if (parameter[i] == '.')
            {
                if (i == start)
                {
                    return null;
                }

                segments.Add(parameter[start..i]);
                start = i + 1;
                continue;
            }

            if (parameter[i] != '[')
            {
                continue;
            }

            if (i > start)
            {
                segments.Add(parameter[start..i]);
            }

            var end = parameter.IndexOf(']', i + 1);
            if (end < 0 || end == i + 1)
            {
                return null;
            }

            segments.Add(parameter[(i + 1)..end]);
            start = end + 1;
            if (start < parameter.Length)
            {
                if (parameter[start] != '.' || start + 1 == parameter.Length)
                {
                    return null;
                }

                start++;
            }

            i = start - 1;
        }

        if (start < parameter.Length)
        {
            segments.Add(parameter[start..]);
        }
        else if (parameter[^1] == '.')
        {
            return null;
        }

        return segments;
    }

    public Diagnostic CreateDiagnostic(
        int statusCode,
        string? title = null,
        string? type = null,
        string? detail = null,
        string? instance = null,
        int skipFrames = 1 // the 1 accounts for the frame of this Create method
    )
    {
        if (apiBehaviorOptions.Value.ClientErrorMapping.TryGetValue(statusCode, out var clientErrorData))
        {
            title ??= clientErrorData.Title;
            type ??= clientErrorData.Link;
        }

        return new Diagnostic(
            new AspProblemDiagnostic(
                ProblemStatusCode: statusCode,
                ProblemTitle: title,
                ProblemType: type,
                ProblemDetail: detail,
                ProblemInstance: instance
            ),
            skipFrames: skipFrames + 1
        );
    }
}
