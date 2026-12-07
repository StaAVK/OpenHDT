namespace OpenHdt.Session.Pci;

/// <summary>A PCI function: bus 0..255, device 0..31, function 0..7.</summary>
public readonly record struct PciAddress(int Bus, int Device, int Function)
{
    public override string ToString() => $"{Bus:X2}:{Device:X2}.{Function:X}";
}
