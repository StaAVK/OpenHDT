namespace OpenHdt.Hdt.Tests.Operations;

/// <summary>Which adapter stands in front of the chain model.</summary>
public enum AdapterKind
{
    /// <summary><c>FakeJtagAdapter</c>: a built-in TAP, scan-level commands run directly.</summary>
    Fake,

    /// <summary><c>FtdiAdapter</c> over <c>FakeFtdiPort</c>: SoftTap, the MPSSE stream, GPIO pins with polarity.</summary>
    Ftdi,
}
