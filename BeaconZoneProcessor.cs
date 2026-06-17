namespace BeaconBleWindows;

/// <summary>EMA-smoothed zone candidate + streak-confirmed zone (findy-fe BeaconLocationContext flow).</summary>
internal sealed class BeaconZoneProcessor
{
    private readonly ZonesConfigFile _cfg;
    private readonly Dictionary<(Guid Uuid, int Major, int Minor), int> _beaconToZone;
    private readonly BeaconRssiFilter _filter;
    private readonly ZoneChangeEvaluator _evaluator;

    internal BeaconZoneProcessor(ZonesConfigFile cfg, double emaAlpha = 0.25, int requiredStreak = 2)
    {
        _cfg = cfg;
        _filter = new BeaconRssiFilter(emaAlpha);
        _evaluator = new ZoneChangeEvaluator(requiredStreak);
        _beaconToZone = cfg.Beacons.ToDictionary(
            b => (Guid.Parse(b.Uuid), b.Major, b.Minor),
            b => b.Zone);
    }

    internal int CandidateZone => _filter.GetCandidateZone() ?? 0;

    internal int ConfirmedZone => _evaluator.ConfirmedZone ?? 0;

    internal bool ZoneJustConfirmed { get; private set; }

    internal void ProcessBeacon(Guid uuid, int major, int minor, int rssi)
    {
        ZoneJustConfirmed = false;
        _filter.PruneStale(_cfg.StaleMs);

        if (!_beaconToZone.TryGetValue((uuid, major, minor), out int zone))
        {
            return;
        }

        _filter.Ingest(minor, rssi, zone);
        int? candidate = _filter.GetCandidateZone();
        _evaluator.Evaluate(candidate);
        ZoneJustConfirmed = _evaluator.JustConfirmed;
    }

    internal double? GetEma(int minor) => _filter.GetEma(minor);

    internal int ResolveGridIdForZone(int zone) => _cfg.ResolveGridIdForZone(zone);
}
