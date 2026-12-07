using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Link;

namespace OpenHdt.Hdt.Operations;

/// <summary>
/// One CPU over HDT, the selected cores of it: what the layers above use. A generation of CPUs that differs
/// gets its own implementation, chosen by the catalog of generations of the session.
/// </summary>
public interface IHdtCpu : IHdtRunControl, IHdtGpr, IHdtSrb, IHdtMsr, IHdtMemory, IHdtIo
{
    IHdtLink Link { get; }

    CoreSelection Cores { get; }
}
