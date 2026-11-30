using System.Collections.Concurrent;
using Quotation.Contracts;

namespace Quotation.Server.Services;

/// <summary>Round 44 (N11): the app version last seen from each PC (kept in memory; for the Health page).</summary>
public sealed class ClientVersionTracker(TimeProvider clock)
{
    private readonly ConcurrentDictionary<string, ClientSeenDto> _seen = new(StringComparer.OrdinalIgnoreCase);
    public DateTime StartedUtc { get; } = clock.GetUtcNow().UtcDateTime;
    private long _requests, _totalMs;

    public void Seen(string machine, string version, string user)
    {
        if (machine.Length == 0 || version.Length == 0) return;
        _seen[machine] = new ClientSeenDto(machine, version.Length > 20 ? version[..20] : version, user, clock.GetUtcNow().UtcDateTime);
    }

    public void Timed(long ms)
    {
        Interlocked.Increment(ref _requests);
        Interlocked.Add(ref _totalMs, ms);
    }

    public double AverageMs => Interlocked.Read(ref _requests) is var n and > 0 ? (double)Interlocked.Read(ref _totalMs) / n : 0;
    public IReadOnlyList<ClientSeenDto> All => _seen.Values.OrderByDescending(s => s.LastSeenUtc).ToList();
}
