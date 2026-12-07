using OpenHdt.Database.Model;

namespace OpenHdt.Database.Repositories;

/// <summary>What a session needs from the register database: a CPU record and its register set by IDCODE.</summary>
public interface IRegisterRepository
{
    /// <summary>The CPU matching the IDCODE; with several matches the narrowest mask wins.</summary>
    /// <returns>The CPU, or null when none matches.</returns>
    DatabaseCpu? FindCpu(uint idcode);

    /// <summary>The whole register set of the CPU matching the IDCODE, as <see cref="FindCpu"/> picks it.</summary>
    /// <returns>The set, or null when no CPU matches.</returns>
    RegisterSetContent? LoadSet(uint idcode);
}
