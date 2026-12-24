using System.Threading.Tasks;
using Kafe.Data.Services;
using Kafe.Mate.Diagnostics;
using Kafe.Requirements;

namespace Kafe.Mate.Requirements;

[StaticKafeType, RequirementHandler(typeof(PigeonsHomeworkRequirementHandler))]
public sealed record PigeonsHomeworkRequirement(
    string HomeworkType
) : IRequirement
{
    public static string Moniker => "pigeons-homework";
}

public sealed class PigeonsHomeworkRequirementHandler(
    BlendService blendService,
    StorageService storageService
) : ShardRequirementHandlerBase<PigeonsHomeworkRequirement>
{
    public override async ValueTask Handle(IShardRequirementContext<PigeonsHomeworkRequirement> context)
    {
        var blend = context.RequireShardPayload<BlendInfo>();
        if (blend is null)
        {
            return;
        }

        var shardUri = storageService.GetShardUri(context.Shard.Id, typeof(BlendInfo));
        if (shardUri.HasError)
        {
            context.Report(new PigeonsFailedToRunDiagnostic(shardUri.Diagnostic.Value.ToString(Kafe.Const.InvariantCulture)));
            return;
        }

        var result = await blendService.TestBlend(
            new PigeonsTestRequest(shardUri.Value, context.Requirement.HomeworkType),
            context.CancellationToken
        );
        if (result.HasError)
        {
            context.Report(result.Diagnostic.Value);
            return;
        }

        var validation = BlendService.ValidatePigeons(result.Value);
        if (validation.HasError)
        {
            context.Report(validation.Diagnostic.Value);
        }
    }
}
