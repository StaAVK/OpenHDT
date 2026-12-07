using OpenHdt.Session.Generations.K7;
using OpenHdt.Session.Generations.K8;

namespace OpenHdt.Session.Generations;

/// <summary>The generations the debugger knows, by the AMD family the database records for a CPU.</summary>
public static class HdtGenerationCatalog
{
    public static IReadOnlyList<IHdtGeneration> All { get; } = [new K7Generation(), new K8Generation()];

    /// <returns>null for a family no generation serves.</returns>
    public static IHdtGeneration? Find(int family) => All.FirstOrDefault(g => g.Family == family);
}
