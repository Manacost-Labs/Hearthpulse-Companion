using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Hearthpulse.Core.Accounts;

/// <summary>An event taken from the queue for sending, with the version of the queue entry it came from.</summary>
public sealed record QueuedEvent(ProfileEvent Event, long Version);

/// <summary>Where one event stands with the site, as far as this device knows.</summary>
public enum ProfileSyncState
{
    /// <summary>Neither queued nor settled here: never built, sent from another device, or forgotten past the bound.</summary>
    Unknown,

    /// <summary>The site accepted it.</summary>
    Sent,

    /// <summary>The site stored it but left it out of the statistics (<c>warnings</c>).</summary>
    SentWithoutStatistics,

    /// <summary>The site settled it as rejected (<c>rejected</c>): final for the id.</summary>
    Refused,

    /// <summary>Waiting in the queue.</summary>
    Queued,

    /// <summary>Refused as a request on its own (400/413/422): kept aside until the player retries.</summary>
    Parked,
}

/// <summary>An event's <see cref="ProfileSyncState"/> and the site's code for it (rejection, warning or refusal).</summary>
public readonly record struct ProfileQueueState(ProfileSyncState State, string? Code);

/// <summary>
/// Events waiting for the site, kept in <c>profile-upload.json</c> in the data folder so games played offline, or left
/// when the app closed, go out later. The ids the site has already settled (accepted or rejected, with the site's code
/// when it named one) are appended to <c>profile-upload.json.settled</c>, so a backfill does not send them again and the
/// history can show each game's state; the backfill's cursor (the last history row it has queued), the events the site
/// refused on their own (parked) and how many games the size bound pushed out live in the queue file too. Everything
/// belongs to one site account: another account starts empty.
/// </summary>
/// <remarks>
/// Thread-safe. Lookups go through an index by event id. Changes are written in batches: <see cref="Flush"/> writes the
/// queue file when something changed (atomically: a temp file flushed to the disk, then a move), and settled ids are
/// appended (and flushed) as they come. A crash between the two is harmless: an event both waiting and settled is
/// dropped from the queue when it is read back, a torn last line of the settled file is skipped, and temp files left by a
/// crash are removed. An unreadable queue file is kept aside as <c>.corrupt</c>. Losing unflushed changes only means sending an
/// event again, which the site acknowledges (its ids are stable, docs/profile-upload.md).
/// </remarks>
public sealed partial class ProfileUploadQueue
{
    /// <summary>Events kept waiting at most; past it the oldest are dropped, counted (<see cref="DroppedCount"/>) and logged.</summary>
    public const int MaxPending = 5_000;

    /// <summary>Settled ids remembered at most (oldest forgotten first; the site would only acknowledge them again).</summary>
    public const int MaxSettled = 50_000;

    /// <summary>Parked events kept at most (oldest forgotten first, counted as dropped).</summary>
    public const int MaxParked = 1_000;

    private const int FormatVersion = 2;
    private const string RejectedMark = "R:";
    private const string WarningMark = "W:";

    private readonly string _path;
    private readonly string _settledPath;
    private readonly Lock _gate = new();
    private readonly LinkedList<Item> _pending = new();
    private readonly Dictionary<string, LinkedListNode<Item>> _index = new(StringComparer.OrdinalIgnoreCase);
    private readonly LinkedList<string> _settledOrder = new();
    private readonly Dictionary<string, string?> _settled = new(StringComparer.OrdinalIgnoreCase);
    private readonly LinkedList<ParkedItem> _parked = new();
    private readonly Dictionary<string, LinkedListNode<ParkedItem>> _parkedIndex = new(StringComparer.OrdinalIgnoreCase);
    private string? _owner;
    private long? _backfillAfter;
    private long _version;
    private int _dropped;
    private bool _dirty;

    public ProfileUploadQueue(string path)
    {
        _path = path;
        _settledPath = path + ".settled";
        Load();
    }

    /// <summary>The site account the queue belongs to (its user id), or null before the first sign-in.</summary>
    public string? Owner
    {
        get
        {
            lock (_gate)
            {
                return _owner;
            }
        }
    }

