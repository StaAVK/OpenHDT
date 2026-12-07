# Architecture

## Layers

```
   MCP server      Python package      GDB server
        \                |                /
         \               |               /
          Debug session  ───────────  Register database (SQLite)
               │
        HDT protocol core  (one CPU, no JTAG)
               │
        HDT over JTAG      (debug lines DBREQ# / DBRDY)
               │
        JTAG adapter contract (command queue, TAP states, lines)
               │
        FT232H adapter (MPSSE)
```

Each layer depends only on the layers below it and talks to them through an interface. The front ends see only
the session.

## Projects

| Project | Role |
|---|---|
| `OpenHdt.Bits` | bit strings of any length; no dependencies |
| `OpenHdt.Jtag` | adapter contract `IJtagAdapter`: a queue of scan-level commands, TAP states, named lines |
| `OpenHdt.Jtag.SoftTap` | software TAP state machine for adapters that shift raw bits |
| `OpenHdt.Jtag.Ftdi` | FT232H adapter (MPSSE over the D2XX driver) |
| `OpenHdt.Hdt` | HDT protocol core for one CPU: frame codecs, command batches, the CPU interfaces and `PdmHdtCpu`, the protocol CPU shared by K7 and K8; knows nothing of JTAG |
| `OpenHdt.Hdt.Jtag` | delivers HDT batches over JTAG and drives the debug lines |
| `OpenHdt.Database` | register database: model, SQLite schema on EF Core, `RegisterRepository` that holds the whole database in memory; knows nothing of HDT |
| `OpenHdt.Session` | the debug session: adapter lease, CPU generations (K7, K8), memory map, cores, services for the front ends |
| `OpenHdt.Adapters` | adapter factory: reads `openhdt.json` and builds the adapter named by `Adapter:Kind` |
| `OpenHdt.Mcp` | MCP server over the session |
| `OpenHdt.Python` | synchronous facade for the Python package (`python/openhdt`, via pythonnet) |
| `OpenHdt.Gdb` | GDB remote server `openhdt-gdb` over the session (TCP, one client) |
| `database/registers.db` | the register database (SQLite); the build copies it next to the MCP server, the Python facade and the GDB server |

## Main ideas

### Interfaces at every boundary

| Boundary | Interface | Meaning |
|---|---|---|
| JTAG adapter | `IJtagAdapter.ExecuteAsync(JtagQueue)` | the layers above build a queue of scans; the adapter runs it. Any adapter can replace another |
| HDT delivery | `IHdtLink.ExecuteAsync(HdtBatch)` | a batch of HDT commands for one CPU; the JTAG link is one way to deliver it |
| Frame format | `IHdtFrameCodec` | how an HDT command is packed into the HDT data register (38, 74, 78 or 80 bits); the width comes from the register database |
| CPU | `IHdtCpu` = run control, GPR, system registers, MSR, memory, I/O | the protocol CPU; a generation creates it |
| Generation | `IHdtGeneration` from `HdtGenerationCatalog` | what differs between CPU families |
| Session | `IHdtSession`: `Run`, `Mode`, `Smm`, `Registers`, `Memory`, `Breakpoints`, `Pci`, `CacheArrays`, `Raw` | the only entry point for front ends |

### Batches, not round trips

The upper layers describe work as data: a JTAG queue or an HDT batch. The adapter executes the whole batch in one
USB transfer where it can. This keeps USB latency out of loops such as memory reads and keeps protocol logic
independent of the transport.

### Hardware knowledge stays low

Pin numbers and line polarity are known only to the adapter and its settings; upper layers say "assert" and
"release". The HDT core does not know JTAG, and the adapter does not know HDT.

### From IDCODE to generation

At connect time the session reads the JTAG IDCODE and finds the CPU record in the register database. The record
gives the frame width, the IR length and the family; the family picks the generation (`K7Generation` or
`K8Generation`). The session then measures the IR and the HDT register on the board and refuses to connect if they
do not match the record. A CPU found running is left running.

What differs between generations (how wide registers are reached, the step after a reset, the step by the trap
flag on K8, address widths, the order of cache array parts) is gathered in one `IHdtGeneration`. There is no
generic x86 abstraction: the debugger is built around HDT.

### Register database

Registers, fields, descriptions, cache-array layouts and frame widths live in a SQLite file. The database does not
know HDT; the session maps database entries to protocol operations by common register names. Register search ranks
matches by words in names and descriptions and works without a CPU.

### Memory map

HDT reaches memory with an explicit destination (DRAM or I/O) and cache type. By default the session works them out
page by page from the CPU's own state (MTRRs, IORRs, SMM, APIC, `TOP_MEM`), so reads and writes go where the CPU
itself would go. A cacheable read of the ROM or of devices hangs the CPU, so the map sends them over I/O uncached.
Software breakpoints are allowed only where the CPU reads its code from DRAM.

### Cores

On a dual-core K8 every operation takes a core selection, core 0 by default. DBREQ# reaches the whole package, so
all cores stop together and run together; a stop of one core halts the others. The GDB server shows cores as
threads.

### Adapter lease

The FT232H can be opened by one process at a time. OpenHDT processes take it in turn through a system-wide mutex
and wait up to 30 seconds before reporting `Busy`. A session holds the adapter until it is released explicitly, so
the MCP server, a Python script and the GDB server can share one board.

### Safety checks

Before each operation on a halted CPU the core reads the `DBRDY` line: if the CPU left debug mode on its own,
the operation fails with a clear error instead of returning garbage.

## Testing

- Unit and integration tests need no hardware. The scan chain is modelled by `TapChainModel`, the CPU by
  `FakeHdtCpu`, the FT232H by `FakeFtdiPort`.
- Every adapter passes the same `IJtagAdapter` contract tests.
