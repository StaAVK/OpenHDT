using System.Globalization;
using ModelContextProtocol;
using OpenHdt.Session.Pci;

namespace OpenHdt.Mcp.Pci;

/// <summary>A PCI function as the model writes it: <c>b:d.f</c> or <c>d.f</c> on bus 0, hex.</summary>
internal static class PciFunctions
{
    public static PciAddress Parse(string? text)
    {
        var parts = (text ?? "").Trim().Split(':');
        var bus = parts.Length == 2 ? parts[0] : "0";
        var deviceFunction = parts[^1].Split('.');
        if (parts.Length > 2 || deviceFunction.Length != 2
            || !TryHex(bus, out int b) || !TryHex(deviceFunction[0], out int d) || !TryHex(deviceFunction[1], out int f))
        {
            throw new McpException($"address: '{text}' is not a PCI function like \"0:1.1\" or \"1.1\"");
        }

        return new PciAddress(b, d, f);
    }

    private static bool TryHex(string text, out int value) =>
        int.TryParse(text.Trim(), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value);
}
