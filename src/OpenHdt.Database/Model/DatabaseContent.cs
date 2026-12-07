namespace OpenHdt.Database.Model;

/// <summary>What one conversion writes: the source and its CPUs.</summary>
public sealed record DatabaseContent(SourceInfo Source, IReadOnlyList<CpuEntry> Cpus);
