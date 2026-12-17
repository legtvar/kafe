using System;
using System.Threading;
using Kafe.Api;
using Kafe.Api.Diagnostics;
using Kafe.Api.Options;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Xunit;

namespace Kafe.Tests;

public class KafeProblemDetailsFactoryTests
{
    [Fact]
    public void KafeProblemDetailsFactory_ValidModelState_ReturnsModelState()
    {
        var context = CreateContext();

        var result = CreateFactory().CreateDiagnostic(context);

        Assert.False(result.HasError);
        Assert.Same(context.ModelState, result.Value);
    }

    [Fact]
    public void KafeProblemDetailsFactory_NestedPropertyError_CreatesValidatedParameterPath()
    {
        var context = CreateContext();
        context.ModelState.AddModelError("Items[0].Name", "Required");

        var result = CreateFactory().CreateDiagnostic(context);

        Assert.True(result.HasError);
        var diagnostic = GetSingleDiagnostic(result);
        Assert.NotNull(diagnostic.ParameterPath);
        Assert.Equal(typeof(TestRequest), diagnostic.ParameterPath.RootType);
        Assert.Equal("/Items/0/Name", diagnostic.ParameterPath.ToJsonPointer());
    }

    [Fact]
    public void KafeProblemDetailsFactory_MultipleErrorsForOneProperty_FlattensErrorsIntoBadRequest()
    {
        var context = CreateContext();
        context.ModelState.AddModelError("Items[0].Name", "Required");
        context.ModelState.AddModelError("Items[0].Name", "Too short");

        var result = CreateFactory().CreateDiagnostic(context);

        Assert.True(result.HasError);
        var diagnostic = Assert.IsType<Diagnostic>(result.Diagnostic);
        Assert.IsType<BadRequestDiagnostic>(diagnostic.Payload);
        Assert.Equal(2, diagnostic.Children.Length);
        Assert.All(diagnostic.Children, child =>
        {
            Assert.IsType<MvcModelDiagnostic>(child.Payload);
            Assert.NotNull(child.ParameterPath);
            Assert.Equal("/Items/0/Name", child.ParameterPath.ToJsonPointer());
        });
    }

    [Fact]
    public void KafeProblemDetailsFactory_ScalarActionParameter_ReturnsRootPointer()
    {
        var context = CreateContext();
        context.ModelState.AddModelError("id", "Required");

        var result = CreateFactory().CreateDiagnostic(context);

        var diagnostic = GetSingleDiagnostic(result);
        Assert.NotNull(diagnostic.ParameterPath);
        Assert.Equal(typeof(string), diagnostic.ParameterPath.RootType);
        Assert.Equal(string.Empty, diagnostic.ParameterPath.ToJsonPointer());
    }

    [Fact]
    public void KafeProblemDetailsFactory_UnknownParameter_LeavesDiagnosticWithoutPath()
    {
        var context = CreateContext();
        context.ModelState.AddModelError("Missing.Name", "Invalid");

        var result = CreateFactory().CreateDiagnostic(context);

        var diagnostic = GetSingleDiagnostic(result);
        Assert.Null(diagnostic.ParameterPath);
    }

    private static Diagnostic GetSingleDiagnostic(Err<ModelStateDictionary> result)
    {
        Assert.True(result.HasError);
        var diagnostic = Assert.IsType<Diagnostic>(result.Diagnostic);
        Assert.IsType<BadRequestDiagnostic>(diagnostic.Payload);
        return Assert.Single(diagnostic.Children);
    }

    private static ActionContext CreateContext()
    {
        return new ActionContext(
            new DefaultHttpContext(),
            new RouteData(),
            new ActionDescriptor
            {
                Parameters =
                [
                    new ParameterDescriptor { Name = "request", ParameterType = typeof(TestRequest) },
                    new ParameterDescriptor { Name = "id", ParameterType = typeof(string) },
                    new ParameterDescriptor { Name = "ct", ParameterType = typeof(CancellationToken) }
                ]
            }
        );
    }

    private static KafeProblemDetailsFactory CreateFactory()
    {
        return new KafeProblemDetailsFactory(
            new KafeTypeRegistry(),
            Options.Create(new ApiBehaviorOptions()),
            Options.Create(new ApiOptions()),
            Options.Create(new JsonOptions()),
            new HttpContextAccessor()
        );
    }

    private sealed record TestRequest(TestItem[] Items);

    private sealed record TestItem(string Name);
}
