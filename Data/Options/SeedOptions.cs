using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Kafe.Data.Options;

public record SeedOptions
{
    public List<SeedAccount> Accounts { get; set; } = new();

    public List<SeedOrganization> Organizations { get; set; } = new();

    public List<SeedProjectGroup> ProjectGroups { get; set; } = new();


    public record SeedAccount
    {
        [Required]
        public string EmailAddress { get; set; } = null!;

        public string PreferredCulture { get; set; } = Const.InvariantCultureCode;

        public Dictionary<string, Permission>? Permissions { get; set; } = new();
    }

    public record SeedOrganization
    {
        [Hrib, Required]
        public string Id { get; set; } = null!;

        [Required]
        public string Name { get; set; } = null!;
    }

    public record SeedProjectGroup
    {
        [Hrib, Required]
        public string Id { get; set; } = null!;

        [Required]
        public string Name { get; set; } = null!;

        [Hrib, Required]
        public string OrganizationId { get; set; } = null!;

        public string? Deadline { get; set; }
    }
}
