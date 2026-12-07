# openhdt (Python package)

Debug scripts for K7 and K8 in Python. The package is a thin layer over the .NET facade `src/OpenHdt.Python`
(`ScriptSession`), loaded through pythonnet: Python names and types (`int`, `bytes`, dataclasses) over the same
session the MCP and GDB servers use.

## Installation

    dotnet build src/OpenHdt.Python -c Release
    python -m pip install -e python[dev]

The package loads the assemblies from `src/OpenHdt.Python/bin/Release/net10.0`, or from `OPENHDT_BIN` if it is set.

## Example

```python
import openhdt

with openhdt.open() as hdt:
    hdt.halt()                                  # Stop(at=Address(cs, ip), was_running, left_hdt, slot)
    hdt.read_gpr("rIP")                         # int; by database name (str) or by HDT number (int)
    hdt.write_gpr("rAX", 0xBEEF)                # a value narrower than the register is zero-extended
    hdt.write_srb("SR DR7", 0x400, all_copies=True)  # every copy of the register from the database, then MISC
    hdt.read_msr("SYS_CFG")
    hdt.read_memory(0x1000, 16)                 # bytes, by the memory map; physical=True, dest="io", cache="uc"
    hdt.release()                               # the adapter goes to the MCP server
```

## Session and adapter

`openhdt.open(database=None)` returns an `Hdt`: the CPU of the bench, recognized by its IDCODE. The register database
is the path given, otherwise `OPENHDT_DB`, otherwise the `registers.db` the build puts next to the assemblies; the
adapter comes from `openhdt.json` next to them. Nothing is opened until the first call.

The first call takes the adapter; `release()` gives it back, and the next call takes it again. `acquire()` takes it at
once; the `held` property tells whether the script holds it. Leaving the `with` block (or `close()`) ends the session.

Only one OpenHDT process opens the adapter at a time. If the MCP server holds it (for example for Claude Code), call
its `release_adapter` tool first: otherwise the first call waits 30 s and fails with "adapter busy".

## The CPU

- `idcode`, `generation` (`"K7"` or `"K8"`), `cpu_name` (the name in the register database, `None` if it is not
  there): properties.
- `state()`: `"running"`, `"halted"` or `"left_hdt"`.
- `core_count()`: 1 on K7; on K8 it is read from the northbridge and needs a halted CPU.
- `mode(core=None)`: a dict with `mode` (`real`, `protected`, `long`), `code` (16, 32, 64), `paging`, `pse`, `pae`,
  `smm`.

Registers, memory, MSRs, ports, PCI and cache arrays need a halted CPU: call `halt()` first.

## Run control

- `halt()` stops the CPU and returns a `Stop`: `at` (an `Address`, printed as `CS:IP`), `was_running`, `left_hdt`.
- `resume()` lets the CPU run and returns at once; `wait_stopped(timeout_ms=1000)` returns the `Stop` of a breakpoint,
  reset or exception, or `None` if the CPU still runs. Then `Stop.kind`, `slot` and `core` name the breakpoint.
- `step(count=1, core=None)` executes instructions on one core; the other cores stay halted.
- `reset_cpu(kind="hardware")` (or `"init"`) is not a real reset: the chipset and memory stay; MSRs stay on K7 and
  start over on K8. `reset_board()` resets the whole board through SYS_RST#. After either one the CPU is halted at
  `F000:FFF0` and every breakpoint is forgotten.
- `enter_smm(core=None, all_cores=False)` puts the CPU into SMM and halts it; `leave_smm(...)` takes it out, and the
  CPU runs afterwards.

## Registers and ports

Registers are named as in the register database (`"rAX"`, `"CS Sel"`, `"SYS_CFG"`) or given by number: the HDT number
for GPRs and SRBs, the MSR number for MSRs.

| Read | Write | |
|---|---|---|
| `read_gpr(reg)` | `write_gpr(reg, value)` | general registers; by name the value may be narrower than the register |
| `read_srb(reg)` | `write_srb(reg, value, all_copies=False)` | special registers; `all_copies` (by name only) writes every copy the database has, then `MISC`: the debug registers and CR4 need it |
| `read_msr(reg)` | `write_msr(reg, value)` | MSRs, 64 bits |
| `read_io(port, size=1)` | `write_io(port, value, size=1)` | I/O ports, 1, 2 or 4 bytes; CF8..CFF are written as given |

