# openhdt-gdb (GDB server)

A GDB Remote Serial Protocol server over an OpenHDT session: GDB, IDA Pro ("Remote GDB debugger") and Ghidra (through
`gdb`) connect to the CPU on the bench over TCP. One client at a time; while it is connected the server holds the
adapter, and MCP and Python wait.

## Running

    dotnet build src/OpenHdt.Gdb -c Release
    src/OpenHdt.Gdb/bin/Release/net10.0/openhdt-gdb.exe [--listen host:port] [--pc-mode linear|raw] [--arch auto|i386|x86-64] [--trace]

- `--listen`: address and port, `127.0.0.1:3333` by default (this machine only).
- `--pc-mode`: what `eip` means to the client (below), `linear` by default.
- `--arch`: the target description (below, "Target description"), `auto` by default.
- `--trace`: every packet to stderr.

The register database and `openhdt.json` are next to the server; `OPENHDT_DB` and `OPENHDT_Adapter__*` override them.
If the port is taken (a second server), the server prints a message and exits with code 1.

## GDB

    (gdb) target remote 127.0.0.1:3333

The CPU stops on connection. `detach` removes GDB's breakpoints and lets the CPU run; `kill` leaves it stopped. The
target description is `i386` or `x86-64` (below); the FPU is "unavailable"; both also have `cr0`, `cs_base`,
`cs_limit`, `cs_attr` (read-only).

- `break`: a software breakpoint (`INT3` in memory while the CPU runs; any number of them), in RAM only: on ROM it is
  an error, use `hbreak` there.
- `hbreak`, `watch`, `awatch`: the debug registers, four for all kinds together; the server does not set `rwatch`
  (x86 cannot catch reads alone): GDB replaces it with `awatch` and drops the writes itself.
- Memory and breakpoint addresses are linear.

## Target description

The description is chosen on connection and kept until it ends: GDB reads `target.xml` only on connection.

- `i386`: `eax` … `edi`, `eip`, `eflags`, selectors; on K8 the low 32 bits. The architecture in `target.xml` is
  `i8086`: only under it does `set architecture` switch the disassembler between 16 and 32 bits both ways. Without
  `hook-stop` (below, "Real mode") GDB disassembles all code as 16-bit.
- `x86-64` (K8 only): `rax` … `r15`, `rip` 64 bits each, `eflags`, selectors, `fs_base`, `gs_base` (read-only).
  GDB disassembles all code as 64-bit and refuses `set architecture` under this description; the `hook-stop` from
  "Real mode" does nothing here.
- `--arch auto` (default): K7 gets `i386`; K8 gets `x86-64` if core 0 is in long mode on connection (`EFER.LMA`),
  otherwise `i386`. The choice is in the server log (`target x86-64`). With `--arch x86-64` on K7 the server closes
  the connection and does not touch the CPU.

`monitor arch` shows the chosen description and the current mode of the current thread's core. If the mode has changed
(the OS went into long mode, `monitor reset` brought back real mode), reconnect: `kill`, then `target remote …`. It
must be `kill`: `disconnect` and `detach` let the CPU go, and the new connection would stop it somewhere else.

From the BIOS to the Linux kernel: the server with `--arch i386` (or `auto` from real mode), `hbreak` at the entry to
long mode (or a `^C` stop in the kernel); then `kill`, restart the server with `--arch auto` (or `x86-64`),
`target remote`.

Under `x86-64`:

- breakpoint addresses are 64-bit (`hbreak *0xffffffffb2400083`), canonical on K8;
- an 8-byte `watch` (`long`, a pointer) takes two 4-byte watchpoints, two debug registers of four; the address must be
  a multiple of 8, otherwise it is an error;
- `rip` is written in 64-bit code if the address is canonical; outside it, no wider than 32 bits;
- GDB from WinLibs takes the Windows ABI, where `long` is 4 bytes: `set osabi none` before `target remote` (or
  `long long` in expressions);
- `gs_base` is the base in effect now: if the CPU is stopped in user mode, the Linux kernel's per-CPU base is in
  `KERNEL_GS_BASE` (`monitor msr C0000102`).

