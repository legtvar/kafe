using System;
using System.Collections;
using System.Threading.Tasks;
using Kafe.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Kafe.Requirements;

public abstract class ShardRequirementHandlerBase<TRequirement> : IShardRequirementHandler
        where TRequirement : IRequirement
{
    bool IRequirementHandler.CanHandle(IRequirement requirement)
    {
        return requirement is TRequirement;
    }

    async ValueTask IRequirementHandler.Handle(IRequirementContext<IRequirement> context)
    {
        if (context.RawTarget.Type.IsArray && context.Target is IEnumerable targets)
        {
            foreach (var target in targets)
            {
                if (target is null)
                {
                    context.ReportIncompatible();
                    continue;
                }

                var validator = context.ServiceProvider.GetRequiredService<RequirementValidator>();
                var diagnostics = await validator.ValidateRequirement(
                    context.Requirement,
                    new KafeObject(context.RawTarget.Type.GetElementType(), target),
                    context.CancellationToken
                );
                foreach (var diagnostic in diagnostics)
                {
                    context.Report(diagnostic);
                }
            }

            return;
        }

        var shard = await context.RequireShard() ?? default;
        if (shard is not null)
        {
            await Handle(new ShardRequirementContext<TRequirement>(ConvertContext(context), shard));
        }
    }


    ValueTask IShardRequirementHandler.Handle(
        IShardRequirementContext<IRequirement> context
    )
    {
        return Handle((IShardRequirementContext<TRequirement>)context);
    }

    private static IRequirementContext<TRequirement> ConvertContext(IRequirementContext<IRequirement> context)
    {
        if (context is IRequirementContext<TRequirement> concreteContext)
        {
            return concreteContext;
        }

        if (context.Requirement is not TRequirement concreteRequirement)
        {
            throw new InvalidOperationException(
                "This requirement handler cannot be given a context for "
                + $@"a requirement of type '{context.Requirement.GetType()}'.");
        }

        return new RequirementContext<TRequirement>(
            requirement: concreteRequirement,
            target: context.RawTarget,
            serviceProvider: context.ServiceProvider,
            cancellationToken: context.CancellationToken)
        {
            Diagnostics = context.Diagnostics
        };
    }

    public abstract ValueTask Handle(IShardRequirementContext<TRequirement> context);
}
