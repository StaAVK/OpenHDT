using OpenHdt.Hdt.Pipeline;

namespace OpenHdt.Hdt.Operations;

/// <summary>What each <see cref="HdtIoWidth"/> goes as: the READ operand, the write command, the bytes.</summary>
public static class HdtIoWidths
{
    public static HdtReadKind ToReadKind(this HdtIoWidth width) => width switch
    {
        HdtIoWidth.Byte => HdtReadKind.Io8,
        HdtIoWidth.Word => HdtReadKind.Io16,
        HdtIoWidth.Dword => HdtReadKind.Io32,
        _ => throw OutOfRange(width),
    };

    public static HdtCommandCode ToWriteCode(this HdtIoWidth width) => width switch
    {
        HdtIoWidth.Byte => HdtCommandCode.WriteIo8,
        HdtIoWidth.Word => HdtCommandCode.WriteIo16,
        HdtIoWidth.Dword => HdtCommandCode.WriteIo32,
        _ => throw OutOfRange(width),
    };

    public static int Bytes(this HdtIoWidth width) => width switch
    {
        HdtIoWidth.Byte => 1,
        HdtIoWidth.Word => 2,
        HdtIoWidth.Dword => 4,
        _ => throw OutOfRange(width),
    };

    /// <summary>The width of a port of 1, 2 or 4 bytes.</summary>
    public static HdtIoWidth FromBytes(int bytes) => bytes switch
    {
        1 => HdtIoWidth.Byte,
        2 => HdtIoWidth.Word,
        4 => HdtIoWidth.Dword,
        _ => throw new ArgumentOutOfRangeException(nameof(bytes), bytes, "a port is 1, 2 or 4 bytes"),
    };

    private static ArgumentOutOfRangeException OutOfRange(HdtIoWidth width) =>
        new(nameof(width), width, "not a port width");
}
