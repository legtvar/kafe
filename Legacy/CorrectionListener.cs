using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JasperFx.Events;
using Marten;
using Marten.Services;

namespace Kafe.Legacy;

/// <summary>
/// Records every event appended through the document session, including events emitted by projections.
/// </summary>
public sealed class CorrectionListener : DocumentSessionListenerBase
{
    private readonly List<IEvent> events = [];
    private readonly HashSet<string> affectedStreams = [];

    public ImmutableArray<IEvent> CommittedEvents => [.. events];

    public ImmutableArray<string> AffectedStreams => [.. affectedStreams];

    public int CommitCount { get; private set; }

    public override Task AfterCommitAsync(IDocumentSession session, IChangeSet commit, CancellationToken token)
    {
        CommitCount++;
        events.AddRange(commit.GetEvents());
        foreach (var stream in commit.GetStreams())
        {
            affectedStreams.Add(stream.Key!);
        }
        return Task.CompletedTask;
    }

    public void Reset()
    {
        events.Clear();
        affectedStreams.Clear();
        CommitCount = 0;
    }
}
