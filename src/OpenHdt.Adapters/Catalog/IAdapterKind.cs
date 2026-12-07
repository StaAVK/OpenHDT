using Microsoft.Extensions.Configuration;
using OpenHdt.Jtag.Adapter;

namespace OpenHdt.Adapters.Catalog;

/// <summary>One kind of adapter: its name in <c>Adapter:Kind</c> and how its section becomes adapters.</summary>
public interface IAdapterKind
{
    string Name { get; }

    /// <summary>
    /// Reads and checks the section once, so that a wrong setting fails here and not at the first lease; every call of
    /// the result makes a new adapter, not yet open.
    /// </summary>
    /// <exception cref="InvalidDataException">A setting is missing or wrong; the message names its key.</exception>
    Func<IJtagAdapter> Create(IConfigurationSection adapter);
}
