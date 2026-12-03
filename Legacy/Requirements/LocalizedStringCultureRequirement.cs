using System.Threading.Tasks;
using Kafe.Requirements;
using Kafe.Legacy.Diagnostics;

namespace Kafe.Legacy.Requirements;

[StaticKafeType, RequirementHandler(typeof(LocalizedStringCultureRequirementHandler))]
public sealed record LocalizedStringCultureRequirement(string RequiredCulture) : IRequirement
{
    public static string Moniker => "localized-string-culture";
}

public sealed class LocalizedStringCultureRequirementHandler
    : RequirementHandlerBase<LocalizedStringCultureRequirement>
{
    public override ValueTask Handle(IRequirementContext<LocalizedStringCultureRequirement> context)
    {
        if (context.Target is not LocalizedString value)
        {
            context.ReportIncompatible();
            return ValueTask.CompletedTask;
        }

        if (!value.GetRaw().TryGetValue(context.Requirement.RequiredCulture, out var translation)
            || string.IsNullOrWhiteSpace(translation))
        {
            context.Report(new MissingRequiredLanguageDiagnostic(context.Requirement.RequiredCulture));
        }

        return ValueTask.CompletedTask;
    }
}
