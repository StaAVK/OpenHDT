namespace OpenHdt.Python.Run;

/// <summary>Where the CPU is: CS and the instruction pointer.</summary>
public sealed record ScriptAddress(int Cs, ulong Ip)
{
    public override string ToString() => $"{Cs:X4}:{Ip:X8}";
}
