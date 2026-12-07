using Microsoft.Extensions.Configuration;
using OpenHdt.Adapters.Ft232h;
using OpenHdt.Jtag.Adapter;

namespace OpenHdt.Adapters.Catalog;

/// <summary>The kinds of adapter the debugger knows; the settings pick one by <c>Adapter:Kind</c>.</summary>
public static class AdapterCatalog
{
    public const string Section = "Adapter";

    public static IReadOnlyList<IAdapterKind> Kinds { get; } = [new Ft232hAdapterKind()];

    /// <summary>The adapters of the kind the configuration names, built from its <see cref="Section"/>.</summary>
    /// <exception cref="InvalidDataException">No kind, an unknown kind, or a wrong setting of the kind.</exception>
    public static Func<IJtagAdapter> Create(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var section = configuration.GetSection(Section);
        var kind = section.GetSection("Kind");
        string known = string.Join(", ", Kinds.Select(k => k.Name));
        if (string.IsNullOrEmpty(kind.Value))
            throw new InvalidDataException($"{kind.Path} is missing: it names the adapter ({known})");

        var found = Kinds.FirstOrDefault(k => string.Equals(k.Name, kind.Value, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException($"{kind.Path} '{kind.Value}' is not a known adapter ({known})");

        return found.Create(section);
    }
}
