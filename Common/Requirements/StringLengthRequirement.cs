using System.Linq;
using System.Threading.Tasks;
using Kafe.Diagnostics;

namespace Kafe.Requirements;

/// <summary>
/// Ensures the length <see cref="string"/> or a <see cref="LocalizedString"/> is within (inclusive) limits.
/// </summary>
/// <param name="Min">Inclusive length minimum</param>
/// <param name="Max">Inclusive length maximum</param>
[StaticKafeType, RequirementHandler(typeof(StringLengthRequirementHandler))]
public record StringLengthRequirement(
    int? Min,
    int? Max
) : IRequirement
{
    public static string Moniker => "string-length";
}

public sealed class StringLengthRequirementHandler : RequirementHandlerBase<StringLengthRequirement>
{
    public override ValueTask Handle(IRequirementContext<StringLengthRequirement> context)
    {
        if (context.Requirement.Min is null && context.Requirement.Max is null)
        {
            // TODO: warn about the uselessness of the user's doing.
            return ValueTask.CompletedTask;
        }

        if (context.Target is not LocalizedString value)
        {
            if (context.Target is string stringValue)
            {
                value = LocalizedString.CreateInvariant(stringValue);
            }
            else
            {
                context.ReportIncompatible();
                return ValueTask.CompletedTask;
            }
        }

        if (context.Requirement.Min is not null
            && value.MinLength < context.Requirement.Min.Value)
        {
            context.Report(new StringTooShortDiagnostic(
                value,
                context.Requirement.Min.Value,
                context.Target is LocalizedString
                    ? value.GetRaw().MinBy(p => p.Value.Length).Key
                    : null));
        }

        if (context.Requirement.Max is not null
            && value.MaxLength > context.Requirement.Max.Value)
        {
            context.Report(new StringTooLongDiagnostic(
                value,
                context.Requirement.Max.Value,
                context.Target is LocalizedString
                    ? value.GetRaw().MaxBy(p => p.Value.Length).Key
                    : null));
        }

        return ValueTask.CompletedTask;
    }
}
