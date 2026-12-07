# The HDT interface

HDT (Hardware Debug Tool) is the debug port of AMD processors. It is reached through the JTAG TAP of the CPU plus
two debug lines. This document describes the protocol as far as OpenHDT knows it. The facts come from observations
on real boards; the few not checked on a board are marked. AMD has not published a specification.

JTAG itself (TAP states, IR and DR scans) is IEEE 1149.1 and is not repeated here.

Marks: **[H]** checked on a board, **[S]** not checked on a board, **[?]** not established. A fact
without a mark is [H] on K7.

Boards checked: K7 Athlon XP Barton (IDCODE `006A0003`), K8 DH rev E6 (`402F2003`), dual-core K8 BH rev E4/E9
(`402B1003`).

## Overview

| | K7 | K8 rev A–D | K8 rev E |
|---|---|---|---|
| IR length | 5 bits | 5 bits [S] | 5 bits |
| HDT instruction | `0x06` | `0x06` | `0x06` |
| HDT data register (frame) | 38 bits | 74 bits [S] | 78 bits |
| Command field | 4 bits | 7 bits [S] | 7 bits |
| Operand and response data | 32 bits | 64 bits [S] | 64 bits |
| Core selection | none | none | mask of up to 4 cores |
| Physical address | 32 bits | [?] | above 4 GiB (33 bits checked) |

The frame width of every CPU is in the register database (`cpu.frame`); OpenHDT picks the codec from there. By
`IDCODE[23:20]` it is 74 bits below 2, 78 bits from 2 on [S]. The 80-bit frame of family 10h and later [S] has a
codec in OpenHDT but no board.

## Lines

| Line | Direction | Active | Meaning |
|---|---|---|---|
| `DBREQ#` | to CPU | low | request to enter HDT |
| `DBRDY` | from CPU | high | the CPU is in HDT |
| `TCK`, `TMS`, `TDI`, `TDO`, `TRST#` | | | JTAG |

