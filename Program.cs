using System.Collections.Concurrent;
using System.Text;
using Windows.Devices.Bluetooth.Advertisement;

namespace BeaconBleWindows;

internal static class Program
{
    private static int _throttleMs = 1500;
    private static readonly ConcurrentDictionary<string, long> LastPrintedTicks = new();
    private static readonly object CsvLock = new();
    private static StreamWriter? _csvWriter;
    private static string? _csvPath;
    private static BeaconZoneProcessor? _zoneProcessor;
    private static BeaconSignalClient? _signalClient;
    private static bool _zonesDisabled;
    private static string? _zonesExplicitPath;
    private static bool _postDisabled;
    private static long _storeIdOverride;
    private static string? _apiUrlOverride;
    private static string? _bearerToken;

    private static int Main(string[] args)
    {
        if (!ParseArgs(args, out var error, out var helpRequested))
        {
            if (!string.IsNullOrEmpty(error))
            {
                Console.Error.WriteLine(error);
            }

            PrintUsage();
            return helpRequested ? 0 : 1;
        }

        try
        {
            OpenCsvIfEnabled();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Could not open CSV file: " + ex.Message);
            return 1;
        }

        if (!TryInitZones(out int exitCode))
        {
            return exitCode;
        }

        try
        {
            return RunScanner();
        }
        finally
        {
            _signalClient?.Dispose();
        }
    }

    private static int RunScanner()
    {
        using var quit = new ManualResetEventSlim(false);
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            quit.Set();
        };

        var watcher = new BluetoothLEAdvertisementWatcher
        {
            ScanningMode = BluetoothLEScanningMode.Active,
        };

        watcher.Received += OnAdvertisementReceived;

        if (_csvPath != null)
        {
            Console.WriteLine("Logging to CSV: " + Path.GetFullPath(_csvPath));
        }

        Console.WriteLine("Windows BLE scan (iBeacon / Apple 0x004C). Ctrl+C to stop.");
        if (_zoneProcessor != null)
        {
            Console.WriteLine("Zone detection: EMA-smoothed RSSI (alpha=0.25), candidate_zone; confirmed_zone after 2 consecutive same candidate.");
        }

        watcher.Start();

        quit.Wait();
        watcher.Stop();
        watcher.Received -= OnAdvertisementReceived;

        CloseCsv();

