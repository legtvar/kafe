using System.Collections;
using System.Linq;
using System.Threading.Tasks;
using Kafe.Core.Diagnostics;

namespace Kafe.Core.Requirements;

[StaticKafeType, RequirementHandler(typeof(ArrayLengthRequirementHandler))]
public record ArrayLengthRequirement(
    int? Min,
    int? Max
) : IRequirement
{
    public static string Moniker => "array-length";
}

public sealed class ArrayLengthRequirementHandler : RequirementHandlerBase<ArrayLengthRequirement>
{
    public override ValueTask Handle(IRequirementContext<ArrayLengthRequirement> context)
    {
        if (!context.RawTarget.Type.IsArray || context.Target is not IEnumerable values)
        {
            context.ReportIncompatible();
            return ValueTask.CompletedTask;
        }

        var count = values.Cast<object?>().Count();
        if (count < context.Requirement.Min || count > context.Requirement.Max)
        {
            context.Report(new InvalidArrayLengthDiagnostic(
                count,
                context.Requirement.Min,
                context.Requirement.Max));
        }

        return ValueTask.CompletedTask;
    }
}
