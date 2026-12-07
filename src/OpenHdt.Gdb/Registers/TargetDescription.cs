using System.Text;

namespace OpenHdt.Gdb.Registers;

/// <summary><c>target.xml</c>: the architecture and the features of a set of <see cref="GdbRegisters"/>.</summary>
internal static class TargetDescription
{
    public const string Annex = "target.xml";

    public static string Build(GdbRegisters registers)
    {
        var xml = new StringBuilder();
        xml.Append("<?xml version=\"1.0\"?>\n<!DOCTYPE target SYSTEM \"gdb-target.dtd\">\n<target version=\"1.0\">\n");
        xml.Append($"  <architecture>{registers.Name}</architecture>\n");
        string? feature = null;
        for (int n = 0; n < registers.All.Count; n++)
        {
            var register = registers.All[n];
            if (register.Feature != feature)
            {
                if (feature is not null)
                    xml.Append("  </feature>\n");

                feature = register.Feature;
                xml.Append($"  <feature name=\"{feature}\">\n");
            }

            xml.Append($"    <reg name=\"{register.Name}\" bitsize=\"{register.Bits}\" type=\"{register.Type}\" regnum=\"{n}\"");
            if (register.Group is { } group)
                xml.Append($" group=\"{group}\"");

            xml.Append("/>\n");
        }

        xml.Append("  </feature>\n</target>\n");

        return xml.ToString();
    }
}
