namespace OpenHdt.Session.Mode;

/// <summary>The operating mode of the CPU: long mode by EFER.LMA, then protected mode by CR0.PE.</summary>
public enum CpuOperatingMode
{
    Real,
    Protected,

    /// <summary>EFER.LMA: 64-bit code or compatibility mode, as <see cref="CodeWidth"/> tells.</summary>
    Long,
}