## Two cores

A core is a GDB thread: core 0 is thread 1, core 1 is thread 2 (`info threads`: `Thread 2 (core 1)`). `thread 2`
gives the registers, memory (through this core's page tables), `monitor msr` and `monitor pc` of core 1. All cores
stand or all run:

- `continue` lets both cores go; a stop of either stops both, and GDB switches to the stopped thread ("Switching to
  Thread 2"); if both hit at once, the first is named;
- `stepi` steps the current thread's core while the other stands (like `set scheduler-locking step`, even without
  it);
- breakpoints (`break`, `hbreak`, `watch`) go to every core; GDB checks `break … thread 2` itself after the stop;
- `^C` and `halt` keep the current thread, `monitor reset` switches to thread 1.

On K7 and single-core K8 there is one thread, `1`.

## Real mode

GDB does not know segments. In `linear` mode the server reports `eip` = `CS` base + `rIP` (the real base from the
hidden part of `CS`: after reset at `F000:FFF0` it is `FFFFFFF0`), so `x/i $pc`, `break *0xFE858` and `stepi` work in
real mode too. A write of `eip` is translated back; an address below the `CS` base or past its limit is an error
(changing `CS` is not supported). The stack: `x/8xh $ss*16+$esp`.

The code size for the disassembler follows the `D` bit of the `CS` attributes (bit 10 of `cs_attr`). Under the `i386`
description this is required (otherwise all code is disassembled as 16-bit): in `~/.gdbinit` or in a file for `-x`:

```gdb
define hook-stop
  if $_isvoid($rax)
    if ($cs_attr & 0x400) == 0
      set architecture i8086
    else
      set architecture i386
    end
  end
end
define target hookpost-remote
  hook-stop
end
```

`hook-stop` runs at every stop, `hookpost-remote` right after `target remote`. After `monitor reset` disassembly is
corrected at the next stop (`stepi`) or by running `hook-stop` by hand. Without the hook, in 32-bit code use
`set architecture i386`. Under `x86-64` the hook does nothing (`$rax` exists only there): GDB refuses
`set architecture` there, and without the check every stop would give an error; one `.gdbinit` serves both
descriptions.

Memory in `memtype auto` (default) follows the session's memory map: page by page, from where the CPU itself reads
(MTRRs, IORRs, SMM, APIC, `TOP_MEM`). DRAM goes write-back (WB), ROM and devices over I/O uncached. While the MTRRs are
off (early POST, right after reset), all memory goes over I/O: ROM reads fine, DRAM reads as `FF`, but the CPU does not
hang. GDB itself reads memory at `$pc` on connection and at every stop; from the reset vector you can go on without
switching anything: `monitor reset`.

A software breakpoint (`break`) is set only where, by the map, the CPU reads code from DRAM. In `F0000–FFFFF` while a
fixed MTRR sends CPU reads to ROM (`RdDram = 0`), above `TOP_MEM`, and while the MTRRs are off it is refused ("Cannot
insert breakpoint"); use `hbreak` there. If the map has changed by the time of a run (the BIOS switched the shadow),
the run is not made.

IDA computes the address from `CS:IP` itself if that is enabled in its debugger settings: then run the server with
`--pc-mode raw` (or `monitor pc raw`), otherwise the base is added twice.

## `monitor` commands

| Command | What it does |
|---|---|
| `monitor help` | the list |
| `monitor arch` | this connection's target description and the core's mode now; if they differ, advises `kill` and `target remote` |
| `monitor reset` | board reset, CPU at the reset vector; then `flushregs` |
| `monitor memtype [auto\|wb\|uc\|io]` | memory access: `auto` by the memory map (MTRRs, IORRs, SMM, APIC, `TOP_MEM`); `wb`, `uc`, `io` one value for everything: DRAM + WB, DRAM + UC, I/O + UC |
| `monitor msr <hex> [<hex>]` | read an MSR, or write it and read it back |
| `monitor pc [linear\|raw]` | the `eip` mode and `CS:EIP`, base, limit, `D`, `L` as the CPU has them; after a change, `flushregs` |
