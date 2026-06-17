using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace BeaconBleWindows;

internal sealed class BeaconSignalCreateRequest
{
    [JsonPropertyName("storeId")]
    public long StoreId { get; init; }

    [JsonPropertyName("nearestGridId")]
    public long NearestGridId { get; init; }

    [JsonPropertyName("timestampIso")]
    public DateTimeOffset TimestampIso { get; init; }

    [JsonPropertyName("uuid")]
    public string Uuid { get; init; } = "";

    [JsonPropertyName("major")]
    public int? Major { get; init; }

    [JsonPropertyName("minor")]
    public int? Minor { get; init; }

    [JsonPropertyName("rssi")]
    public int? Rssi { get; init; }

    [JsonPropertyName("mac")]
    public string? Mac { get; init; }

    [JsonPropertyName("bluetoothAddressHex")]
    public string? BluetoothAddressHex { get; init; }

    [JsonPropertyName("tx")]
    public int? Tx { get; init; }
}

internal sealed class BeaconSignalClient : IDisposable
{
    private readonly HttpClient _http;
    private readonly string _endpoint;
    private readonly long _storeId;

    internal BeaconSignalClient(string apiBaseUrl, long storeId, string bearerToken)
    {
        _storeId = storeId;
        string baseUrl = apiBaseUrl.TrimEnd('/');
        _endpoint = $"{baseUrl}/api/v1/beacon-signals";
        _http = new HttpClient();
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
    }

    internal void PostGridChangeFireAndForget(
        long nearestGridId,
        Guid uuid,
        int major,
        int minor,
        int rssi,
        string mac,
        string bluetoothAddressHex,
        int tx)
    {
        var payload = new BeaconSignalCreateRequest
        {
            StoreId = _storeId,
            NearestGridId = nearestGridId,
            TimestampIso = DateTimeOffset.Now,
            Uuid = uuid.ToString("D"),
            Major = major,
            Minor = minor,
            Rssi = rssi,
            Mac = mac,
            BluetoothAddressHex = bluetoothAddressHex,
            Tx = tx,
        };

        _ = Task.Run(async () =>
        {
            try
            {
                using HttpResponseMessage response = await _http.PostAsJsonAsync(_endpoint, payload).ConfigureAwait(false);
                string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (response.IsSuccessStatusCode)
                {
                    Console.WriteLine($">>> Posted to server: nearestGridId={nearestGridId} ({response.StatusCode})");
                }
                else
                {
                    Console.Error.WriteLine($">>> POST failed: HTTP {(int)response.StatusCode} {response.ReasonPhrase}");
                    if (!string.IsNullOrWhiteSpace(body))
                    {
                        Console.Error.WriteLine(body);
                    }
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(">>> POST failed: " + ex.Message);
            }
        });
    }

    public void Dispose() => _http.Dispose();
}
