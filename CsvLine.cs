using System.Globalization;
using System.Text;

namespace BeaconBleWindows;

internal static class CsvLine
{
    internal static string Build(params string[] fields)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < fields.Length; i++)
        {
            if (i > 0)
            {
                sb.Append(',');
            }

            sb.Append(EscapeField(fields[i]));
        }

        return sb.ToString();
    }

    private static string EscapeField(string value)
    {
        if (value.Length == 0)
        {
            return "";
        }

        bool mustQuote = false;
        foreach (char c in value)
        {
            if (c is ',' or '"' or '\r' or '\n')
            {
                mustQuote = true;
                break;
            }
        }

        if (!mustQuote)
        {
            return value;
        }

        var sb = new StringBuilder(value.Length + 2);
        sb.Append('"');
        foreach (char c in value)
        {
            if (c == '"')
            {
                sb.Append("\"\"");
            }
            else
            {
                sb.Append(c);
            }
        }

        sb.Append('"');
        return sb.ToString();
    }

    internal const string Header =
        "timestamp_iso,mac,bluetooth_address_hex,rssi,rssi_ema,uuid,major,minor,tx,candidate_zone,confirmed_zone";

    internal static string Row(
        DateTimeOffset when,
        string mac,
        string addressHex,
        int rssi,
        double? rssiEma,
        Guid uuid,
        int major,
        int minor,
        int tx,
        int candidateZone,
        int confirmedZone)
    {
        return Build(
            when.ToString("O", CultureInfo.InvariantCulture),
            mac,
            addressHex,
            rssi.ToString(CultureInfo.InvariantCulture),
            rssiEma.HasValue ? rssiEma.Value.ToString("F1", CultureInfo.InvariantCulture) : "",
            uuid.ToString("D", CultureInfo.InvariantCulture),
            major.ToString(CultureInfo.InvariantCulture),
            minor.ToString(CultureInfo.InvariantCulture),
            tx.ToString(CultureInfo.InvariantCulture),
            candidateZone.ToString(CultureInfo.InvariantCulture),
            confirmedZone.ToString(CultureInfo.InvariantCulture));
    }
}
