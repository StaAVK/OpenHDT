using OpenHdt.Bits;
using OpenHdt.Hdt.Frames;

namespace OpenHdt.Session.Registers;

/// <summary>
/// The GPRs, SRBs and MSRs of the CPU by the names of the register database, as a service of the session. Nothing is
/// cached: the CPU must be in HDT. Wide registers are reached by the rules of the generation. A name is looked up within
/// its kind, ignoring case; a missing one is <see cref="KeyNotFoundException"/>.
/// </summary>
/// <remarks>
/// A value read is exactly as wide as the register. A value written may be narrower, zeros are added above; a wider one is
/// <see cref="ArgumentException"/>. <c>cores</c>: null is core 0; a read goes to one core, a write to one or to all; a
/// mask of more than one core but not all is <see cref="ArgumentException"/>, a core the CPU does not have
/// <see cref="ArgumentOutOfRangeException"/>.
/// </remarks>
public interface IRegisterService
{
    ValueTask<BitString> ReadGprAsync(string name, CoreSelection? cores = null, CancellationToken ct = default);

    ValueTask WriteGprAsync(string name, BitString value, CoreSelection? cores = null, CancellationToken ct = default);

    ValueTask<BitString> ReadSrbAsync(string name, CoreSelection? cores = null, CancellationToken ct = default);

    /// <summary>
    /// With <paramref name="allCopies"/> the value goes to every copy of the register in the database in order, at the
    /// width of each, then to the MISC of the database; an SRB without copies is written alone.
    /// </summary>
    ValueTask WriteSrbAsync(string name, BitString value, bool allCopies = false, CoreSelection? cores = null,
        CancellationToken ct = default);

    ValueTask<BitString> ReadMsrAsync(string name, CoreSelection? cores = null, CancellationToken ct = default);

    ValueTask WriteMsrAsync(string name, BitString value, CoreSelection? cores = null, CancellationToken ct = default);
}