The board is reset by its own `RESET` line (SYS_RST#), not by `CPU_RST#`: a reset through `CPU_RST#` hangs the CPU.
TCK is 10 MHz; at 15 MHz exchanges fail.

## Entering and leaving HDT

```
DBREQ#  ‾‾‾‾‾‾\______________/‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾
DBRDY   ______________/‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾\__________
IR      ----------------------| 0x06 |------------| 0x1F |---
DR HDT  ------------------------| commands |MISC|------------
CPU     running       | halted in HDT               | running
```

- **Enter:** hold `DBREQ#` until `DBRDY` rises (well under 1 ms), then release it. Load `0x06` into IR.
- **Leave:** a `MISC` code that lets the CPU go (`RESUME`, `RESUME_IP` …). `DBRDY` falls. Load BYPASS into IR.
- **On K7, loading `0x06` into IR alone takes a running CPU into HDT**, no `DBREQ#` needed. A K8 DH rev E6 does not
  do this.
- The CPU leaves HDT on its own on a board reset or a reset through port `CF9`. A command sent then reaches a
  running CPU. **Read `DBRDY` before every group of commands.**
- `DBRDY` high does not mean the CPU is alive: a hung CPU keeps `DBRDY` low and looks like a running one.
- On a dual-core K8, `DBREQ#` reaches the whole package and `DBRDY` means "at least one core is in HDT".

Other IR codes on K7: `0x02` IDCODE, `0x1F` BYPASS. **`0x03` hangs the board; `0x00` and `0x12` halt the CPU.**
OpenHDT loads nothing else.

## Frames

Bit 0 of a frame is shifted first. A response comes back in the **next** DR scan (see [Pipeline](#pipeline)).

### 38 bits (K7)

Command:

| Bits | Field | |
|---|---|---|
| 37:6 | `value` | operand, 32 bits |
| 5:2 | `cmd` | command code `0x0`–`0xF` |
| 1:0 | marker | `0b10`; a `NOP` frame is all zeros |

Response:

| Bits | Field | |
|---|---|---|
| 37:6 | data | 32 bits |
| 5:0 | status | `0x01` ready |

`frame = value << 6 | cmd << 2 | 0b10`. Bits 7:6 of the first byte are data: check readiness on `b0 & 0x3F`, not
the whole byte.

### 78 bits (K8 rev E)

Command:

| Bits | Field | |
|---|---|---|
| 77:14 | `value` | operand, 64 bits |
| 13:10 | core mask | `1 << core`; `0xF` for all cores |
| 9 | `atomic` | always 0; meaning unknown [?] |
| 8:2 | `cmd` | command code, 7 bits |
| 1:0 | marker | `0b10` |

Response:

| Bits | Field | |
|---|---|---|
| 77:14 | data | 64 bits |
| 13:10 | core | mask of the core that answered |
| 9:1 | status | `0x0A` in bits 9:0 is "not ready" [?] |
| 0 | ready | 1 ready |

A missing core (2 or 3 on a dual-core part) answers "ready" with data that is not its own: an absent core cannot be
told from the answer.

### 74 bits (K8 rev A–D) [S]

Like 78 bits without the core mask: `cmd[5:0]` in 7:2, `cmd[7]` in 8, 0 in 9, `value` in 73:10. Response: ready
in bit 0, data in 73:10. `cmd[6]` is not sent.

### 80 bits (family 10h and later) [S]

Bit 0 is 0, `valid` (1) in 1, `cmd` in 8:2, `atomic` in 9, core number 0–31 in 14:10, broadcast in 15, `value`
in 79:16. Response: ready in bit 0, data in 79:16.

## Pipeline

The response read in scan *n* belongs to the command sent in scan *n* − 1. After a command whose result is needed,
send `NOP`; its response carries the result. Repeat `NOP` until the response is ready.

```
scan     n              n + 1
in       READ_GPR 9     NOP
out      (previous)     rIP
```

- Reads and writes are ready in the first `NOP`. `MISC WBINVD` is not: the first answer is "busy" (`0x62` on K7).
- **A command sent before the previous one is ready is lost without an error.**
- The write commands answer with the written value.
- Leave at least 0.4 µs between DR scans at 10 MHz, or the CPU has no answer ready.

## Commands

| Code | Name | Operand | Response |
|---|---|---|---|
| `0x0` | `NOP` | 0 | result of the previous command |
| `0x1` | `LOAD_ADDRESS` | address, port or register number | echo |
| `0x2` | `READ_GPR` | GPR number | value |
| `0x3` | `WRITE_GPR` | value | value |
| `0x4` | `READ_SRB` | SRB number | value |
| `0x5` | `WRITE_SRB` | value | value |
| `0x6` | `READ_MSR` | MSR number | low 32 bits |
| `0x7` | `WRITE_MSR` | low 32 bits | value |
| `0x8`–`0xA` | `WRITE_MEM8/16/32` | data | value |
| `0xB`–`0xD` | `WRITE_IO8/16/32` | data | value |
| `0xE` | `READ` | subcode: memory 8/16/32 bits (0, 1, 2), port 8/16/32 bits (3, 4, 5) | value |
| `0xF` | `MISC` | action code | |

The target of a write, and of `READ`, is set by a preceding `LOAD_ADDRESS`:

```
READ_GPR n          ; read: the number is the operand
NOP                 ; -> value

LOAD_ADDRESS n      ; write: the number comes first
NOP
WRITE_GPR value
NOP
```

- **Block access:** after a 32-bit memory access the address goes up by 4, so a block needs one `LOAD_ADDRESS`.
- `0x11` (CPUID) does nothing on a K8 DH rev E6: the response repeats the previous data and
  says "ready".

### MISC

| Code | Name | Action | CPU runs after |
|---|---|---|---|
| 0 | `RESUME_IP` | run from the architectural `CS:rIP`, applying the written GPRs and segment and control registers | yes |
| 1 | `RESUME_RESET` | CPU reset (hardware reset microcode) | yes |
| 2 | `RESUME_INIT` | INIT-like reset | yes |
| 3 | `RESUME_SMI` | enter SMM | yes |
| 4 | `RESUME_RSM` | leave SMM | yes |
| 5 | `SINGLE_STEP` | one instruction | no |
| 6 | `RESUME` | run from the saved internal state; written registers are not applied | yes |
| 7 | `IC_BKPT_SETUP` | arms the debug registers | no |
| 8 | `FLUSH_TLB` | | no |
| 9 | `WBINVD` | write back and invalidate the caches; slow | no |
| 10 | `EXIT_WAIT` | nothing | no |

- **`RESUME_RSM` outside SMM loads garbage and breaks the board until power is removed.** The SMM flag is bit 2 of
  MSR `DebugStatus` (`C0011006`).
- `RESUME_SMI` early in POST, before the BIOS has an SMI handler, takes the CPU into SMM at address 0.
- `SINGLE_STEP` and `RESUME` ignore a written `CS:rIP`; only `RESUME_IP` jumps to it.
- To halt right after a reset or an SMI, assert `DBREQ#` right after the `MISC`. `RESUME_RESET` raises `DBRDY`
  after about 0.1 ms, `RESUME_INIT` after about 10 ms. Neither halts the CPU at the vector from every place: from
  some BIOS states the CPU runs on [?].
- `RESUME_RESET` and `RESUME_INIT` are not a board reset: the chipset and memory stay. On K7 the variable and fixed
  MTRRs and `TOP_MEM` survive (even a board reset), while `SYS_CFG`, `MTRRdefType` and others start over. On K8
  the MSRs start over.

## Registers

| Class | Commands | Contents |
|---|---|---|
| GPR | `READ_GPR`, `WRITE_GPR` | `rAX`…`rDI` (0–7), `rFLAGS` (8), `rIP` (9); on K8 `R8`–`R15` (`0xB`–`0x12`); FPU and SSE parts above |
| SRB | `READ_SRB`, `WRITE_SRB` | internal registers: copies of architectural registers, debug logic, the saved state area `Emem` (from `0x200`) |
| MSR | `READ_MSR`, `WRITE_MSR` | MSRs by their `RDMSR` number; no password needed |

Register numbers differ between generations; they are in the register database.

### Wider than the frame

- **MSR (K7 and K8):** `READ_MSR` gives the low 32 bits, the high 32 are then in SRB `0x24C`. To write, put the
  high half into `0x24C` first, then `WRITE_MSR` the low half. K8 does it the same way despite its 64-bit frame.
- **GPR on K8:** 64 bits in one command.
- **SRB on K8:** below `Emem` 64 bits in one command; in `Emem`, a pair of 32-bit cells `n` and `n + 4`.
- **GPR wider than 32 bits on K7** (SSE): not supported by OpenHDT.

### Copies

Some registers live in several places in the CPU. Writing one means writing every copy, in order, and sometimes a
`MISC` after it. Writing only the architectural copy has no effect: the CPU keeps using the old value from `Emem`
or from the instruction fetch unit.

| Register | Copies (K7 SRB) | Then |
|---|---|---|
| `CR4` | `Emem CR4` `0x230`, `CR4` `0x001` | `FLUSH_TLB` |
| `CR3` | `Emem CR3` `0x22C`, `BU_CR3` `0x10A` [S] | `FLUSH_TLB` |
| `DR0`–`DR3` | `Emem DRn` `0x350 + 4n`, `DRn` `0x002 + n`, `IC_DRn` `0x1B0 + n` | `IC_BKPT_SETUP` |
| `DR7` | `0x006` | `IC_BKPT_SETUP` |
| `DR6` | `Emem DR6` `0x248`, `DR6_MSTR` `0x18A` | |
| `CS` selector | `Emem CS Sel` `0x204`, `CS Sel` `0x0E1` | |
| `CS` base | `CS Base` `0x0A1`, `IC_CS_BASE` `0x1B4` | |

`RESUME_IP` jumps to a written `CS` only when all four `CS` selector and base copies are written. The register
database lists the copies of every generation; K8 numbers some of them differently (`Emem CR4` is `0x224`,
`Emem CR3` is `0x230`).

## Memory

Memory commands use physical addresses. Where they go is set by SRB `0x1C` (`PHYS_TYPE`):

| Bits | Field | |
|---|---|---|
| 9:7 | memory type | 0 UC, 1 WC, 2 —, 3 CD, 4 WT, 5 WP, 6 WB, 7 UC- [S] |
| 6 | DRAM | 1 — by the address map, DRAM where there is DRAM; 0 — the I/O side |

Measured on K8 DH rev E6 (the K7 matches where checked):

- Bit 6 = 0: the BIOS ROM and devices are read, DRAM reads `FF`, the shadow `F0000` gives the ROM.
- Types 0, 1 (`0x040`): reads and writes go to DRAM and **ignore the CPU caches**; a dirty line later overwrites
  what was written.
- Type 6, WB (`0x340`): **as the CPU sees it**: reads and writes go through the caches.
- Types 4, 5, and 2, 3 see the caches and write dirty lines back; 4 and 5 fill lines on a miss, 2 and 3 do not.
- **These hang the CPU until a board reset:** a cacheable read of the ROM or of devices (types 2, 3 on the I/O side,
  WB at `FFFFFFF0`); a write with type 7; any DRAM read before the memory controller is set up (early POST); a
  cacheable write above `TOP_MEM`.

So the type and bus must follow the CPU's own memory map (MTRRs, IORRs, `TOP_MEM`, SMM, APIC). This is what OpenHDT
does by default. While `SYS_CFG.MtrrFixDramModEn` is clear, the `RdDram`/`WrDram` bits of the fixed MTRRs read as 0;
set it for the read and restore `SYS_CFG`.

- K7 cannot address above 4 GiB: its frame carries 32 bits. K8 reaches DRAM above 4 GiB (`TOP_MEM2`).
- In cache-as-RAM early in POST, `WBINVD` throws away the BIOS stack.

## Breakpoints

- The debug registers `DR0`–`DR3`, `DR7` are written through their copies, then `IC_BKPT_SETUP`.
- `HDT_CFG.HDT_DBG` = 1 (MSR) sends `#DB` into HDT instead of the BIOS. Clearing it with breakpoints still armed lets
  `#DB` into a BIOS that does not expect it.
- With `HDT_DBG` = 1, `INT3` and `ICEBP` halt a K8 in HDT **before** they execute; `rIP` points at the instruction,
  and `DR6` does not tell the cause.
- A CPU reset clears `DR7`, `CR4.DE` and `HDT_CFG`: breakpoints must be set again.

## Stepping on K8

- **After a stop through `#DB`** (a breakpoint or `INT3`), `SINGLE_STEP` lets the CPU go instead of stepping. Step
  with the trap flag: set `rFLAGS.TF`, `RESUME_IP`, the CPU comes back after one instruction with `DR6.BS`, restore
  `TF`. After a stop by `DBREQ#`, `SINGLE_STEP` works.
- **After any reset** the CPU halts before its context is loaded: the first reads show the old context and
  garbage. One `SINGLE_STEP` executes nothing and brings it to `F000:FFF0`. A second `SINGLE_STEP` sets the BSP bit
  in `APIC_BASE` (DH rev E6); if the CPU leaves the vector by the trap flag or `RESUME_IP` instead, the bit stays
  clear and the BIOS parks the CPU.
- `SINGLE_STEP` on `mov ss` executes nothing (K7 and K8); the trap flag goes through.
- A core asleep in `HLT` does not move on a step.

## Dual-core K8

- One TAP; the core is the mask in the 78-bit frame. A broadcast (mask `0xF`) writes to every core and reads core 0.
- `RESUME` with the mask of one core runs only that core. While one core runs, the commands to it answer "not
  ready"; while core 0 runs, neither core answers.
- A breakpoint armed in one core stops only that core.
- `SINGLE_STEP` with a mask steps only that core.
- `RESUME_SMI` as a broadcast takes both cores into SMM; `RESUME_RSM` with a mask takes out only that core.
- The number of cores is `CmpCap` in the northbridge, bus 0, device 18h, function 3, offset `E8`, bits 13:12.

## Open questions

- Meaning of the `atomic` bit, of the status bits of the K8 response, and of the 74-bit frame on a board.
- `MISC` codes and block auto-increment on K8 beyond what is used above.
- Why the CPU reset does not halt at the vector from some BIOS states.
- Whether `PHYS_TYPE` bits 3:0 on K7 are physical address bits 35:32.