    public int PendingCount
    {
        get
        {
            lock (_gate)
            {
                return _pending.Count;
            }
        }
    }

    /// <summary>Events the site refused on their own, kept aside until <see cref="Unpark"/>.</summary>
    public int ParkedCount
    {
        get
        {
            lock (_gate)
            {
                return _parked.Count;
            }
        }
    }

    /// <summary>The site's code of the latest parked event ("TOO_LARGE", "INVALID_EVENT"...), or null when none waits.</summary>
    public string? LastParkedCode
    {
        get
        {
            lock (_gate)
            {
                return _parked.Last?.Value.Code;
            }
        }
    }

    /// <summary>
    /// Games pushed out of the full queue (or past <see cref="MaxParked"/>) since the player last saw the warning; they
    /// stay in the history and a backfill sends them. Kept across restarts.
    /// </summary>
    public int DroppedCount
    {
        get
        {
            lock (_gate)
            {
                return _dropped;
            }
        }
    }

    /// <summary>
    /// The backfill's cursor: the id of the last history row it has queued (0 before the first), or null when no backfill
    /// is under way.
    /// </summary>
    public long? BackfillAfter
    {
        get
        {
            lock (_gate)
            {
                return _backfillAfter;
            }
        }
        set
        {
            lock (_gate)
            {
                if (_backfillAfter != value)
                {
                    _backfillAfter = value;
                    _dirty = true;
                }
            }
        }
    }

    /// <summary>How many ids the site has settled that this device remembers (accepted, rejected, without statistics).</summary>
    public int SettledCount
    {
        get
        {
            lock (_gate)
            {
                return _settled.Count;
            }
        }
    }

    /// <summary>
    /// Makes the queue <paramref name="userId"/>'s. A different account than before starts empty: idempotency on the
    /// site is per account, and one player's games must not go to another's profile. Written at once.
    /// </summary>
    public void Adopt(string userId)
    {
        lock (_gate)
        {
            if (_owner == userId)
            {
                return;
            }

            if (_owner is not null && (_pending.Count > 0 || _settled.Count > 0 || _parked.Count > 0))
            {
                Diag.Info($"profile upload: another account signed in, {(_pending.Count + _parked.Count).ToString(CultureInfo.InvariantCulture)} queued games dropped");
            }

            _owner = userId;
            _pending.Clear();
            _index.Clear();
            _parked.Clear();
            _parkedIndex.Clear();
            _settled.Clear();
            _settledOrder.Clear();
            _backfillAfter = null;
            _dropped = 0;
            DeleteSettledFile();
            _dirty = true;
            FlushLocked();
        }
    }

    /// <summary>Whether the site has settled the event, or it is already waiting or parked.</summary>
    public bool Knows(string eventId)
    {
        lock (_gate)
        {
            return _settled.ContainsKey(eventId) || _index.ContainsKey(eventId) || _parkedIndex.ContainsKey(eventId);
        }
    }

    /// <summary>Where the event stands: settled (and how), waiting, parked, or unknown here.</summary>
    public ProfileQueueState StateOf(string eventId)
    {
        lock (_gate)
        {
            if (_settled.TryGetValue(eventId, out var outcome))
            {
                return outcome switch
                {
                    null => new(ProfileSyncState.Sent, null),
                    _ when outcome.StartsWith(WarningMark, StringComparison.Ordinal) => new(ProfileSyncState.SentWithoutStatistics, outcome[WarningMark.Length..]),
                    _ when outcome.StartsWith(RejectedMark, StringComparison.Ordinal) => new(ProfileSyncState.Refused, outcome[RejectedMark.Length..]),
                    _ => new(ProfileSyncState.Sent, null),
                };
            }

            if (_parkedIndex.TryGetValue(eventId, out var parked))
            {
                return new(ProfileSyncState.Parked, parked.Value.Code);
            }

            return _index.ContainsKey(eventId) ? new(ProfileSyncState.Queued, null) : default;
        }
    }