        Console.WriteLine("Stopped.");
        return 0;
    }

    private static bool TryInitZones(out int exitCode)
    {
        exitCode = 0;
        _zoneProcessor = null;
        if (_zonesDisabled)
        {
            Console.WriteLine("Zone detection disabled (--no-zones).");
            return true;
        }

        string path;
        if (string.IsNullOrEmpty(_zonesExplicitPath))
        {
            string? resolved = ResolveDefaultZonesJsonPath();
            if (resolved == null)
            {
                Console.WriteLine(
                    "Zone detection: zones.json not found (looked in current directory, then next to the app). candidate_zone/confirmed_zone stay 0. Use --zones <path>.");
                return true;
            }

            path = resolved;
        }
        else
        {
            path = Path.GetFullPath(_zonesExplicitPath);
            if (!File.Exists(path))
            {
                Console.Error.WriteLine("Zone config file not found: " + path);
                exitCode = 1;
                return false;
            }
        }

        ZonesConfigFile? cfg = ZonesConfigLoader.TryLoad(path, out string? err);
        if (cfg == null)
        {
            Console.Error.WriteLine(err);
            exitCode = 1;
            return false;
        }

        _zoneProcessor = new BeaconZoneProcessor(cfg);
        Console.WriteLine($"Zone detection: {cfg.Beacons.Count} beacon(s) from {Path.GetFullPath(path)} (stale {cfg.StaleMs} ms, EMA alpha=0.25, streak=2).");
        TryInitApiClient(cfg);
        return true;
    }

    private static void TryInitApiClient(ZonesConfigFile cfg)
    {
        if (_postDisabled)
        {
            Console.WriteLine("Server POST disabled (--no-post).");
            return;
        }

        string? token = NormalizeBearerToken(_bearerToken);

        long storeId = _storeIdOverride > 0 ? _storeIdOverride : cfg.StoreId;
        string apiUrl = !string.IsNullOrWhiteSpace(_apiUrlOverride)
            ? _apiUrlOverride
            : (string.IsNullOrWhiteSpace(cfg.ApiBaseUrl) ? "http://localhost:8888" : cfg.ApiBaseUrl);

        if (storeId <= 0)
        {
            Console.WriteLine("Server POST: set StoreId in zones.json or --store-id. Skipping HTTP POST.");
            return;
        }

        if (string.IsNullOrWhiteSpace(token))
        {
            Console.WriteLine("Server POST: pass JWT with --token \"<accessToken>\". Skipping HTTP POST.");
            return;
        }

        _signalClient = new BeaconSignalClient(apiUrl, storeId, token);
        Console.WriteLine($"Server POST: {apiUrl.TrimEnd('/')}/api/v1/beacon-signals (storeId={storeId})");
    }

    /// <summary>
    /// Default zones.json: current working directory first (so edits in the project folder apply on <c>dotnet run</c> without relying on a stale copy under <c>bin</c>),
    /// then next to the executable (publish / run from another cwd).
    /// </summary>
    private static string? ResolveDefaultZonesJsonPath()
    {
        string cwdPath = Path.Combine(Directory.GetCurrentDirectory(), "zones.json");
        if (File.Exists(cwdPath))
        {
            return cwdPath;
        }

        string appDirPath = Path.Combine(AppContext.BaseDirectory, "zones.json");
        if (File.Exists(appDirPath))
        {
            return appDirPath;
        }

        return null;
    }

    private static void OpenCsvIfEnabled()
    {
        if (_csvPath == null)
        {
            return;
        }

        string dir = Path.GetDirectoryName(Path.GetFullPath(_csvPath)) ?? Directory.GetCurrentDirectory();
        Directory.CreateDirectory(dir);

        var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        var fs = new FileStream(
            _csvPath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.Read,
            bufferSize: 4096,
            FileOptions.SequentialScan);
        _csvWriter = new StreamWriter(fs, utf8NoBom)
        {
            AutoFlush = true,
        };
        _csvWriter.WriteLine(CsvLine.Header);
        _csvWriter.Flush();
    }

    private static void CloseCsv()
    {
        lock (CsvLock)
        {
            _csvWriter?.Flush();
            _csvWriter?.Dispose();
            _csvWriter = null;
        }
    }

    private static void AppendCsvLine(string line)
    {
        lock (CsvLock)
        {
            if (_csvWriter == null)
            {
                return;
            }

            _csvWriter.WriteLine(line);
            _csvWriter.Flush();
        }
    }

    private static void OnAdvertisementReceived(BluetoothLEAdvertisementWatcher sender, BluetoothLEAdvertisementReceivedEventArgs e)
    {
        foreach (var block in e.Advertisement.ManufacturerData)
        {
            if (!IBeaconParser.TryParse(block.CompanyId, block.Data, out var b))
            {
                continue;
            }

            int rssi = e.RawSignalStrengthInDBm;
            _zoneProcessor?.ProcessBeacon(b.Uuid, b.Major, b.Minor, rssi);
            int candidateZone = _zoneProcessor?.CandidateZone ?? 0;
            int confirmedZone = _zoneProcessor?.ConfirmedZone ?? 0;
            double? rssiEma = _zoneProcessor?.GetEma(b.Minor);

            // Zone confirmation can happen on any advertisement; do not tie this to per-beacon log throttle.
            if (_zoneProcessor?.ZoneJustConfirmed == true)
            {
                Console.WriteLine($">>> Zone confirmed: {confirmedZone}");
                Console.Out.Flush();

                if (_signalClient != null && _zoneProcessor != null && confirmedZone > 0)
                {
                    int gridId = _zoneProcessor.ResolveGridIdForZone(confirmedZone);
                    string macForPost = FormatBluetoothAddress(e.BluetoothAddress);
                    string addrHexForPost = $"0x{e.BluetoothAddress:X12}";
                    _signalClient.PostGridChangeFireAndForget(
                        gridId,
                        b.Uuid,
                        b.Major,
                        b.Minor,
                        rssi,
                        macForPost,
                        addrHexForPost,
                        b.MeasuredPowerDbm);
                }
            }

            string dedupeKey = $"{e.BluetoothAddress:X12}|{b.Uuid:N}|{b.Major}|{b.Minor}";
            long tickNow = Environment.TickCount64;
            if (LastPrintedTicks.TryGetValue(dedupeKey, out var prev) && tickNow - prev < _throttleMs)
            {
                continue;
            }

            LastPrintedTicks[dedupeKey] = tickNow;

            string mac = FormatBluetoothAddress(e.BluetoothAddress);
            string addrHex = $"0x{e.BluetoothAddress:X12}";
            var when = DateTimeOffset.Now;

            string emaText = rssiEma.HasValue ? rssiEma.Value.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) : "-";
            Console.WriteLine(
                $"{when:O} mac={mac} addr={addrHex} rssi={rssi} rssi_ema={emaText} candidate_zone={candidateZone} confirmed_zone={confirmedZone} uuid={b.Uuid:D} major={b.Major} minor={b.Minor} tx={b.MeasuredPowerDbm}");
            Console.Out.Flush();

            AppendCsvLine(CsvLine.Row(when, mac, addrHex, rssi, rssiEma, b.Uuid, b.Major, b.Minor, b.MeasuredPowerDbm, candidateZone, confirmedZone));
        }
    }

    private static string FormatBluetoothAddress(ulong bluetoothAddress)
    {
        Span<byte> b = stackalloc byte[6];
        for (int i = 0; i < 6; i++)
        {
            b[i] = (byte)(bluetoothAddress >> (8 * i));
        }

        return string.Concat(
            b[5].ToString("X2"), ":", b[4].ToString("X2"), ":", b[3].ToString("X2"), ":",
            b[2].ToString("X2"), ":", b[1].ToString("X2"), ":", b[0].ToString("X2"));
    }

    private static bool ParseArgs(string[] args, out string? error, out bool helpRequested)
    {
        error = null;
        helpRequested = false;
        bool csvDisabled = false;
        string? csvExplicit = null;
        _zonesDisabled = false;
        _zonesExplicitPath = null;
        _postDisabled = false;
        _storeIdOverride = 0;
        _apiUrlOverride = null;
        _bearerToken = null;

        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] is "--help" or "-h" or "-?")
            {
                helpRequested = true;
                return false;
            }

            if (args[i] == "--throttle-ms" && i + 1 < args.Length)
            {
                if (!int.TryParse(args[++i], out var ms) || ms < 0)
                {
                    error = "Invalid --throttle-ms value.";
                    return false;
                }

                _throttleMs = ms;
                continue;
            }

            if (args[i] == "--no-csv")
            {
                csvDisabled = true;
                continue;
            }

            if (args[i] == "--no-zones")
            {
                _zonesDisabled = true;
                continue;
            }

            if (args[i] == "--zones")
            {
                if (i + 1 < args.Length && !args[i + 1].StartsWith('-'))
                {
                    _zonesExplicitPath = args[++i];
                }
                else
                {
                    error = "--zones requires a file path (e.g. --zones zones.json).";
                    return false;
                }

                continue;
            }

            if (args[i] == "--csv")
            {
                if (i + 1 < args.Length && !args[i + 1].StartsWith('-'))
                {
                    csvExplicit = args[++i];
                }
                else
                {
                    csvExplicit = ""; // use default name
                }

                continue;
            }

            if (args[i] == "--no-post")
            {
                _postDisabled = true;
                continue;
            }

            if (args[i] == "--api-url" && i + 1 < args.Length)
            {
                _apiUrlOverride = args[++i];
                continue;
            }

            if (args[i] == "--store-id" && i + 1 < args.Length)
            {
                if (!long.TryParse(args[++i], out var sid) || sid <= 0)
                {
                    error = "Invalid --store-id value.";
                    return false;
                }

                _storeIdOverride = sid;
                continue;
            }

            if (args[i] == "--token")
            {
                if (i + 1 >= args.Length)
                {
                    error = "--token requires a JWT string (e.g. --token \"eyJhbGci...\").";
                    return false;
                }

                _bearerToken = args[++i];
                continue;
            }

            error = $"Unknown argument: {args[i]}";
            return false;
        }

        if (csvDisabled)
        {
            _csvPath = null;
        }
        else if (csvExplicit != null)
        {
            _csvPath = string.IsNullOrEmpty(csvExplicit)
                ? Path.Combine(Directory.GetCurrentDirectory(), $"beacon-{DateTime.Now:yyyyMMdd-HHmmss}.csv")
                : csvExplicit;
        }
        else
        {
            _csvPath = Path.Combine(Directory.GetCurrentDirectory(), $"beacon-{DateTime.Now:yyyyMMdd-HHmmss}.csv");
        }

        return true;
    }

    private static string? NormalizeBearerToken(string? token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        string trimmed = token.Trim();
        if (trimmed.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed["Bearer ".Length..].Trim();
        }

        return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
    }

    private static void PrintUsage()
    {
        Console.Error.WriteLine(
            """
            Usage: BeaconBleWindows [--throttle-ms 1500] [--csv [path]] [--no-csv] [--zones <file>] [--no-zones]
              [--api-url <url>] [--store-id <id>] [--token <jwt>] [--no-post]

            By default writes beacon-YYYYMMDD-HHmmss.csv in the current directory (UTF-8, no BOM).
            Rows append in real time; use FileShare.Read so other apps can open the file while scanning.
            Each beacon is printed to the console (human-readable) and appended as one CSV row when logging is enabled.

            Zone detection (optional):
              Copy zones.example.json to zones.json and set Uuid/Major/Minor/Zone for each area beacon.
              Per-beacon RSSI is EMA-smoothed (alpha=0.25). Highest EMA wins candidate_zone.
              confirmed_zone updates only after the same candidate appears 2 times in a row (findy-fe streak logic).
              Default: zones.json in the current directory first, then beside the executable. If you run from the repo root, use --zones BeaconBleWindows\\zones.json (or run from the project folder).

            Options:
              --csv [path]   Log to CSV. With no path, same as default timestamped file in cwd.
              --no-csv       Console only, no CSV file.
              --zones <file> Use this JSON file (must exist).
              --no-zones     Disable zone detection; candidate_zone and confirmed_zone stay 0.

            Server POST (on >>> Zone confirmed, same as findy-fe):
              dotnet run -c Release -- --token "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9..."
              POST {api-url}/api/v1/beacon-signals with Authorization: Bearer <token>.
              ApiBaseUrl/StoreId: zones.json (override with --api-url / --store-id).
              nearestGridId: zones.json GridId (DB grid_id) for the confirmed zone.
              Disable POST: --no-post

            Listens for BLE advertisements and records Apple iBeacon (company id 0x004C) payloads.
            Requires Windows 10 1903+ with Bluetooth LE radio enabled.
            """);
    }
}
