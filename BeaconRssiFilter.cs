namespace BeaconBleWindows;

/// <summary>Per-beacon RSSI EMA smoothing (same idea as findy-fe beaconRssiFilter.ts).</summary>
internal sealed class BeaconRssiFilter
{
    private const double DefaultAlpha = 0.25;

    private readonly double _alpha;
    private readonly Dictionary<string, BeaconEmaEntry> _emaByKey = new();

    private sealed class BeaconEmaEntry
    {
        internal double Ema;
        internal int GridId;
        internal DateTimeOffset LastSeen;
    }

    internal BeaconRssiFilter(double alpha = DefaultAlpha)
    {
        _alpha = alpha;
    }

    internal static string? BeaconFilterKey(int minor) => $"minor:{minor}";

    internal static double? ComputeEma(int rssi, double? previous, double alpha)
    {
        if (previous is null or double.NaN)
        {
            return rssi;
        }

        return alpha * rssi + (1 - alpha) * previous.Value;
    }

    internal void Reset() => _emaByKey.Clear();

    internal void PruneStale(int maxAgeMs)
    {
        var cutoff = DateTimeOffset.UtcNow.AddMilliseconds(-maxAgeMs);
        var stale = _emaByKey.Where(kv => kv.Value.LastSeen < cutoff).Select(kv => kv.Key).ToList();
        foreach (string key in stale)
        {
            _emaByKey.Remove(key);
        }
    }

    /// <returns>EMA for this beacon after ingest, or null if not tracked.</returns>
    internal double? Ingest(int minor, int rssi, int gridId)
    {
        string? key = BeaconFilterKey(minor);
        if (key == null)
        {
            return null;
        }

        _emaByKey.TryGetValue(key, out BeaconEmaEntry? prev);
        double? ema = ComputeEma(rssi, prev?.Ema, _alpha);
        if (ema is null)
        {
            return GetEma(minor);
        }

        _emaByKey[key] = new BeaconEmaEntry
        {
            Ema = ema.Value,
            GridId = gridId,
            LastSeen = DateTimeOffset.UtcNow,
        };

        return ema;
    }

    internal double? GetEma(int minor)
    {
        string? key = BeaconFilterKey(minor);
        if (key == null || !_emaByKey.TryGetValue(key, out BeaconEmaEntry? entry))
        {
            return null;
        }

        return entry.Ema;
    }

    /// <summary>Highest EMA among tracked beacons (candidate zone / grid).</summary>
    internal int? GetCandidateZone()
    {
        BeaconEmaEntry? best = null;
        foreach (BeaconEmaEntry entry in _emaByKey.Values)
        {
            if (best == null || entry.Ema > best.Ema)
            {
                best = entry;
            }
        }

        return best?.GridId;
    }
}
