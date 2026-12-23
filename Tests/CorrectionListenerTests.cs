using System;
using System.Linq;
using System.Threading.Tasks;
using Kafe.Data;
using Kafe.Data.Aggregates;
using Kafe.Data.Documents;
using Kafe.Data.Events;
using Kafe.Legacy;
using Marten;
using Marten.Services;
using Xunit;

namespace Kafe.Tests;

[Collection(Const.Collections.Api)]
public sealed class CorrectionListenerTests(ApiFixture fixture, ITestOutputHelper testOutput)
    : ApiTestBase(fixture, testOutput)
{
    [Fact]
    public async Task CorrectionListener_MultipleWrites_RecordsCommittedEventsBeforeAndAfterFlush()
    {
        const string projectId = "listenerpr0";
        const string artifactId = "listenerar0";
        var listener = new CorrectionListener();
        await using var db = Store.IdentitySession(new SessionOptions().ListenAt(listener));
        Assert.Contains(listener, db.Listeners);
        db.Events.KafeStartStream<ProjectInfo>(projectId, new ProjectCreated(
            projectId,
            OwnerId: null,
            CreationMethod.Manual,
            TestSeedData.Group1Hrib,
            ArtifactId: null
        ));
        db.Events.KafeStartStream<ArtifactInfo>(artifactId, new ArtifactCreated(
            artifactId,
            CreationMethod.Manual,
            LocalizedString.CreateInvariant("Listener artifact"),
            DateTimeOffset.UtcNow
        ));

        Assert.True(db.PendingChanges.Streams().Any(s => s.Events.Count > 0 || s.AlwaysEnforceConsistency)
            || db.PendingChanges.Operations().Any());
        if (db.PendingChanges.Streams().Any(s => s.Events.Count > 0 || s.AlwaysEnforceConsistency)
            || db.PendingChanges.Operations().Any())
        {
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        Assert.Equal(1, listener.CommitCount);
        Assert.Equal(2, listener.CommittedEvents.Length);
        Assert.All(listener.CommittedEvents, e => Assert.True(e.Sequence > 0));
        Assert.Equal(
            ["artifact_created", "project_created_v2"],
            listener.CommittedEvents.Select(e => e.EventTypeName).Order().ToArray()
        );
        Assert.Equal(
            [artifactId, projectId],
            listener.AffectedStreams.Order().ToArray()
        );

        var expectedEventIds = listener.CommittedEvents.Select(e => e.Id).ToHashSet();
        db.Store(new EventCorrectionInfo(
            Id: "listener-test-1",
            AppliedOn: DateTimeOffset.UtcNow,
            AffectedStreams: listener.AffectedStreams
        )
        {
            AppendedEvents = [..expectedEventIds]
        });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, listener.CommitCount);
        Assert.Equal(2, listener.CommittedEvents.Length);
        await using var verification = Store.QuerySession();
        var correction = await verification.LoadAsync<EventCorrectionInfo>(
            "listener-test-1",
            TestContext.Current.CancellationToken);
        Assert.NotNull(correction);
        Assert.True(expectedEventIds.SetEquals(correction.AppendedEvents));
    }

    [Fact]
    public async Task CorrectionListener_ArchivedEvent_RecordsProjectionArchival()
    {
        const string artifactId = "listenerar0";
        var listener = new CorrectionListener();
        await using var db = Store.IdentitySession(new SessionOptions().ListenAt(listener));
        db.Events.KafeStartStream<ArtifactInfo>(artifactId, new ArtifactCreated(
            artifactId,
            CreationMethod.Manual,
            LocalizedString.CreateInvariant("Listener artifact"),
            DateTimeOffset.UtcNow
        ));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        db.Events.KafeAppend(artifactId, new ArtifactDeleted(artifactId, "Listener test", null));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var archived = Assert.Single(listener.CommittedEvents, e => e.EventTypeName == "artifact_deleted");
        Assert.Equal(2, archived.Version);
        var state = await db.Events.FetchStreamStateAsync(
            artifactId,
            TestContext.Current.CancellationToken);
        Assert.True(state?.IsArchived);
    }

    [Fact]
    public async Task CorrectionListener_NoPendingWork_SkipsIntermediateFlush()
    {
        var listener = new CorrectionListener();
        await using var db = Store.IdentitySession(new SessionOptions().ListenAt(listener));
        if (db.PendingChanges.Streams().Any(s => s.Events.Count > 0 || s.AlwaysEnforceConsistency)
            || db.PendingChanges.Operations().Any())
        {
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        Assert.Equal(0, listener.CommitCount);

        db.Store(new EventCorrectionInfo(
            Id: "listener-test-empty",
            AppliedOn: DateTimeOffset.UtcNow,
            AffectedStreams: []
        ));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        Assert.Equal(1, listener.CommitCount);
    }

    [Fact]
    public void EventCorrectionInfo_MissingAppendedEvents_DefaultsToEmptySet()
    {
        var legacyCorrection = new EventCorrectionInfo(
            Id: "legacy-correction",
            AppliedOn: DateTimeOffset.UtcNow,
            AffectedStreams: []
        );

        Assert.Empty(legacyCorrection.AppendedEvents);
    }

    [Fact]
    public async Task CorrectionListener_Reset_DiscardsPreviousCorrectionState()
    {
        var listener = new CorrectionListener();
        await using var db = Store.IdentitySession(new SessionOptions().ListenAt(listener));
        db.Store(new EventCorrectionInfo(
            Id: "listener-test-reset",
            AppliedOn: DateTimeOffset.UtcNow,
            AffectedStreams: []
        ));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Empty(listener.CommittedEvents);
        Assert.Empty(listener.AffectedStreams);
        Assert.Equal(1, listener.CommitCount);

        listener.Reset();

        Assert.Empty(listener.CommittedEvents);
        Assert.Empty(listener.AffectedStreams);
        Assert.Equal(0, listener.CommitCount);
    }
}
