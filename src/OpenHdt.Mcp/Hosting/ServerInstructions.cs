namespace OpenHdt.Mcp.Hosting;

/// <summary>What the model is told about the server as a whole.</summary>
internal static class ServerInstructions
{
    public const string Text =
        """
        OpenHDT: a debugger of AMD K7 (Athlon XP) and K8 through HDT over JTAG, by the FT232H adapter with level shifters.
        - Registers, memory, MSRs, ports, PCI and cache arrays need a halted CPU: halt first.
        - Addresses, MSR and port numbers, register offsets and values are hex strings ("DC000", "0xDC000"; "1000" is
          0x1000). Counts, lengths, sizes in bytes, timeouts, slots, ways, indexes and banks are JSON integers.
        - A register is named as search_registers prints it, Kind:Name ("Msr:SYS_CFG"); a bare name works when only one
          kind has it.
        - read_memory and write_memory take linear addresses by default (in real mode segment*16+offset);
          space=physical for physical ones.
        - Without dest and cache memory goes by the memory map, where the CPU itself reads (MTRRs, IORRs, SMM, APIC,
          TOP_MEM): DRAM write-back with the caches, ROM and devices over I/O uncached, all over I/O while the MTRRs are
          off early in POST. dest and cache together override it. A cacheable read of the ROM or of devices hangs the
          CPU until a board reset, so do io+cd and a write with uc-. A software breakpoint is set only where the CPU
          reads its code from DRAM. flush_caches (WBINVD) throws the BIOS stack away in cache-as-RAM early in POST.
        - resume lets the CPU go; it runs until halt or until it stops by itself (wait_stopped).
        - A dual core K8 has cores 0 and 1 (cpu_info): tools on registers, memory, MSRs, ports, cache arrays, SMM and step
          take core, 0 when omitted. All cores stand or all run: halt and a stop of one core halt every core, resume lets
          every core go. A hardware breakpoint goes to every core unless core names one.
        - The server holds the adapter between calls. Call release_adapter before a Python script needs the board; the
          next tool takes the adapter again.
        - reset_halt kind=board is the only real reset; hardware and init keep the chipset and memory, and MSRs on K7
          (on K8 MSRs start over). On K8 one step follows a reset, so the registers are the real ones at F000:FFF0.
        """;
}
