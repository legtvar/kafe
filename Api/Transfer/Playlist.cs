using System.Collections.Immutable;
using Kafe.Data;

namespace Kafe.Api.Transfer;

public record PlaylistListDto(
    Hrib Id,
    Hrib OrganizationId,
    LocalizedString Name,
    LocalizedString? Description,
    ImmutableArray<Permission> GlobalPermissions);

public record PlaylistDetailDto(
    Hrib Id,
    Hrib OrganizationId,
    LocalizedString Name,
    LocalizedString? Description,
    ImmutableArray<Permission> GlobalPermissions,
    ImmutableArray<PlaylistEntryDto> Entries);

public record PlaylistEntryDto(
    Hrib Id,
    LocalizedString Name,
    string PropertyName,
    bool IsAvailable,
    string? Error = null);

public record PlaylistCreationDto(
    LocalizedString Name,
    Hrib OrganizationId,
    LocalizedString? Description,
    ImmutableArray<Permission>? GlobalPermissions,
    ImmutableArray<PlaylistEntry>? EntryIds);

public record PlaylistEditDto(
    Hrib Id,
    Hrib? OrganizationId,
    LocalizedString? Name,
    LocalizedString? Description,
    ImmutableArray<Permission>? GlobalPermissions,
    ImmutableArray<PlaylistEntry>? EntryIds);
