using System.Text.Json;

namespace BeaconBleWindows;

internal sealed class ZoneBeaconEntry
{
    public string Uuid { get; set; } = "";

    public int Major { get; set; }

    public int Minor { get; set; }

    /// <summary>구역 번호 (예: 1~4). RSSI가 가장 높은(가장 가까운) 설정 비콘의 Zone이 선택됩니다.</summary>
    public int Zone { get; set; }

    /// <summary>map-service DB grids.grid_id (POST nearestGridId). 없으면 Zone 값을 사용합니다.</summary>
    public int GridId { get; set; }

    public string? Mac { get; set; }
}

internal sealed class ZonesConfigFile
{
    /// <summary>이 시간(ms) 안에 수신된 RSSI만 비교에 사용합니다.</summary>
    public int StaleMs { get; set; } = 5000;

    public long StoreId { get; set; }

    public string? ApiBaseUrl { get; set; }

    public List<ZoneBeaconEntry> Beacons { get; set; } = new();

    internal int ResolveGridIdForZone(int zone)
    {
        ZoneBeaconEntry? entry = Beacons.Find(b => b.Zone == zone);
        if (entry == null)
        {
            return zone;
        }

        return entry.GridId > 0 ? entry.GridId : entry.Zone;
    }
}

internal static class ZonesConfigLoader
{
    internal static ZonesConfigFile? TryLoad(string path, out string? error)
    {
        error = null;
        if (!File.Exists(path))
        {
            error = $"Zone config not found: {path}";
            return null;
        }

        try
        {
            var json = File.ReadAllText(path);
            var opts = new JsonSerializerOptions { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
            var cfg = JsonSerializer.Deserialize<ZonesConfigFile>(json, opts);
            if (cfg == null || cfg.Beacons.Count == 0)
            {
                error = "zones.json: empty or invalid.";
                return null;
            }

            if (cfg.StaleMs < 500)
            {
                cfg.StaleMs = 500;
            }

            foreach (var b in cfg.Beacons)
            {
                if (string.IsNullOrWhiteSpace(b.Uuid))
                {
                    error = "zones.json: every beacon needs a Uuid.";
                    return null;
                }

                if (!Guid.TryParse(b.Uuid, out _))
                {
                    error = $"zones.json: invalid Uuid: {b.Uuid}";
                    return null;
                }

                if (b.Zone < 1)
                {
                    error = $"zones.json: Zone must be >= 1 (got {b.Zone}).";
                    return null;
                }
            }

            return cfg;
        }
        catch (Exception ex)
        {
            error = "zones.json: " + ex.Message;
            return null;
        }
    }
}

