namespace OpenHdt.Session.Mode;

/// <summary>
/// The mode of the halted CPU, from CR0, EFER, the CS attributes, CR4 and DebugStatus. Compatibility mode is
/// <see cref="CpuOperatingMode.Long"/> with 16- or 32-bit code.
/// </summary>
public sealed record CpuMode(CpuOperatingMode Mode, CodeWidth Code, bool Paging, bool Pse, bool Pae, bool Smm);