    /// <summary>
    /// Queues events, not before <paramref name="notBefore"/>. An event already waiting is replaced in place (a game whose
    /// rating arrived later); one the site has settled, or one parked, is skipped. Returns how many are waiting now that
    /// were not before or were replaced (events dropped for the size bound are not counted). Call <see cref="Flush"/>
    /// afterwards.
    /// </summary>
    public int Enqueue(IEnumerable<ProfileEvent> events, DateTime notBefore, string? owner = null)
    {
        lock (_gate)
        {
            if (owner is not null && owner != _owner) return 0;
            var queued = new List<string>();
            foreach (var e in events)
            {
                if (_settled.ContainsKey(e.EventId) || _parkedIndex.ContainsKey(e.EventId))
                {
                    continue;
                }

                var item = new Item(e, notBefore, Encoding.UTF8.GetByteCount(e.ToJson().ToJsonString()) + 1, ++_version);
                if (_index.TryGetValue(e.EventId, out var node))
                {
                    node.Value = item;
                }
                else
                {
                    _index[e.EventId] = _pending.AddLast(item);
                }

                queued.Add(e.EventId);
                _dirty = true;
            }

            var dropped = 0;
            while (_pending.Count > MaxPending && _pending.First is { } oldest)
            {
                _index.Remove(oldest.Value.Event.EventId);
                _pending.RemoveFirst();
                dropped++;
            }

            if (dropped > 0)
            {
                _dropped += dropped;
                Diag.Info($"profile upload: queue full, {dropped.ToString(CultureInfo.InvariantCulture)} oldest games dropped (they stay in the history; a backfill sends them)");
            }

            return queued.Count(_index.ContainsKey);
        }
    }

    /// <summary>The player saw the overflow warning (or started a backfill, which sends those games): the count starts over.</summary>
    public void ForgetDropped()
    {
        lock (_gate)
        {
            if (_dropped != 0)
            {
                _dropped = 0;
                _dirty = true;
            }
        }
    }

    /// <summary>Drops every waiting and parked event and any backfill under way (the player turned sending off); written at once.</summary>
    public void ClearPending()
    {
        lock (_gate)
        {
            if (_pending.Count > 0 || _parked.Count > 0)
            {
                Diag.Info($"profile upload: sending turned off, {(_pending.Count + _parked.Count).ToString(CultureInfo.InvariantCulture)} queued games dropped");
            }

            if (_pending.Count > 0 || _parked.Count > 0 || _backfillAfter is not null || _dropped > 0)
            {
                _pending.Clear();
                _index.Clear();
                _parked.Clear();
                _parkedIndex.Clear();
                _backfillAfter = null;
                _dropped = 0;
                _dirty = true;
                FlushLocked();
            }
        }
    }

    /// <summary>
    /// The next batch to send: due events in queue order, at most <paramref name="maxEvents"/> and
    /// <paramref name="maxBytes"/> of JSON (always at least one event when any is due).
    /// </summary>
    public IReadOnlyList<QueuedEvent> NextBatch(DateTime now, int maxEvents, int maxBytes, string? owner = null)
    {
        lock (_gate)
        {
            if (owner is not null && owner != _owner) return [];
            var batch = new List<QueuedEvent>();
            var bytes = 16L;
            foreach (var item in _pending)
            {
                if (item.NotBefore > now)
                {
                    continue;
                }

                if (batch.Count > 0 && (batch.Count >= maxEvents || bytes + item.Bytes > maxBytes))
                {
                    break;
                }

                batch.Add(new QueuedEvent(item.Event, item.Version));
                bytes += item.Bytes;
            }

            return batch;
        }
    }

    /// <summary>When the earliest held-back event becomes due, or null when nothing waits.</summary>
    public DateTime? NextDue()
    {
        lock (_gate)
        {
            return _pending.Count == 0 ? null : _pending.Min(p => p.NotBefore);
        }
    }

