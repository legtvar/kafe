#pragma warning disable CS0618

using System;
using System.Collections.Immutable;
using System.Linq;
using System.Net;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.Tasks;
using Kafe.Api.Transfer;
using Kafe.Data;
using Kafe.Data.Events;
using Kafe.Data.Services;
using Kafe.Legacy.Corrections;
using Alba;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Kafe.Tests;

[Collection(Const.Collections.Api)]
public class BtsPhotoUploadTests(ApiFixture fixture, ITestOutputHelper testOutput)
    : ApiTestBase(fixture, testOutput)
{
    private static readonly byte[] TestPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");

    [Fact]
    public async Task ArtifactUpload_BtsPhotoUploads_AppendToProjectInnerArtifact()
    {
        var projectCreationResponse = await Host.Scenario(c =>
        {
            Authenticate(c);
            c.Post.Json(new
            {
                projectGroupId = TestSeedData.Group1Hrib,
                name = new { iv = "BTS upload test" },
                description = new { iv = "E2E BTS upload regression project with enough metadata." },
                genre = new { iv = "Animation" },
                aiUsageDeclaration = (string?)null,
                hearAboutUs = (string?)null,
                isPublishedForUnlimitedTime = false,
                crew = Array.Empty<object>(),
                cast = Array.Empty<object>(),
                isLocked = false
            }).ToUrl("/api/v1/project");
            c.StatusCodeShouldBe(HttpStatusCode.OK);
        });
        var projectId = (await projectCreationResponse.ReadAsTextAsync()).Trim().Trim('"');

        var artifactResponse = await Host.Scenario(c =>
        {
            Authenticate(c);
            c.Post.Json(new ArtifactCreationDto(
                Name: LocalizedString.CreateInvariant("Behind-the-scenes photos"),
                AddedOn: null,
                ContainingProject: projectId,
                BlueprintSlot: LegacyBlueprintsCorrection.BtsPhotoBlueprintSlot
            )).ToUrl("/api/v1/artifact");
            c.StatusCodeShouldBe(HttpStatusCode.OK);
        });
        var returnedArtifactId = (await artifactResponse.ReadAsTextAsync()).Trim().Trim('"');
        Assert.False(string.IsNullOrWhiteSpace(returnedArtifactId));
        Assert.NotEqual(projectId, returnedArtifactId);

        // The legacy festival blueprint requires metadata that the old project-creation endpoint
        // does not accept. Complete it before exercising the BTS upload flow.
        await using (var scope = Host.Server.Services.CreateAsyncScope())
        {
            var artifacts = scope.ServiceProvider.GetRequiredService<ArtifactService>();
            var objectFactory = scope.ServiceProvider.GetRequiredService<KafeObjectFactory>();
            var artifact = await artifacts.Load(returnedArtifactId, TestContext.Current.CancellationToken);
            Assert.False(artifact.HasError);
            var updatedProperties = artifact.Value.Properties
                .SetItem(
                    LegacyBlueprintsCorrection.LicensesProp,
                    objectFactory.Wrap(ImmutableArray<ShardReference>.Empty))
                .SetItem(
                    LegacyBlueprintsCorrection.ReleasedOnProp,
                    objectFactory.Wrap(DateTimeOffset.UtcNow))
                .SetItem(
                    LegacyBlueprintsCorrection.AiUsageDeclarationProp,
                    objectFactory.Wrap("Not used"))
                .SetItem(
                    LegacyBlueprintsCorrection.HearAboutUsProp,
                    objectFactory.Wrap("Test"));
            var result = await artifacts.Upsert(
                artifact.Value with { Properties = updatedProperties },
                TestContext.Current.CancellationToken);
            Assert.False(result.HasError);
        }

        var firstShardId = await UploadPhoto(returnedArtifactId, "bts-first.png");
        var secondShardId = await UploadPhoto(returnedArtifactId, "bts-second.png");
        Assert.NotEqual(firstShardId, secondShardId);

        var projectResponse = await Host.Scenario(c =>
        {
            Authenticate(c);
            c.Get.Url($"/api/v1/project/{projectId}");
            c.StatusCodeShouldBe(HttpStatusCode.OK);
        });
        using var projectDocument = JsonDocument.Parse(await projectResponse.ReadAsTextAsync());
        var btsArtifacts = projectDocument.RootElement.GetProperty("artifacts").EnumerateArray()
            .Where(a => a.GetProperty("blueprintSlot").GetString() == LegacyBlueprintsCorrection.BtsPhotoBlueprintSlot)
            .ToArray();
        Assert.Equal(2, btsArtifacts.Length);
        Assert.Equal(
            ["bts-first.png", "bts-second.png"],
            btsArtifacts.SelectMany(a => a.GetProperty("shards").EnumerateArray())
                .Select(s => s.GetProperty("fileName").GetString())
                .Order(StringComparer.Ordinal)
                .ToArray()
        );

        var ct = TestContext.Current.CancellationToken;
        // LegacyBlueprintsCorrection skips blueprints whose organization does not exist, and the
        // festival blueprint belongs to lemmafimuni. Seed the legacy orgs so the correction
        // creates the blueprint and assigns it to the renamed group below.
        await TestOrganizationSeeding.EnsureLegacyOrganizationsAsync(Store, ct);
        await using (var db = Store.IdentitySession())
        {
            db.Events.KafeAppend(
                TestSeedData.Group1Hrib,
                new ProjectGroupInfoChanged(
                    TestSeedData.Group1Hrib,
                    Name: LocalizedString.CreateInvariant("Filmový festival FI MU #27")));
            await db.SaveChangesAsync(ct);

            var correction = new LegacyBlueprintsCorrection(
                NullLogger<LegacyBlueprintsCorrection>.Instance,
                Host.Server.Services.GetRequiredService<KafeObjectFactory>()
            );
            await correction.Apply(db, ct);
            await db.SaveChangesAsync(ct);
        }

        var validationResponse = await Host.Scenario(c =>
        {
            Authenticate(c);
            c.Get.Url($"/api/v1/project-validation/{projectId}");
            c.StatusCodeShouldBe(HttpStatusCode.OK);
        });
        using var validation = JsonDocument.Parse(await validationResponse.ReadAsTextAsync());
        var diagnostics = validation.RootElement.GetProperty("diagnostics").EnumerateArray().ToArray();
        Assert.NotEmpty(diagnostics);
        Assert.DoesNotContain(
            diagnostics,
            d => d.GetProperty("validationStage").ValueKind == JsonValueKind.Null
        );
    }

    private async Task<string> UploadPhoto(string artifactId, string fileName)
    {
        var response = await Host.Scenario(c =>
        {
            Authenticate(c);
            c.Post.MultipartFormData(builder =>
            {
                builder.File("file", TestPng, fileName, "image/png");
                builder.Field("kind", "image");
                builder.Field("artifactId", artifactId);
                builder.Field("artifactProperty", LegacyBlueprintsCorrection.BtsPhotosProp);
            }).ToUrl("/api/v1/shard");
            c.StatusCodeShouldBe(HttpStatusCode.OK);
        });
        return (await response.ReadAsTextAsync()).Trim().Trim('"');
    }

    private static void Authenticate(Scenario scenario)
    {
        scenario.WithClaim(new Claim(ClaimTypes.Email, TestSeedData.AdminEmail));
        scenario.WithClaim(new Claim(ClaimTypes.NameIdentifier, TestSeedData.AdminHrib));
    }
}
