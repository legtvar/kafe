using System;
using System.Linq;
using JasperFx.Events;
using JasperFx.Events.Projections;
using Kafe.Data.Aggregates;
using Kafe.Data.Events;
using Marten;
using Xunit;

namespace Kafe.Tests;

public class MartenProjectionRegistrationTests
{
    [Fact]
    public void MartenProjectionRegistration_AggregateFactories_DoNotBecomeEventHandlers()
    {
        var options = new StoreOptions();
        options.Connection("host=localhost;database=unused;username=unused;password=unused");
        options.Events.StreamIdentity = StreamIdentity.AsString;
        options.Projections.Add<AuthorInfoProjection>(ProjectionLifecycle.Inline);
        options.Projections.Add(
            new ArtifactInfoProjection(new KafeObjectFactory(new KafeTypeRegistry())),
            ProjectionLifecycle.Inline);
        options.Projections.Add<OrganizationInfoProjection>(ProjectionLifecycle.Inline);
        options.Projections.Add(
            new ShardInfoProjection(new KafeObjectFactory(new KafeTypeRegistry())),
            ProjectionLifecycle.Inline);

        using var store = new DocumentStore(options);
        var eventTypes = store.Options.Projections.All
            .OfType<EventFilterable>()
            .SelectMany(p => p.IncludedEventTypes)
            .ToArray();

        // This is the same registration performed by the projections CLI when it describes the store.
        store.Options.Events.AddEventTypes(eventTypes);

        Assert.DoesNotContain(typeof(string), eventTypes);
        Assert.DoesNotContain(typeof(LocalizedString), eventTypes);
        Assert.Contains(typeof(AuthorCreated), eventTypes);
        Assert.Contains(typeof(ArtifactCreated), eventTypes);
        Assert.Contains(typeof(OrganizationCreated), eventTypes);
        Assert.Contains(typeof(ShardCreated), eventTypes);
    }
}