    /// <summary>
    /// Records that the site settled these ids (accepted, rejected or dropped) and removes the waiting entries they were
    /// sent from. An entry replaced while it was being sent (a newer version) stays: the site keeps the first copy of an
    /// id, so it goes out only to be acknowledged, and that is logged.
    /// </summary>
    public void Settle(IEnumerable<(string EventId, long Version)> sent, string? owner = null) =>
        Settle(sent.Select(s => (s.EventId, s.Version, (string?)null)), owner);

    /// <summary>
    /// <see cref="Settle(IEnumerable{ValueTuple{string, long}}, string?)"/> with how the site settled each id: null when
    /// accepted, <see cref="Rejected"/> or <see cref="Warned"/> with the site's code otherwise.
    /// </summary>
    public void Settle(IEnumerable<(string EventId, long Version, string? Outcome)> sent, string? owner = null)
    {
        lock (_gate)
        {
            // A reply can arrive after another account adopted the queue. Its acknowledgements belong to the old owner.
            if (owner is not null && owner != _owner) return;
            var appended = new List<string>();
            foreach (var (id, version, outcome) in sent)
            {
                if (_index.TryGetValue(id, out var node))
                {
                    if (node.Value.Version == version)
                    {
                        _pending.Remove(node);
                        _index.Remove(id);
                    }
                    else
                    {
                        Diag.Info($"profile upload: {id} changed while it was being sent; the site keeps the copy it got first");
                    }

                    _dirty = true;
                }

                if (_settled.TryAdd(id, outcome))
                {
                    _settledOrder.AddLast(id);
                    appended.Add(outcome is null ? id : id + "\t" + outcome);
                }
            }

            AppendSettled(appended);
        }
    }

    /// <summary>The settled outcome of an event the site rejected with <paramref name="code"/>.</summary>
    public static string Rejected(string code) => RejectedMark + code;

    /// <summary>The settled outcome of an event the site stored without statistics (<paramref name="code"/>).</summary>
    public static string Warned(string code) => WarningMark + code;

    /// <summary>
    /// Takes an event the site refused on its own (a 400/413/422 for a single event) out of the queue and keeps it aside
    /// with the code: it is not retried by itself, is shown to the player, and goes again with <see cref="Unpark"/>.
    /// Returns false when the entry changed meanwhile (a newer version waits) or belongs to another account.
    /// </summary>
    public bool Park(QueuedEvent sent, string code, DateTime at, string? owner = null)
    {
        lock (_gate)
        {
            if (owner is not null && owner != _owner) return false;
            if (!_index.TryGetValue(sent.Event.EventId, out var node) || node.Value.Version != sent.Version)
            {
                return false;
            }

            _pending.Remove(node);
            _index.Remove(sent.Event.EventId);
            _parkedIndex[sent.Event.EventId] = _parked.AddLast(new ParkedItem(sent.Event, code, at));
            while (_parked.Count > MaxParked && _parked.First is { } oldest)
            {
                _parkedIndex.Remove(oldest.Value.Event.EventId);
                _parked.RemoveFirst();
                _dropped++;
            }

            _dirty = true;
            return true;
        }
    }

    /// <summary>Puts every parked event back in the queue, due at <paramref name="now"/>; returns how many.</summary>
    public int Unpark(DateTime now, string? owner = null)
    {
        lock (_gate)
        {
            if ((owner is not null && owner != _owner) || _parked.Count == 0) return 0;
            var count = _parked.Count;
            foreach (var parked in _parked)
            {
                var e = parked.Event;
                if (!_index.ContainsKey(e.EventId) && !_settled.ContainsKey(e.EventId))
                {
                    _index[e.EventId] = _pending.AddLast(new Item(e, now, Encoding.UTF8.GetByteCount(e.ToJson().ToJsonString()) + 1, ++_version));
                }
            }

            _parked.Clear();
            _parkedIndex.Clear();
            _dirty = true;
            return count;
        }
    }

    /// <summary>Writes the queue file if anything changed since the last write.</summary>
    public void Flush()
    {
        lock (_gate)
        {
            FlushLocked();
        }
    }

    private sealed record Item(ProfileEvent Event, DateTime NotBefore, int Bytes, long Version);

    private sealed record ParkedItem(ProfileEvent Event, string Code, DateTime At);
}
