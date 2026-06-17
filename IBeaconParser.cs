using System.Buffers.Binary;
using Windows.Storage.Streams;

namespace BeaconBleWindows;

internal static class IBeaconParser
{
    private const ushort AppleCompanyId = 0x004C;

    internal readonly record struct IBeacon(Guid Uuid, int Major, int Minor, int MeasuredPowerDbm);

    internal static bool TryParse(ushort companyId, IBuffer? data, out IBeacon beacon)
    {
        beacon = default;
        if (companyId != AppleCompanyId || data == null || data.Length < 23)
        {
            return false;
        }

        var bytes = new byte[data.Length];
        DataReader.FromBuffer(data).ReadBytes(bytes);

        if (bytes[0] != 0x02 || bytes[1] != 0x15)
        {
            return false;
        }

        ReadOnlySpan<byte> uuidSpan = bytes.AsSpan(2, 16);
        var uuidHex = Convert.ToHexString(uuidSpan);
        var uuid = Guid.ParseExact(uuidHex, "N");

        int major = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(18, 2));
        int minor = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(20, 2));
        int tx = (sbyte)bytes[22];

        beacon = new IBeacon(uuid, major, minor, tx);
        return true;
    }
}
