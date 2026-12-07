# OpenHDT

OpenHDT is an open hardware debugger for AMD K7 (Athlon XP) and K8 (Athlon 64, Opteron) processors over the HDT
debug port, reached through JTAG. It runs on a PC, talks to the target board through an FT232H USB adapter with
level shifters, and gives full control of the CPU: stop and run, registers, MSRs, memory, I/O ports, PCI
configuration space, hardware and software breakpoints, System Management Mode and the internal cache arrays.

The debugger is written in C# on .NET 10. It can be driven by an AI assistant through an MCP server, by scripts
through a Python package, and by GDB, IDA Pro or Ghidra through a GDB remote server.

## Features

| Area | What is available |
|---|---|
| Run control | halt, resume, single step, wait for a stop, CPU reset with halt, board reset |
| Registers | general-purpose and system registers, MSRs, compound registers; read, write and decode into fields; search by words in names and descriptions |
| Memory | read and write by linear or physical address; page-table walk (address translation, above 4 GiB on K8); I/O ports |
| Memory map | by default memory goes where the CPU itself reads it (MTRRs, IORRs, SMM, APIC, `TOP_MEM`): DRAM write-back with the caches, ROM and devices over I/O uncached; an explicit destination and cache type override it |
| Breakpoints | the four debug-register slots (execution, data write, data access, I/O); software breakpoints (`INT3`) without a limit, where the CPU reads its code from DRAM |
| Cores | dual-core K8: every operation takes a core; all cores stop together and run together |
| SMM | enter and leave System Management Mode on request |
| PCI | list devices, read and write configuration space |
| Caches | flush caches and TLB; list, read and write the internal cache arrays (tags, data, state) |
| GDB | remote server for GDB, IDA Pro and Ghidra: 32-bit and real-mode code, x86-64 on K8, cores as threads |
| Adapter sharing | several OpenHDT processes take the adapter in turn; the CPU state survives the hand-over |

Checked on the board: AMD Athlon XP (K7, Barton core), single-core K8 (DH rev E6) and dual-core K8 (BH rev E4/E9)
on a single-TAP JTAG chain, with an FT232H adapter. The register database covers every K7 and the K8 parts for
Socket 754, 939 and 940.

## Requirements

- Windows with the .NET 10 SDK.
- An FT232H adapter with the FTDI D2XX driver, connected to the board's debug header through level shifters.
- For scripting: Python 3 with `pythonnet`.
- For source-level debugging: GDB (or IDA Pro, Ghidra) with x86 support.

## Build and test

```
dotnet build OpenHdt.sln -c Release
dotnet test --solution OpenHdt.sln -c Release   # no hardware needed
python -m pytest python/tests                   # Python package, no .NET needed
```

## Configure the adapter

The adapter is described in `openhdt.json` at the repository root; the build copies it next to the MCP server, the
Python facade and the GDB server.

```json
{
  "Adapter": {
    "Kind": "Ft232h",
    "Device": { "Serial": null, "Description": null, "Index": null },
    "TckHz": 10000000,
    "Lines": {
      "TRST#": { "Pin": "AdBus4", "ActiveLow": true },
      "DBREQ#": { "Pin": "AdBus5", "ActiveLow": true },
      "DBRDY": { "Pin": "AdBus6", "ActiveLow": false },
      "SRST#": { "Pin": "AcBus0", "ActiveLow": false }
    },
    "OutputEnable": { "Pin": "AcBus1", "ActiveLow": false }
  }
}
```

- `Kind` selects the adapter type; the rest of the section belongs to that type.
- `Lines` maps the debug signals to adapter pins and sets their polarity. `DBREQ#` asks the CPU to enter debug
  mode, `DBRDY` reports that it is there, `SRST#` resets the board.
- Any value can be overridden by an environment variable with the `OPENHDT_` prefix, for example
  `OPENHDT_Adapter__TckHz=6000000`.

The register database `database/registers.db` is part of the repository; the build copies it next to the MCP server,
the Python facade and the GDB server. `OPENHDT_DB` points them to another file.

