using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Ardalis.ApiEndpoints;
using Asp.Versioning;
using Kafe.Api.Transfer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Swashbuckle.AspNetCore.Annotations;
using Kafe.Data.Services;

namespace Kafe.Api.Endpoints.Playlist;

[ApiVersion("1")]
[Route("playlist/{id}")]
public class PlaylistDetailEndpoint(
    PlaylistService playlistService,
    ArtifactService artifactService,
    IAuthorizationService authorizationService
)
    : EndpointBaseAsync
        .WithRequest<string>
        .WithActionResult<PlaylistDetailDto>
{
    [HttpGet]
    [SwaggerOperation(Tags = [EndpointArea.Playlist])]
    [ProducesResponseType(typeof(PlaylistDetailDto), 200)]
    [ProducesResponseType(404)]
    public override async Task<ActionResult<PlaylistDetailDto>> HandleAsync(
        string id,
        CancellationToken ct = default
    )
    {
        var auth = await authorizationService.AuthorizeAsync(User, id, EndpointPolicy.Read);
        if (!auth.Succeeded)
        {
            return Unauthorized();
        }

        var dataErr = await playlistService.Load(id, ct);
        if (dataErr.HasError)
        {
            return this.KafeErrResult(dataErr);
        }

        var data = dataErr.Value;
        var dto = TransferMaps.ToPlaylistDetailDto(data);

        var entries = new List<PlaylistEntryDto>();
        foreach (var entry in data.EntryIds)
        {
            var resolution = await playlistService.ResolveEntry(entry, ct);
            var entryAuth = await authorizationService.AuthorizeAsync(User, entry.ArtifactId, EndpointPolicy.Read);
            if (resolution.HasError || !entryAuth.Succeeded)
            {
                entries.Add(new PlaylistEntryDto(
                    entry.ArtifactId,
                    LocalizedString.CreateInvariant("Video unavailable"),
                    entry.PropertyName,
                    IsAvailable: false,
                    Error: resolution.HasError
                        ? resolution.Diagnostic.ToString()
                        : "You do not have permission to read this artifact."
                ));
                continue;
            }

            entries.Add(new PlaylistEntryDto(
                entry.ArtifactId,
                resolution.Value.Artifact.Name,
                entry.PropertyName,
                IsAvailable: true
            ));
        }

        dto = dto with
        {
            Entries = [..entries]
        };

        return Ok(dto);
    }
}
