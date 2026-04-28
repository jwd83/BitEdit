using System.Buffers.Binary;
using System.Globalization;

namespace BiteEdit.Core.Scans;

public static class ScanValueTypeExtensions
{
    public static string DisplayName(this ScanValueType valueType)
    {
        return valueType switch
        {
            ScanValueType.Int8 => "Int8",
            ScanValueType.UInt8 => "UInt8",
            ScanValueType.Int16 => "Int16",
            ScanValueType.UInt16 => "UInt16",
            ScanValueType.Int32 => "Int32",
            ScanValueType.UInt32 => "UInt32",
            ScanValueType.Int64 => "Int64",
            ScanValueType.UInt64 => "UInt64",
            ScanValueType.Float32 => "Float32",
            ScanValueType.Float64 => "Float64",
            _ => valueType.ToString()
        };
    }

    public static int ByteWidth(this ScanValueType valueType)
    {
        return valueType switch
        {
            ScanValueType.Int8 or ScanValueType.UInt8 => 1,
            ScanValueType.Int16 or ScanValueType.UInt16 => 2,
            ScanValueType.Int32 or ScanValueType.UInt32 or ScanValueType.Float32 => 4,
            ScanValueType.Int64 or ScanValueType.UInt64 or ScanValueType.Float64 => 8,
            _ => throw new ArgumentOutOfRangeException(nameof(valueType), valueType, null)
        };
    }

    public static byte[] ParseBytes(this ScanValueType valueType, string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new FormatException("Enter a value to scan for.");
        }

        var trimmed = text.Trim();
        var bytes = new byte[valueType.ByteWidth()];

        switch (valueType)
        {
            case ScanValueType.Int8:
                bytes[0] = unchecked((byte)sbyte.Parse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture));
                break;
            case ScanValueType.UInt8:
                bytes[0] = byte.Parse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture);
                break;
            case ScanValueType.Int16:
                BinaryPrimitives.WriteInt16LittleEndian(
                    bytes,
                    short.Parse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture));
                break;
            case ScanValueType.UInt16:
                BinaryPrimitives.WriteUInt16LittleEndian(
                    bytes,
                    ushort.Parse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture));
                break;
            case ScanValueType.Int32:
                BinaryPrimitives.WriteInt32LittleEndian(
                    bytes,
                    int.Parse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture));
                break;
            case ScanValueType.UInt32:
                BinaryPrimitives.WriteUInt32LittleEndian(
                    bytes,
                    uint.Parse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture));
                break;
            case ScanValueType.Int64:
                BinaryPrimitives.WriteInt64LittleEndian(
                    bytes,
                    long.Parse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture));
                break;
            case ScanValueType.UInt64:
                BinaryPrimitives.WriteUInt64LittleEndian(
                    bytes,
                    ulong.Parse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture));
                break;
            case ScanValueType.Float32:
                BinaryPrimitives.WriteSingleLittleEndian(
                    bytes,
                    float.Parse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture));
                break;
            case ScanValueType.Float64:
                BinaryPrimitives.WriteDoubleLittleEndian(
                    bytes,
                    double.Parse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(valueType), valueType, null);
        }

        return bytes;
    }

    public static string FormatBytes(this ScanValueType valueType, ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < valueType.ByteWidth())
        {
            return "<unreadable>";
        }

        return valueType switch
        {
            ScanValueType.Int8 => ((sbyte)bytes[0]).ToString(CultureInfo.InvariantCulture),
            ScanValueType.UInt8 => bytes[0].ToString(CultureInfo.InvariantCulture),
            ScanValueType.Int16 => BinaryPrimitives.ReadInt16LittleEndian(bytes).ToString(CultureInfo.InvariantCulture),
            ScanValueType.UInt16 => BinaryPrimitives.ReadUInt16LittleEndian(bytes).ToString(CultureInfo.InvariantCulture),
            ScanValueType.Int32 => BinaryPrimitives.ReadInt32LittleEndian(bytes).ToString(CultureInfo.InvariantCulture),
            ScanValueType.UInt32 => BinaryPrimitives.ReadUInt32LittleEndian(bytes).ToString(CultureInfo.InvariantCulture),
            ScanValueType.Int64 => BinaryPrimitives.ReadInt64LittleEndian(bytes).ToString(CultureInfo.InvariantCulture),
            ScanValueType.UInt64 => BinaryPrimitives.ReadUInt64LittleEndian(bytes).ToString(CultureInfo.InvariantCulture),
            ScanValueType.Float32 => BinaryPrimitives.ReadSingleLittleEndian(bytes).ToString("G9", CultureInfo.InvariantCulture),
            ScanValueType.Float64 => BinaryPrimitives.ReadDoubleLittleEndian(bytes).ToString("G17", CultureInfo.InvariantCulture),
            _ => throw new ArgumentOutOfRangeException(nameof(valueType), valueType, null)
        };
    }

    public static int CompareBytes(
        this ScanValueType valueType,
        ReadOnlySpan<byte> previousBytes,
        ReadOnlySpan<byte> currentBytes)
    {
        if (previousBytes.Length < valueType.ByteWidth() ||
            currentBytes.Length < valueType.ByteWidth())
        {
            throw new ArgumentException("Both values must contain enough bytes for the selected type.");
        }

        return valueType switch
        {
            ScanValueType.Int8 => ((sbyte)previousBytes[0]).CompareTo((sbyte)currentBytes[0]),
            ScanValueType.UInt8 => previousBytes[0].CompareTo(currentBytes[0]),
            ScanValueType.Int16 => BinaryPrimitives.ReadInt16LittleEndian(previousBytes)
                .CompareTo(BinaryPrimitives.ReadInt16LittleEndian(currentBytes)),
            ScanValueType.UInt16 => BinaryPrimitives.ReadUInt16LittleEndian(previousBytes)
                .CompareTo(BinaryPrimitives.ReadUInt16LittleEndian(currentBytes)),
            ScanValueType.Int32 => BinaryPrimitives.ReadInt32LittleEndian(previousBytes)
                .CompareTo(BinaryPrimitives.ReadInt32LittleEndian(currentBytes)),
            ScanValueType.UInt32 => BinaryPrimitives.ReadUInt32LittleEndian(previousBytes)
                .CompareTo(BinaryPrimitives.ReadUInt32LittleEndian(currentBytes)),
            ScanValueType.Int64 => BinaryPrimitives.ReadInt64LittleEndian(previousBytes)
                .CompareTo(BinaryPrimitives.ReadInt64LittleEndian(currentBytes)),
            ScanValueType.UInt64 => BinaryPrimitives.ReadUInt64LittleEndian(previousBytes)
                .CompareTo(BinaryPrimitives.ReadUInt64LittleEndian(currentBytes)),
            ScanValueType.Float32 => BinaryPrimitives.ReadSingleLittleEndian(previousBytes)
                .CompareTo(BinaryPrimitives.ReadSingleLittleEndian(currentBytes)),
            ScanValueType.Float64 => BinaryPrimitives.ReadDoubleLittleEndian(previousBytes)
                .CompareTo(BinaryPrimitives.ReadDoubleLittleEndian(currentBytes)),
            _ => throw new ArgumentOutOfRangeException(nameof(valueType), valueType, null)
        };
    }
}