## MCP server

`src/OpenHdt.Mcp` is an MCP server on stdio. Register it in your MCP client, for example in `.mcp.json`:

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

The server offers 31 tools: `halt`, `resume`, `step`, `wait_stopped`, `reset_halt`, `read_registers`,
`write_register`, `search_registers`, `read_msr`, `write_msr`, `read_memory`, `write_memory`, `translate`,
`read_io`, `write_io`, `set_breakpoint`, `clear_breakpoint`, `list_breakpoints`, `enter_smm`, `leave_smm`,
`pci_list`, `pci_read`, `pci_write`, `cache_array_list`, `cache_array_read`, `cache_array_write`, `flush_caches`,
`flush_tlb`, `cpu_info`, `acquire_adapter`, `release_adapter`.

Conventions:

- Addresses, register numbers and values are hex strings (`"DC000"`, `"0xDC000"`); counts and sizes are integers.
- Registers are named `Kind:Name` (`Msr:SYS_CFG`); a bare name works when only one kind has it.
- Most tools need a halted CPU: call `halt` first.
- Memory goes by the memory map unless `dest` and `cache` are given together; software breakpoints are set only
  where the CPU reads its code from DRAM.
- On a dual-core K8, tools take `core` (0 when omitted); all cores stop and run together.
- The server keeps the adapter between calls. Call `release_adapter` before another process (a Python script)
  needs the board.

## Python package

```
dotnet build src/OpenHdt.Python -c Release
python -m pip install -e python[dev]
```

```python
import openhdt

with openhdt.open() as hdt:
    hdt.halt()                       # Stop: where the CPU stopped and why
    hdt.read_gpr("rIP")              # int of any width; by database name or HDT number
    hdt.write_gpr("rAX", 0xBEEF)
    hdt.read_msr("SYS_CFG")
    hdt.read_memory(0x1000, 16)      # bytes, by the memory map; physical=True for physical addresses
    hdt.set_breakpoint(0xFE858)      # a hardware breakpoint on execution
    hdt.resume()
    hdt.wait_stopped(5000)           # Stop, or None after the timeout
```

The adapter is taken by the first call and released by `release()` or at the end of the `with` block. Examples are
in `python/examples` (board reset, a screenshot of the VGA text screen).

## GDB server

```
dotnet build src/OpenHdt.Gdb -c Release
src/OpenHdt.Gdb/bin/Release/net10.0/openhdt-gdb.exe [--listen host:port] [--pc-mode linear|raw] [--arch auto|i386|x86-64]
```

```
(gdb) target remote 127.0.0.1:3333
```

- The CPU stops when GDB connects; `detach` lets it run, `kill` leaves it halted. One client at a time.
- `--arch auto` picks the 32-bit description, or x86-64 on a K8 in long mode. In real mode `eip` is the linear
  address (CS base + IP), so `break *0xFE858` and `stepi` work from the reset vector on.
- `break` puts `INT3` in RAM; in ROM use `hbreak`. `hbreak` and `watch` share the four debug registers.
- `monitor help` lists the server commands: `reset` (board reset, CPU at the reset vector), `memtype`, `msr`,
  `pc`, `arch`.
- On a dual-core K8 each core is a GDB thread.

[src/OpenHdt.Gdb/README.md](src/OpenHdt.Gdb/README.md) has the details: the 32/16-bit disassembly hook for real
mode, IDA Pro settings, the x86-64 target.

## Documents

- [Architecture](docs/architecture.md): projects, layers and the main design ideas.
- [The HDT interface](docs/hdt.md): lines, frames, commands, registers and memory as seen on K7 and K8.
- [Wiring](docs/wiring.md): debug header pinout and signal levels of K7 and K8, FT232H pins.
- [MCP server](src/OpenHdt.Mcp/README.md), [Python package](python/README.md),
  [GDB server](src/OpenHdt.Gdb/README.md): details of each front end.

## License

OpenHDT is licensed under the GNU General Public License, version 3 only ([LICENSE](LICENSE)).
