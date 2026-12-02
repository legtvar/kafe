using System;
using System.Threading.Tasks;

namespace Kafe.Core.Requirements;

public abstract class ShardRequirementHandlerBase<TRequirement> : IShardRequirementHandler
        where TRequirement : IRequirement
{
    bool IRequirementHandler.CanHandle(IRequirement requirement)
    {
        return requirement is TRequirement;
    }

    async ValueTask IRequirementHandler.Handle(IRequirementContext<IRequirement> context)
    {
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
