using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using Kafe.Data;
using Kafe.Data.Aggregates;
using Kafe.Data.Diagnostics;
using Kafe.Data.Documents;
using Kafe.Data.Events;
using Kafe.Data.Services;
using Kafe.Diagnostics;
using Kafe.Legacy.Corrections;
using Marten;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Kafe.Tests;

[Collection(Const.Collections.Api)]
public sealed class ArtifactValidationTests(ApiFixture fixture, ITestOutputHelper testOutput)
    : ApiTestBase(fixture, testOutput)
{
    [Fact]
    public async Task ArtifactValidation_UpdatedProperty_RevalidatesOnlyChangedPropertyAndReplacesDocument()
    {
        var (projectId, artifactId, blueprintId, artifact) = await SeedArtifact();
        await using var scope = Host.Server.Services.CreateAsyncScope();
        var daemon = scope.ServiceProvider.GetRequiredService<ArtifactValidationDaemon>();
        var db = scope.ServiceProvider.GetRequiredService<IDocumentSession>();
        var ct = TestContext.Current.CancellationToken;

        await daemon.ValidatePendingArtifacts(ct);

        var initial = await db.LoadAsync<ArtifactValidationInfo>(artifactId.ToString(), ct);
        Assert.NotNull(initial);
        var latestSequence = await db.Events.QueryAllRawEvents()
            .Where(e => e.StreamKey == artifactId.ToString())
            .MaxAsync(e => e.Sequence, ct);
        Assert.Equal(latestSequence, initial.EventId);
        Assert.Contains(initial.Diagnostics, d => d.Payload is MissingLanguageDiagnostic);

        var factory = scope.ServiceProvider.GetRequiredService<KafeObjectFactory>();
        var description = LocalizedString.Create((IReadOnlyDictionary<string, string>)new Dictionary<string, string>
        {
            ["en"] = "Short",
            ["cs"] = "Krátko"
        });
        var updated = artifact with
        {
            Properties = artifact.Properties.SetItem(
                LegacyBlueprintsCorrection.DescriptionProp,
                factory.Wrap(description))
        };
        await using (var edit = Store.IdentitySession())
        {
            edit.Events.KafeAppend(artifactId, new ArtifactPropertiesSet(
                artifactId.ToString(),
                new Dictionary<string, ArtifactPropertySetter>
                {
                    [LegacyBlueprintsCorrection.DescriptionProp] = new(
                        factory.Wrap(description),
                        ExistingValueHandling.OverwriteExisting)
                }.ToImmutableDictionary()
            ));
            await edit.SaveChangesAsync(ct);
        }

        var requirementValidator = scope.ServiceProvider.GetRequiredService<RequirementValidator>();
        var blueprintService = scope.ServiceProvider.GetRequiredService<BlueprintService>();
        var updatedEventId = latestSequence + 1;
        var result = await daemon.ValidateArtifact(
            updated,
            blueprintId,
            updatedEventId,
            new HashSet<string> { LegacyBlueprintsCorrection.DescriptionProp },
            requirementValidator,
            blueprintService,
            db,
            ct
        );

        Assert.Equal(updatedEventId, result.EventId);
        Assert.Contains(result.Diagnostics, d => d.Payload is StringTooShortDiagnostic);
        Assert.DoesNotContain(result.Diagnostics, d => d.Payload is MissingArtifactPropertyDiagnostic missing
            && missing.PropertyKey == LegacyBlueprintsCorrection.DescriptionProp);
        Assert.Contains(result.Diagnostics, d => d.Payload is MissingLanguageDiagnostic);
        Assert.Contains(result.Diagnostics, d => d.Payload is MissingArtifactPropertyDiagnostic missing
            && missing.PropertyKey == LegacyBlueprintsCorrection.FilmProp);
        Assert.Single(await db.Query<ArtifactValidationInfo>().Where(v => v.Id == artifactId.ToString()).ToListAsync(ct));

        var stale = await daemon.ValidateArtifact(
            updated,
            blueprintId,
            updatedEventId - 1,
            new HashSet<string> { LegacyBlueprintsCorrection.DescriptionProp },
            requirementValidator,
            blueprintService,
            db,
            ct
        );
        Assert.Equal(result.EventId, stale.EventId);
        Assert.Equal(result.Diagnostics.Length, stale.Diagnostics.Length);
        var registry = scope.ServiceProvider.GetRequiredService<KafeTypeRegistry>();
        Assert.Contains(result.Diagnostics, d => d.ToLocalizedString(registry).Invariant.Contains("required"));
    }

    [Fact]
    public async Task ArtifactValidation_CanonicalBlueprintProperty_MatchesArtifactProperty()
    {
        var (_, _, blueprintId, artifact) = await SeedArtifact();
        await using var scope = Host.Server.Services.CreateAsyncScope();
        var factory = scope.ServiceProvider.GetRequiredService<KafeObjectFactory>();
        var blueprintService = scope.ServiceProvider.GetRequiredService<BlueprintService>();
        var validator = scope.ServiceProvider.GetRequiredService<RequirementValidator>();
        var blueprint = (await blueprintService.Load(
            blueprintId,
            TestContext.Current.CancellationToken)).Unwrap();
        artifact = artifact with
        {
            Properties = artifact.Properties.Add("Film", factory.Wrap("value"))
        };

        var report = await validator.ValidateArtifact(
            artifact,
            blueprint,
            TestContext.Current.CancellationToken);

        Assert.DoesNotContain(
            report.Diagnostics,
            d => d.Payload is MissingArtifactPropertyDiagnostic missing && missing.PropertyKey == "Film");
    }

    [Fact]
    public async Task ArtifactValidation_CanonicalBlueprintProperty_ReplacesMissingDiagnosticAfterUpdate()
    {
        var (_, artifactId, blueprintId, artifact) = await SeedArtifact();
        await using var scope = Host.Server.Services.CreateAsyncScope();
        var factory = scope.ServiceProvider.GetRequiredService<KafeObjectFactory>();
        var blueprintService = scope.ServiceProvider.GetRequiredService<BlueprintService>();
        var validator = scope.ServiceProvider.GetRequiredService<RequirementValidator>();
        var daemon = scope.ServiceProvider.GetRequiredService<ArtifactValidationDaemon>();
        var db = scope.ServiceProvider.GetRequiredService<IDocumentSession>();
        var ct = TestContext.Current.CancellationToken;
        await daemon.ValidatePendingArtifacts(ct);
        artifact = artifact with
        {
            Properties = artifact.Properties.Add("Film", factory.Wrap("value"))
        };

        var eventId = await db.Events.QueryAllRawEvents()
            .Where(e => e.StreamKey == artifact.Id)
            .MaxAsync(e => e.Sequence, ct) + 1;
        await daemon.ValidateArtifact(
            artifact,
            blueprintId,
            eventId,
            new HashSet<string> { "Film" },
            validator,
            blueprintService,
            db,
            ct);

        var validation = await db.LoadAsync<ArtifactValidationInfo>(artifactId.ToString(), ct);
        Assert.NotNull(validation);
        Assert.DoesNotContain(
            validation.Diagnostics,
            d => d.Payload is MissingArtifactPropertyDiagnostic missing && missing.PropertyKey == "Film");
    }

    [Fact]
    public async Task ProjectValidation_CanonicalFilmProperty_ReturnsFilmDiagnosticWithFileStage()
    {
        var (projectId, _, _, _) = await SeedArtifact();
        await using var scope = Host.Server.Services.CreateAsyncScope();
        var daemon = scope.ServiceProvider.GetRequiredService<ArtifactValidationDaemon>();
        await daemon.ValidatePendingArtifacts(TestContext.Current.CancellationToken);

        var response = await Host.Scenario(c =>
        {
            c.WithClaim(new System.Security.Claims.Claim(
                System.Security.Claims.ClaimTypes.Email,
                TestSeedData.AdminEmail));
            c.WithClaim(new System.Security.Claims.Claim(
                System.Security.Claims.ClaimTypes.NameIdentifier,
                TestSeedData.AdminHrib));
            c.Get.Url($"/api/v1/project-validation/{projectId}");
            c.StatusCodeShouldBe(System.Net.HttpStatusCode.OK);
        });
        var dto = await response.ReadAsJsonAsync<Kafe.Api.Transfer.ProjectValidationDto>();
        var diagnostic = Assert.Single(
            dto.Diagnostics,
            d => d.Message.Invariant == "The film is required.");
        Assert.Equal("file", diagnostic.ValidationStage);
    }

    [Fact]
    public async Task ProjectValidation_MissingValidationInfo_ReturnsWarning()
    {
        var (projectId, artifactId, _, _) = await SeedArtifact();
        await using var scope = Host.Server.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IDocumentSession>();
        var ct = TestContext.Current.CancellationToken;
        db.Delete<ArtifactValidationInfo>(artifactId.ToString());
        await db.SaveChangesAsync(ct);

        var projects = scope.ServiceProvider.GetRequiredService<ProjectService>();
        var result = await projects.Validate(projectId, ct);

        Assert.False(result.HasError);
        var diagnostic = Assert.Single(result.Value.Diagnostics);
        Assert.IsType<ArtifactNotValidatedDiagnostic>(diagnostic.Payload);
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
    }

    [Fact]
    public async Task ProjectValidation_OlderGeneration_ReturnsWarningWithoutPersistingIt()
    {
        var (projectId, artifactId, _, _) = await SeedArtifact();
        await using var scope = Host.Server.Services.CreateAsyncScope();
        var daemon = scope.ServiceProvider.GetRequiredService<ArtifactValidationDaemon>();
        var db = scope.ServiceProvider.GetRequiredService<IDocumentSession>();
        var ct = TestContext.Current.CancellationToken;
        await daemon.ValidatePendingArtifacts(ct);

        var validation = await db.LoadAsync<ArtifactValidationInfo>(artifactId.ToString(), ct);
        Assert.NotNull(validation);
        db.Store(validation with { Generation = "older-generation" });
        await db.SaveChangesAsync(ct);

        var projects = scope.ServiceProvider.GetRequiredService<ProjectService>();
        var result = await projects.Validate(projectId, ct);

        Assert.False(result.HasError);
        var warning = Assert.Single(result.Value.Diagnostics,
            d => d.Payload is ArtifactValidationOutdatedDiagnostic);
        Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
        Assert.Equal(validation.Diagnostics.Length + 1, result.Value.Diagnostics.Length);

        var persisted = await db.LoadAsync<ArtifactValidationInfo>(artifactId.ToString(), ct);
        Assert.NotNull(persisted);
        Assert.DoesNotContain(persisted.Diagnostics,
            d => d.Payload is ArtifactValidationOutdatedDiagnostic);
    }

    [Fact]
    public async Task ArtifactValidation_OlderGeneration_RevalidatesAfterNeverValidatedArtifacts()
    {
        var first = await SeedArtifact();
        var second = await SeedArtifact();
        await using var scope = Host.Server.Services.CreateAsyncScope();
        var daemon = scope.ServiceProvider.GetRequiredService<ArtifactValidationDaemon>();
        var ct = TestContext.Current.CancellationToken;
        await daemon.ValidatePendingArtifacts(ct);

        ArtifactValidationInfo? firstInfo;
        ArtifactValidationInfo? secondInfo;
        await using (var read = Store.IdentitySession())
        {
            firstInfo = await read.LoadAsync<ArtifactValidationInfo>(first.ArtifactId.ToString(), ct);
            secondInfo = await read.LoadAsync<ArtifactValidationInfo>(second.ArtifactId.ToString(), ct);
        }
        Assert.NotNull(firstInfo);
        Assert.NotNull(secondInfo);

        await using (var edit = Store.IdentitySession())
        {
            edit.Delete<ArtifactValidationInfo>(firstInfo.Id);
            edit.Store(secondInfo with
            {
                Generation = "older-generation",
                Diagnostics =
                [
                    new Diagnostic(new ArtifactValidationOutdatedDiagnostic(second.ArtifactId))
                ]
            });
            await edit.SaveChangesAsync(ct);
        }

        await daemon.ValidatePendingArtifacts(ct);

        await using var verify = Store.IdentitySession();
        var firstResult = await verify.LoadAsync<ArtifactValidationInfo>(first.ArtifactId.ToString(), ct);
        var secondResult = await verify.LoadAsync<ArtifactValidationInfo>(second.ArtifactId.ToString(), ct);
        Assert.NotNull(firstResult);
        Assert.NotNull(secondResult);
        Assert.Equal(ArtifactValidationInfo.CurrentGeneration, firstResult.Generation);
        Assert.Equal(ArtifactValidationInfo.CurrentGeneration, secondResult.Generation);
        Assert.Equal(secondInfo.EventId, secondResult.EventId);
        Assert.True(firstResult.ValidatedOn <= secondResult.ValidatedOn,
            "The artifact without a validation document should be validated before the older generation.");
        Assert.DoesNotContain(secondResult.Diagnostics,
            d => d.Payload is ArtifactValidationOutdatedDiagnostic);
    }

    private async Task<(Hrib ProjectId, Hrib ArtifactId, Hrib BlueprintId, ArtifactInfo Artifact)> SeedArtifact(
        string filmPropertyName = LegacyBlueprintsCorrection.FilmProp)
    {
        var projectId = Hrib.Create();
        var artifactId = Hrib.Create();
        await using var scope = Host.Server.Services.CreateAsyncScope();
        var factory = scope.ServiceProvider.GetRequiredService<KafeObjectFactory>();
        var blueprint = LegacyBlueprintsCorrection.GetFffimu27Blueprint(factory) with
        {
            Id = Hrib.Create().ToString()
        };
        if (filmPropertyName != LegacyBlueprintsCorrection.FilmProp)
        {
            blueprint = blueprint with
            {
                Properties = blueprint.Properties
                    .Remove(LegacyBlueprintsCorrection.FilmProp)
                    .Add(filmPropertyName, blueprint.Properties[LegacyBlueprintsCorrection.FilmProp])
            };
        }
        var blueprintId = Hrib.Parse(blueprint.Id);
        await TestOrganizationSeeding.EnsureLegacyOrganizationsAsync(
            Store,
            TestContext.Current.CancellationToken);
        await using var session = Store.IdentitySession();
        session.Events.KafeStartStream<BlueprintInfo>(
            blueprintId,
            new BlueprintCreated(
                blueprint.Id,
                blueprint.CreationMethod,
                blueprint.OrganizationId,
                blueprint.Name),
            new BlueprintPropertiesSet(blueprint.Id, blueprint.Properties));
        session.Events.KafeStartStream<ProjectInfo>(projectId, new ProjectCreated(
            projectId.ToString(),
            OwnerId: null,
            CreationMethod.Api,
            TestSeedData.Group1Hrib,
            ArtifactId: null));
        session.Events.KafeStartStream<ArtifactInfo>(artifactId, new ArtifactCreated(
            artifactId.ToString(),
            CreationMethod.Api,
            LocalizedString.CreateInvariant("Validation test"),
            default));
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        session.Events.KafeAppend(TestSeedData.Group1Hrib, new ProjectGroupInfoChanged(
            TestSeedData.Group1Hrib,
            BlueprintId: blueprint.Id));
        session.Events.KafeAppend(projectId, new ProjectArtifactSet(projectId.ToString(), artifactId.ToString()));
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);

        var artifact = await session.LoadAsync<ArtifactInfo>(artifactId.ToString(), TestContext.Current.CancellationToken);
        Assert.NotNull(artifact);
        return (projectId, artifactId, blueprintId, artifact);
    }
}
