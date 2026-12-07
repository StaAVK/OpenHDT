using OpenHdt.Hdt.Frames;

namespace OpenHdt.Session.Mode;

/// <summary>The mode of a halted core; null is core 0.</summary>
public interface IModeService
{
    ValueTask<CpuMode> ReadAsync(CoreSelection? cores = null, CancellationToken ct = default);
}
