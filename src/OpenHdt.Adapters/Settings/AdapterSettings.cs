using Microsoft.Extensions.Configuration;
using OpenHdt.Adapters.Catalog;
using OpenHdt.Jtag.Adapter;

namespace OpenHdt.Adapters.Settings;

/// <summary>
/// The settings of the adapter: <see cref="FileName"/> next to this assembly, then the environment variables with
/// <see cref="EnvironmentPrefix"/> over it (<c>OPENHDT_Adapter__TckHz</c>). There is no adapter in the code: without
/// the file nothing opens one.
/// </summary>
public static class AdapterSettings
{
    public const string FileName = "openhdt.json";

    public const string EnvironmentPrefix = "OPENHDT_";

    /// <summary>
    /// The settings file next to OpenHdt.Adapters.dll. Not <see cref="AppContext.BaseDirectory"/>: under pythonnet 3.2.1
    /// it is empty (2026-11-19) [H].
    /// </summary>
    public static string FilePath =>
        Path.Combine(Path.GetDirectoryName(typeof(AdapterSettings).Assembly.Location)!, FileName);

    /// <summary>The file, then the OPENHDT_* variables over it.</summary>
    /// <exception cref="FileNotFoundException">The settings file is missing.</exception>
    public static IConfiguration Load() => Load(FilePath);

    /// <summary>What a front-end gives the session: a new adapter of the configured kind on every call.</summary>
    /// <exception cref="FileNotFoundException">The settings file is missing.</exception>
    /// <exception cref="InvalidDataException">A setting is missing or wrong; the message names the file and the key.</exception>
    public static Func<IJtagAdapter> LoadAdapter() => LoadAdapter(FilePath);

    internal static IConfiguration Load(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"the adapter settings {path} are missing: the adapter comes only from them", path);

        return new ConfigurationBuilder()
            .AddJsonFile(path, optional: false, reloadOnChange: false)
            .AddEnvironmentVariables(EnvironmentPrefix)
            .Build();
    }

    internal static Func<IJtagAdapter> LoadAdapter(string path)
    {
        var configuration = Load(path);
        try
        {
            return AdapterCatalog.Create(configuration);
        }
        catch (InvalidDataException e)
        {
            // the parsers know keys, not where the values came from
            throw new InvalidDataException($"{path} (or {EnvironmentPrefix}* variables): {e.Message}", e);
        }
    }
}
