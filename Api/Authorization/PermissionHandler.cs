using System.Security.Claims;
using System.Threading.Tasks;
using Kafe.Api.Services;
using Kafe.Api.Transfer;
using Kafe.Data;
using Kafe.Data.Aggregates;
using Kafe.Data.Services;
using Microsoft.AspNetCore.Authorization;

namespace Kafe.Api.Authorization;

public record PermissionRequirement(
    Permission Permission
) : IAuthorizationRequirement;

public class PermissionHandler(
    UserProvider userProvider,
    EntityService entityService
) : AuthorizationHandler<PermissionRequirement>
{

    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        PermissionRequirement requirement)
    {
        if (requirement.Permission == Permission.None)
        {
            context.Succeed(requirement);
            return;
        }

        // NB: Check for admin perms first since those are already in memory.
        if (userProvider.HasExplicitPermission(Hrib.System, requirement.Permission))
        {
            context.Succeed(requirement);
            return;
        }

        if (context.Resource is IEntity entity
            && await HasPermission(entity.Id, requirement.Permission))
        {
            context.Succeed(requirement);
            return;
        }

        if (context.Resource is Hrib || context.Resource is string)
        {
            var hrib = context.Resource is Hrib ? (Hrib)context.Resource : (Hrib)(string)context.Resource;
            if (await HasPermission(hrib, requirement.Permission))
            {
                context.Succeed(requirement);
                return;
            }
        }
    }

    private async Task<bool> HasPermission(Hrib entityId, Permission permission)
    {
        var targetId = await entityService.GetPermissionTarget(entityId);
        return userProvider.HasExplicitPermission(targetId, permission)
            || await userProvider.HasPermission(targetId, permission);
    }
}
