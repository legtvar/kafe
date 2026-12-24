using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Ardalis.ApiEndpoints;
using Asp.Versioning;
using Kafe.Api.Services;
using Kafe.Api.Transfer;
using Kafe.Data;
using Kafe.Data.Aggregates;
using Kafe.Data.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Swashbuckle.AspNetCore.Annotations;

namespace Kafe.Api.Endpoints.Entity;

[ApiVersion("1")]
[Route("entity/perms/{id}")]
[Authorize]
public class EntityPermissionsDetailEndpoint(
    IAuthorizationService authorizationService,
    EntityService entityService,
    UserProvider userProvider,
    AccountService accountService
) : EndpointBaseAsync
    .WithRequest<string>
    .WithActionResult<EntityPermissionsDetailDto>
{
    [HttpGet]
    [SwaggerOperation(Tags = [EndpointArea.Entity])]
    public override async Task<ActionResult<EntityPermissionsDetailDto>> HandleAsync(
        string id,
        CancellationToken cancellationToken = default
    )
    {
        var auth = await authorizationService.AuthorizeAsync(User, id, EndpointPolicy.Read);
        if (!auth.Succeeded)
        {
            return Unauthorized();
        }

        var entityId = (Hrib)id;
        IEntity? entity = null;

        if (entityId != Hrib.System)
        {
            entity = await entityService.Load(entityId, cancellationToken);
            if (entity is null)
            {
                return NotFound();
            }
        }

        var userPermissions = await entityService.GetPermission(entityId, userProvider.AccountId, cancellationToken);
        var permissionTargetId = await entityService.GetPermissionTarget(entityId, cancellationToken);

        var relevantAccounts = await accountService.List(
            new AccountService.AccountFilter
            {
                Permissions = ImmutableDictionary.CreateRange(
                    [
                        new KeyValuePair<string, Permission>(permissionTargetId.ToString(), Permission.None)
                    ]
                )
            },
            token: cancellationToken
        );

        var relevantInvites = await accountService.ListInvites(
            new AccountService.InviteFilter
            {
                Permissions = ImmutableDictionary.CreateRange(
                    [
                        new KeyValuePair<string, Permission>(permissionTargetId.ToString(), Permission.None)
                    ]
                )
            },
            ct: cancellationToken
        );

        return Ok(
            TransferMaps.ToEntityPermissionsDetailDto(
                id: entityId,
                entityType: entityId == Hrib.System ? null : entity?.GetType().Name,
                globalPermissions: entity is IVisibleEntity visible ? visible.GlobalPermissions : null,
                userPermissions: userPermissions,
                accounts: relevantAccounts,
                invites: relevantInvites
            )
        );
    }
}
