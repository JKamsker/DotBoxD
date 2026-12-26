using DotBoxD.Queryable.Ast;
using DotBoxD.Queryable.Execution;
using DotBoxD.Queryable.Planning;
using DotBoxD.Queryable.Serialization;
namespace DotBoxD.Queryable.Authoring;
/// <summary>
/// Routes events of one type to matching query subscriptions. Subscriptions with equality predicates are
/// indexed by a <em>composite</em> key over all their equality members, so an event becomes a candidate
/// only when it matches every indexed equality at once (more selective than a single-key index). Each
/// candidate's filter — including any residual/range predicates — is then evaluated (interpreted, promoting
/// to compiled when hot) and, on a match, the projection is materialized and dispatched. Subscriptions with
/// no equality predicate are evaluated against every event (an explicit broad fallback).
/// </summary>
internal sealed class EventQueryDispatcher<TEvent>(
    MemberValueReader reader, Func<bool>? isDisposed, Action<EventQueryDispatcher<TEvent>> onEmpty)
{
    private readonly object _gate = new();
    private long _eventsObserved;
    private volatile EventQueryDispatcherSnapshot<TEvent> _snapshot = EventQueryDispatcherSnapshot<TEvent>.Empty;
    public long EventsObserved => Interlocked.Read(ref _eventsObserved);
    public bool HasSubscriptions => !_snapshot.IsEmpty;
    public EventQuerySubscriptionHandle Register(
        EventQueryDocument document,
        EventQueryPlan plan,
        Func<TEvent, object?> project,
        Func<object?, HookContext, ValueTask> dispatch)
    {
        QueryFilterEvaluator.EnsureWithinLimits(document.Filter);
        var fingerprint = QueryFingerprint.Compute(document);
        var routingKeys = RoutingKeysFor(plan);
        EventQuerySubscriptionEntry<TEvent> entry = null!;
        // A method group keeps the diagnostic reader out of the unsubscribe closure that captures entry.
        var handle = new EventQuerySubscriptionHandle(
            document, plan, fingerprint, ReadEventsObserved, () => Remove(entry));
        entry = new EventQuerySubscriptionEntry<TEvent>(document.Filter, project, dispatch, handle);
        lock (_gate)
        {
            _snapshot = _snapshot.With(entry, routingKeys);
        }
        return handle;
    }
    public async ValueTask PublishAsync(TEvent e, HookContext context)
    {
        context.CancellationToken.ThrowIfCancellationRequested();
        Interlocked.Increment(ref _eventsObserved);
        var snapshot = _snapshot;
        if (snapshot.IsEmpty || e is null)
        {
            return;
        }
        for (var leaf = snapshot.Broad?.FirstLeaf; leaf is not null; leaf = snapshot.Broad!.LeafAfter(leaf[^1].RegistrationOrder))
        {
            foreach (var entry in leaf)
            {
                await DispatchCandidateAsync(entry, e, context).ConfigureAwait(false);
            }
        }
        foreach (var group in snapshot.Groups)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            if (!EventQueryDispatcherSnapshot<TEvent>.TryGetBucket(group, e, reader, context.CancellationToken, out var bucket))
            {
                continue;
            }
            context.CancellationToken.ThrowIfCancellationRequested();
            for (var leaf = bucket.FirstLeaf; leaf is not null; leaf = bucket.LeafAfter(leaf[^1].RegistrationOrder))
            {
                foreach (var entry in leaf)
                {
                    await DispatchCandidateAsync(entry, e, context).ConfigureAwait(false);
                }
            }
        }

        // The last handler can cancel and still return successfully. There may be no next
        // candidate to observe that cancellation.
        context.CancellationToken.ThrowIfCancellationRequested();
    }

    private async ValueTask DispatchCandidateAsync(
        EventQuerySubscriptionEntry<TEvent> entry,
        TEvent e,
        HookContext context)
    {
        context.CancellationToken.ThrowIfCancellationRequested();
        if (IsDisposed(entry))
        {
            return;
        }

        entry.Handle.RecordFilterEvaluation();
        if (!TryEvaluate(entry, e, context.CancellationToken))
        {
            return;
        }

        if (IsDisposed(entry))
        {
            return;
        }

        entry.Handle.RecordMatch();
        if (!TryProject(entry, e, context.CancellationToken, out var projected))
        {
            return;
        }
        context.CancellationToken.ThrowIfCancellationRequested();
        if (IsDisposed(entry))
        {
            return;
        }

        try
        {
            await entry.Dispatch(projected, context).ConfigureAwait(false);
            entry.Handle.RecordDispatch();
        }
        catch (OperationCanceledException ex) when (
            context.CancellationToken.IsCancellationRequested && ex.CancellationToken == context.CancellationToken)
        {
            throw;
        }
        catch (Exception ex) when (context.CancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(null, ex, context.CancellationToken);
        }
        catch
        {
            // Isolate one subscriber's handler failure so it cannot starve the other dynamic queries
            // matching this event — they share a single forwarding host handler at the registry layer.
        }
    }
    private bool TryEvaluate(EventQuerySubscriptionEntry<TEvent> entry, TEvent e, CancellationToken cancellationToken)
    {
        try
        {
            var matches = entry.Matches(e, reader);
            cancellationToken.ThrowIfCancellationRequested();
            return matches;
        }
        catch (InvalidOperationException ex) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(null, ex, cancellationToken);
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
    private static bool TryProject(
        EventQuerySubscriptionEntry<TEvent> entry,
        TEvent e,
        CancellationToken cancellationToken,
        out object? projected)
    {
        try
        {
            projected = entry.Project(e);
            return true;
        }
        catch (Exception ex) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(null, ex, cancellationToken);
        }
        catch
        {
            projected = null;
            return false;
        }
    }

    private bool IsDisposed(EventQuerySubscriptionEntry<TEvent> entry)
        => entry.Handle.IsDisposed || isDisposed?.Invoke() == true;

    private long ReadEventsObserved() => EventsObserved;

    private void Remove(EventQuerySubscriptionEntry<TEvent> entry)
    {
        bool empty;
        lock (_gate)
        {
            _snapshot = _snapshot.Without(entry);
            empty = _snapshot.IsEmpty;
        }

        if (empty)
        {
            // Registration takes the host lock first; release our lock before notifying the host.
            onEmpty(this);
        }
    }

    private static ReadOnlySpan<EventQueryRoutingKey> RoutingKeysFor(EventQueryPlan plan)
    {
        if (plan.RoutingKeys.Count == 0)
        {
            return [];
        }

        // Resolve the first predicate on each path before sorting our private copy. The plan
        // stays in authoring order, and the same ordinal order drives both paths and tokens.
        var keys = new EventQueryRoutingKey[plan.RoutingKeys.Count];
        var seenPaths = keys.Length > 1 ? new HashSet<string>(StringComparer.Ordinal) : null;
        var count = 0;
        for (var i = 0; i < keys.Length; i++)
        {
            var predicate = plan.RoutingKeys[i];
            if (seenPaths is not null && !seenPaths.Add(predicate.Path))
            {
                continue;
            }

            var numericRouting = EventQueryNumericRoutingResolver.Resolve(
                typeof(TEvent), predicate.Path, predicate.Value.Kind);
            if (numericRouting != EventQueryNumericRouting.Unresolved)
            {
                keys[count++] = new EventQueryRoutingKey(predicate.Path, predicate.Value, numericRouting);
            }
        }

        var resolved = keys.AsSpan(0, count);
        resolved.Sort(static (left, right) => string.CompareOrdinal(left.Path, right.Path));
        return resolved;
    }
}
