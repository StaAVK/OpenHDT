namespace OpenHdt.Hdt.Testing.Cpu;

/// <summary>The state of one core: registers and the address register of LOAD_ADDRESS. Memory and ports belong to the CPU.</summary>
public sealed class FakeHdtCore(int number)
{
    /// <summary>GPR numbers 0x00-0x5F: the x86 registers, then FPU and XMM parts of K7 in HDT 7.</summary>
    public const int GprCount = 0x60;

    public const int Rflags = 8;

    public const int Rip = 9;

    /// <summary>rIP at the reset vector, CS F000 [H].</summary>
    public const ulong ResetRip = 0xFFF0;

    /// <summary>SRB that carries the high half of an MSR.</summary>
    public const uint MsrHighSrb = 0x24C;

    public int Number { get; } = number;

    /// <summary>rAX..rDI (0-7), rFLAGS (8), rIP (9), then the rest of the GPR numbers.</summary>
    public ulong[] Gpr { get; } = new ulong[GprCount];

    public Dictionary<uint, ulong> Srb { get; } = [];

    public Dictionary<uint, ulong> Msr { get; } = [];

    /// <summary>The operand of the last LOAD_ADDRESS; memory accesses of 32 bits advance it by 4.</summary>
    public ulong Address { get; set; }

    /// <summary>The core is in HDT. DBRDY of the CPU is high while any core is [H].</summary>
    public bool IsHalted { get; internal set; }
}