## Memory

- `read_memory(address, length, physical=False, dest=None, cache=None)` returns `bytes`.
- `write_memory(address, data, ...)` takes `bytes`, `bytearray`, `memoryview` or a list of ints 0..255. The TLB is not
  flushed: after writing page tables call `flush_tlb()`.
- `translate(address)` returns `(physical, page_size)` by the page tables.
- `flush_caches()` is WBINVD: DRAM then holds what the CPU wrote.

Addresses are linear by default (in real mode `segment*16 + offset`); `physical=True` takes a physical address.

### Where memory is read from

By default memory goes by the memory map, page by page, from where the CPU itself reads (MTRRs, IORRs, SMM, APIC,
`TOP_MEM`): DRAM write-back together with the caches, ROM and devices over I/O uncached. While the MTRRs are off early
in POST, everything goes over I/O.

`dest` and `cache` override the map for the whole range and are given together (one without the other is an error):

- `dest="dram"`, `cache="wb"`: what the CPU sees, its cache included;
- `dest="dram"`, `cache="uc"`: DRAM itself, past the caches;
- `dest="io"`: the I/O side, the ROM under the `F0000` shadow and devices.

`cache` is one of `wb`, `uc`, `wc`, `cd`, `wt`, `wp`, `uc-`. Some combinations hang the CPU until a board reset (K8,
2026-11-24): a cacheable read (`wb`, `wt`, `wp`) of ROM or devices, so read them with `cache="uc"`, or `dest="io"`
with `cache="cd"`; a write with `cache="uc-"`. `flush_caches()` in the cache-as-RAM of early POST throws the BIOS
stack away.

## Breakpoints

`set_breakpoint(address, kind="execute", length=1, equals=None, mask=None, not_equal=False, core=None)` returns a
`Breakpoint`.

- `kind` is `execute`, `write`, `access` or `io`, in one of four debug registers; `length` is 1, 2 or 4.
- With `equals` the CPU stops only when `value & mask` equals it (differs from it with `not_equal`); `mask` is
  `FFFFFFFF` by default.
- `kind="software"` writes INT3 over the instruction: any number of them, in RAM only, and only while this script
  holds the adapter.
- A hardware breakpoint goes to every core unless `core` names one.

`breakpoints()` lists them with the counts of stops reported and skipped; `clear_breakpoint(kind, address)` and
`clear_breakpoints()` remove them.

## PCI

`pci_read(bus, device, function, start=0, length=256)` returns configuration space bytes through CF8/CFC, by default
the whole header as `lspci -xxx` shows it. `pci_write(bus, device, function, start, data)` writes in aligned accesses
and touches no other byte. Nothing is refused: an I/O window of a bridge over CF8/CFC breaks the access until a board
reset.

## Cache arrays

`cache_arrays()` describes the diagnostic arrays of this CPU (a `CacheArray` each: ways, indexes, banks, fields); it
needs no halted CPU. `cache_read(array, way, index, bank=0)` returns one element as an `int`, without a bus cycle.
`cache_write(array, way, index, value, bank=0, keep_check_bits=False)` writes one; a wrong tag, state or parity can
bring the CPU down.

## Dual-core K8

Methods on registers, memory, ports, cache arrays, SMM and `step` take `core`; `None` is core 0. All cores stand or
all run: `halt()` and a stop of one core halt every core, `resume()` lets every core go.

## Values and errors

Values are `int` of any width, memory is `bytes`. Errors are .NET exceptions as they are:

```python
from OpenHdt.Hdt.Errors import HdtException
```

## Examples

`python/examples`:

- `reset_board_and_halt.py`: a board reset; the CPU stays halted at the reset vector `F000:FFF0`;
- `vga_screenshot.py`: the VGA text screen of the board saved as PNG;
- `vga_xyz.py`: big letters drawn over the VGA text screen, `--restore` puts the old screen back.

From the root of the repository: `$env:PYTHONPATH='python'; python python/examples/reset_board_and_halt.py`.

## Tests

    python -m pytest python/tests          # without .NET: value conversion
