using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using Kafe.Diagnostics;

namespace Kafe.Requirements;

/// <summary>
/// Requires translations for every group in <see cref="Include"/>. At least one language in each group is required.
/// Languages in <see cref="Exclude"/> are forbidden.
/// </summary>
[StaticKafeType, RequirementHandler(typeof(RequiredLanguagesRequirementHandler))]
public sealed record RequiredLanguagesRequirement(
    ImmutableArray<ImmutableArray<string>> Include,
    ImmutableArray<string> Exclude
) : IRequirement
{
    public static string Moniker => "required-languages";
}

public sealed class RequiredLanguagesRequirementHandler : RequirementHandlerBase<RequiredLanguagesRequirement>
{
    public override ValueTask Handle(IRequirementContext<RequiredLanguagesRequirement> context)
    {
        if (context.Target is not LocalizedString value)
        {
            context.ReportIncompatible();
            return ValueTask.CompletedTask;
        }

        var translations = value.GetRaw();
        foreach (var language in context.Requirement.Exclude.Where(translations.ContainsKey))
        {
            context.Report(new LanguageNotAllowedDiagnostic(language));
        }

        foreach (var alternatives in context.Requirement.Include)
        {
            var satisfied = alternatives.Any(language =>
                translations.TryGetValue(language, out var translation)
                && !string.IsNullOrWhiteSpace(translation));
            if (!satisfied)
            {
                context.Report(new MissingRequiredLanguagesDiagnostic(alternatives));
            }
        }

        return ValueTask.CompletedTask;
    }
}
