using System.Buffers.Binary;

namespace SynapseFree.Core.Protocol;

/// <summary>Status byte (offset 0) of a Razer report.</summary>
public enum RazerStatus : byte
{
    New = 0x00,
    Busy = 0x01,
    Successful = 0x02,
    Failure = 0x03,
    Timeout = 0x04,
    NotSupported = 0x05,
}

/// <summary>
/// The 90-byte Razer control report (documented publicly by the OpenRazer project):
/// <code>
/// [0] status  [1] transaction id  [2..3] remaining packets (BE)  [4] protocol type  [5] data size
/// [6] command class  [7] command id  [8..87] arguments  [88] crc (XOR of bytes 2..87)  [89] reserved
/// </code>
/// </summary>
public sealed class RazerReport
{
    public const int Size = 90;
    public const int ArgumentsLength = 80;
    public const int ArgumentsOffset = 8;
    public const int CrcOffset = 88;

    /// <summary>Storage selector argument: 0 = no store (RAM only), 1 = variable store (persisted).</summary>
    public const byte NoStore = 0x00;
    public const byte VarStore = 0x01;

    public RazerStatus Status { get; set; }
    public byte TransactionId { get; set; }
    public ushort RemainingPackets { get; set; }
    public byte ProtocolType { get; set; }
    public byte DataSize { get; set; }
    public byte CommandClass { get; set; }
    public byte CommandId { get; set; }
    public byte[] Arguments { get; } = new byte[ArgumentsLength];
    public byte Crc { get; private set; }
    public byte Reserved { get; set; }

    /// <summary>
    /// Keep <see cref="TransactionId"/> as set instead of using the transport's. Some commands need a specific
    /// transaction ID on a device that otherwise uses another (e.g. the Naga's lighting).
    /// </summary>
    public bool OwnTransactionId { get; set; }

    public static RazerReport Create(byte commandClass, byte commandId, byte dataSize, byte transactionId = 0xFF) => new()
    {
        Status = RazerStatus.New,
        TransactionId = transactionId,
        CommandClass = commandClass,
        CommandId = commandId,
        DataSize = dataSize,
    };

    /// <summary>Serializes the report (90 bytes) and computes the CRC.</summary>
    public byte[] ToBytes()
    {
        var bytes = new byte[Size];
        WriteTo(bytes);
        return bytes;
    }

    public void WriteTo(Span<byte> destination)
    {
        if (destination.Length < Size)
            throw new ArgumentException($"Destination must be at least {Size} bytes.", nameof(destination));

        destination[..Size].Clear();
        destination[0] = (byte)Status;
        destination[1] = TransactionId;
        BinaryPrimitives.WriteUInt16BigEndian(destination[2..4], RemainingPackets);
        destination[4] = ProtocolType;
        destination[5] = DataSize;
        destination[6] = CommandClass;
        destination[7] = CommandId;
        Arguments.CopyTo(destination[ArgumentsOffset..(ArgumentsOffset + ArgumentsLength)]);
        Crc = CalculateCrc(destination);
        destination[CrcOffset] = Crc;
        destination[89] = Reserved;
    }

    public static RazerReport Parse(ReadOnlySpan<byte> source)
    {
        if (source.Length < Size)
            throw new ArgumentException($"A Razer report is {Size} bytes; got {source.Length}.", nameof(source));

        var report = new RazerReport
        {
            Status = (RazerStatus)source[0],
            TransactionId = source[1],
            RemainingPackets = BinaryPrimitives.ReadUInt16BigEndian(source[2..4]),
            ProtocolType = source[4],
            DataSize = source[5],
            CommandClass = source[6],
            CommandId = source[7],
            Crc = source[CrcOffset],
            Reserved = source[89],
        };
        source[ArgumentsOffset..(ArgumentsOffset + ArgumentsLength)].CopyTo(report.Arguments);
        return report;
    }

    /// <summary>XOR of bytes 2..87 inclusive.</summary>
    public static byte CalculateCrc(ReadOnlySpan<byte> report)
    {
        byte crc = 0;
        for (int i = 2; i < CrcOffset; i++)
            crc ^= report[i];
        return crc;
    }

    public bool IsCrcValid(ReadOnlySpan<byte> raw) => CalculateCrc(raw) == raw[CrcOffset];

    public override string ToString() =>
        $"status={Status} txn=0x{TransactionId:X2} class=0x{CommandClass:X2} id=0x{CommandId:X2} size={DataSize} " +
        $"args={Convert.ToHexString(Arguments, 0, Math.Min(Math.Max((int)DataSize, 1), ArgumentsLength))}";
}
