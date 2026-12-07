# OpenHdt.Mcp (MCP server)

A Model Context Protocol server over an OpenHDT session: an MCP client (Claude Code, Claude Desktop or any other)
halts, steps and inspects the K7 or K8 on the bench through 31 tools. The server speaks over stdio: only protocol
messages go to stdout, the log goes to stderr.

## Running

    dotnet build src/OpenHdt.Mcp -c Release

Register the server in the MCP client, for example in `.mcp.json`:

```json
{
  "mcpServers": {
    "openhdt": {
      "command": "dotnet",
      "args": ["src/OpenHdt.Mcp/bin/Release/net10.0/OpenHdt.Mcp.dll"]
    }
  }
}
```

or in Claude Code:

    claude mcp add openhdt -- dotnet src/OpenHdt.Mcp/bin/Release/net10.0/OpenHdt.Mcp.dll

The register database and `openhdt.json` are next to the server; `OPENHDT_DB` and `OPENHDT_Adapter__*` override them.
Both are read at the start, so a missing database or a broken adapter section stops the server before the first tool,
with the message on stderr.

## Adapter

The first tool opens the adapter, and the server holds it between calls. Only one OpenHDT process opens the adapter at
a time: the others (a Python script, the GDB server) wait up to 30 s and then fail with "adapter busy". Call
`release_adapter` before another process needs the board; the next tool takes the adapter again. `acquire_adapter`
takes it at once, so the next tool does not wait.

## Conventions

- Registers, memory, MSRs, ports, PCI and cache arrays need a halted CPU: `halt` first.
- Addresses, MSR and port numbers, register offsets and values are hex strings (`"DC000"`, `"0xDC000"`; `"1000"` is
  0x1000). Counts, lengths, sizes in bytes, timeouts, slots, ways, indexes and banks are JSON integers.
- A register is named as `search_registers` prints it, `Kind:Name` (`"Msr:SYS_CFG"`); a bare name works when only one
  kind has it.
- `read_memory` and `write_memory` take linear addresses by default (in real mode `segment*16+offset`, through the
  page tables when paging is on); `space=physical` for physical ones.
- On a dual-core K8 the tools on registers, memory, MSRs, ports, cache arrays, SMM and `step` take `core`, 0 when
  omitted (`cpu_info` gives how many there are). All cores stand or all run: `halt` and a stop of one core halt every
  core, `resume` lets every core go.

The server also sends these rules to the model as its instructions, and each tool has its own description.

## Memory

Without `dest` and `cache`, memory goes by the memory map: page by page, from where the CPU itself reads (MTRRs,
IORRs, SMM, APIC, `TOP_MEM`). DRAM goes write-back with the caches, ROM and devices over I/O uncached; while the MTRRs
are off early in POST, everything goes over I/O. `dest` (`dram`, `io`) and `cache` (`wb`, `uc`, `wc`, `cd`, `wt`, `wp`,
`uc-`) together set one type for the whole range: `dram` + `wb` is what the CPU sees, `uc` reads DRAM itself past the
caches, `io` is the I/O side (the ROM under the `F0000` shadow, devices). One without the other is an error.

A cacheable read of ROM or devices hangs the CPU until a board reset (K8, 2026-11-24): read them with `io` + `cd`,
write with `uc-`. `flush_caches` (WBINVD) in the cache-as-RAM of early POST throws the BIOS stack away.

## Tools

| Tool | What it does |
|---|---|
| **Run control** | |
| `halt` | halt every core (DBREQ#), return where core 0 stopped; a CPU that left HDT by itself (board reset, CF9, power) is taken again |
| `resume` | let every core run; returns at once |
| `step` | execute `count` instructions on one core; the other cores stay halted |
| `wait_stopped` | wait until a running CPU stops by itself (breakpoint, reset, exception), up to `timeout_ms` |
| `reset_halt` | reset and halt at the reset vector: `hardware` (default) and `init` keep the chipset and memory; `board` (SYS_RST#) is the only real reset |
| `cpu_info` | IDCODE, name in the register database, generation, run state, cores, mode of core 0, whether the adapter is held |
| **Registers** | |
| `read_registers` | read registers by name |
| `write_register` | write one register by name; `all_copies` writes every copy of an SRB, then `MISC` |
| `search_registers` | search the register database of this CPU by words of names, descriptions and fields; needs no halted CPU |
| `read_msr`, `write_msr` | an MSR, 64 bits |
| `read_io`, `write_io` | an I/O port, 1, 2 or 4 bytes |
| **Memory** | |
| `read_memory` | a hex dump, up to 65536 bytes |
| `write_memory` | write bytes given as hex in memory order; the TLB is not flushed |
| `translate` | a linear address to the physical one by the page tables |
| `flush_caches` | WBINVD, so that DRAM itself holds what the CPU wrote |
| `flush_tlb` | flush the TLB |
| **Breakpoints** | |
| `set_breakpoint` | `execute` (default), `write`, `access`, `io` in the four debug registers, or `software` (INT3, any number, RAM only); `equals`, `mask`, `not_equal` for a value condition checked by the debugger |
| `clear_breakpoint` | remove one by kind and address, or all |
| `list_breakpoints` | the breakpoints with their stop counts |
| **SMM** | |
| `enter_smm` | put the CPU into SMM (HDT SMI) and halt it at once |
| `leave_smm` | leave SMM (HDT RSM); every core runs afterwards |
| **PCI** | |
| `pci_list` | the functions on a bus: vendor:device and class |
| `pci_read` | configuration space through CF8/CFC, by default the 256-byte header as `lspci -xxx` |
| `pci_write` | configuration space in aligned accesses; no other byte is touched |
| **Cache arrays** | |
| `cache_array_list` | the diagnostic arrays of this CPU (L1D, L1I, L2, TLB, predecode, branch prediction); needs no halted CPU |
| `cache_array_read` | elements by fields, without a bus cycle |
| `cache_array_write` | write one element and read it back |
| **Adapter** | |
| `acquire_adapter` | take the adapter now |
| `release_adapter` | give the adapter to another process; the CPU stays as it is |