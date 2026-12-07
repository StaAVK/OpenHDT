"""The debugged CPU for a script: Python names and types over the facade ScriptSession.

Exceptions of .NET come through as they are (HdtException, KeyNotFoundException ...); catch them by the .NET type:
``from OpenHdt.Hdt.Errors import HdtException``.

Registers, memory, MSRs, ports, PCI and cache arrays need a halted CPU: halt() first.
"""
from dataclasses import dataclass
from typing import Optional

from ._values import from_hex, to_bytes, to_hex


@dataclass(frozen=True)
class Address:
    """Where the CPU is: CS and the instruction pointer (64 bits in long mode); prints as CS:IP in hex."""
    cs: int
    ip: int

    def __str__(self):
        return f"{self.cs:04X}:{self.ip:08X}"


@dataclass(frozen=True)
class Stop:
    """Where the CPU stopped; was_running and left_hdt are those of a halt, kind that of the breakpoint hit and slot
    its slot (None for a software one), both None without a breakpoint. core is the core the breakpoint or the step
    stopped, at being its address; None when no core is known (a halt), at being that of core 0."""
    at: Address
    was_running: bool
    left_hdt: bool
    slot: Optional[int]
    kind: Optional[str] = None
    core: Optional[int] = None


@dataclass(frozen=True)
class Field:
    """A field of a cache array element: bits lo..hi, both included."""
    name: str
    lo: int
    hi: int
    access: str
    description: Optional[str]


@dataclass(frozen=True)
class Breakpoint:
    """A breakpoint in a debug register slot, or a software one (slot None). address is linear (in real mode
    segment*16 + offset), the port for io.
    equals and mask are None without a condition; reported counts the stops let out to the script, skipped those
    of a condition that did not hold (the CPU was let run again). core is the one core of a hardware breakpoint;
    None when it is on every core, as a software one always is."""
    slot: Optional[int]
    kind: str
    address: int
    length: int
    equals: Optional[int]
    mask: Optional[int]
    not_equal: bool
    reported: int
    skipped: int
    core: Optional[int] = None


@dataclass(frozen=True)
class CacheArray:
    """A diagnostic cache array of the database and the fields of its element. On K8 indexes of L2 follow the size
    the CPU reports, read on the first access to an L2 array; until then they are those of the field.
    can_keep_check_bits: the array has SP or SE, so cache_write(keep_check_bits=True) is allowed."""
    name: str
    array_id: int
    ways: int
    indexes: int
    banks: int
    data_bits: int
    can_keep_check_bits: bool
    data_fields: tuple


class Hdt:
    """One CPU. The adapter is taken by the first call and let go by release() or on leaving ``with``.

    core is a core number of a dual core K8 (core_count()); None is core 0. All cores stand or all run: halt and a
    stop of one core halt every core, resume lets every core go, step moves one core."""

    def __init__(self, script):
        self._s = script

    # ---- the adapter and the CPU

    def __enter__(self):
        return self

    def __exit__(self, *_):
        self.close()

    def close(self):
        """Ends the session and lets the adapter go; the object is not usable after it."""
        self._s.Dispose()

    def acquire(self):
        """Takes the adapter now rather than on the first call; waits up to 30 s for another process to let it go."""
        self._s.Acquire()

    def release(self):
        """Lets the adapter go for another process (the MCP server); the next call takes it again."""
        self._s.Release()

    @property
    def held(self) -> bool:
        """False before the first call and after release()."""
        return bool(self._s.IsHeld)

    @property
    def idcode(self) -> int:
        """The JTAG IDCODE of the CPU."""
        return int(self._s.Idcode)

    @property
    def generation(self) -> str:
        """The generation chosen by the IDCODE: K7 or K8."""
        return str(self._s.GenerationName)

    @property
    def cpu_name(self) -> Optional[str]:
        """The name of the CPU in the register database; None when the database does not know the IDCODE."""
        name = self._s.CpuName
        return None if name is None else str(name)

    # ---- run, mode, SMM

    def core_count(self) -> int:
        """The cores of the CPU: 1 on K7. Needs a halted CPU on K8: read from the northbridge; on a running one
        HdtException."""
        return int(self._s.CoreCount())

    def state(self) -> str:
        """running, halted or left_hdt."""
        return str(self._s.State())

    def halt(self) -> Stop:
        """Stops the CPU and tells where; was_running is False when it was halted already."""
        return _stop(self._s.Halt())

    def resume(self) -> None:
        """Lets the CPU run and returns at once. Stops of a condition that does not hold are let run on in the
        background; wait_stopped gives the first stop to report."""
        self._s.Resume()

    def step(self, count: int = 1, core: Optional[int] = None) -> None:
        """One instruction of one core count times (1..10000); the other cores stay halted. Breakpoints that would hold
        the step are off for it."""
        self._s.Step(count, core)

    def wait_stopped(self, timeout_ms: int = 1000) -> Optional[Stop]:
        """The stop of a running CPU within timeout_ms, at once when it is halted; None when it still runs."""
        return _stop(self._s.WaitStopped(timeout_ms))

    def reset_cpu(self, kind: str = "hardware") -> None:
        """hardware or init: not a real reset, the chipset and memory stay; MSRs stay on K7, start over on K8.
        On K8 one step follows the reset, so that the registers are the real ones at F000:FFF0. The breakpoints are
        forgotten."""
        self._s.ResetCpu(kind)

    def reset_board(self) -> None:
        """SYS_RST# with DBREQ# held: the whole board; on K8 one step follows, as in reset_cpu. The breakpoints are
        forgotten."""
        self._s.ResetBoard()

    def mode(self, core: Optional[int] = None) -> dict:
        """The mode of a halted core: mode (real, protected or long; compatibility mode is long with 16- or 32-bit
        code), code (16, 32 or 64), paging, pse, pae and smm."""
        m = self._s.Mode(core)
        return {"mode": str(m.Mode).lower(), "code": {"Bits16": 16, "Bits32": 32, "Bits64": 64}[str(m.Code)],
                "paging": bool(m.Paging), "pse": bool(m.Pse), "pae": bool(m.Pae), "smm": bool(m.Smm)}

    def enter_smm(self, core: Optional[int] = None, all_cores: bool = False):
        """Puts a core of the halted CPU into SMM, every core with all_cores."""
        self._s.EnterSmm(core, all_cores)

    def leave_smm(self, core: Optional[int] = None, all_cores: bool = False):
        """Takes a core out of SMM, every core with all_cores; the other cores are let go as by resume(), so the CPU runs
        afterwards. Refused, with nothing sent, when one is not in SMM."""
        self._s.LeaveSmm(core, all_cores)

    # ---- memory

    def read_memory(self, address: int, length: int, physical: bool = False, dest: Optional[str] = None,
                    cache: Optional[str] = None, core: Optional[int] = None) -> bytes:
        """Reads length bytes at a linear address (physical=True: a physical one). Without dest and cache by the memory
        map, page by page, where the CPU itself reads (MTRRs, IORRs, SMM, APIC, TOP_MEM). dest dram or io and cache (wb,
        uc, wc, cd, wt, wp, uc-) together make a PHYS_TYPE of your own; dram+wb sees what the CPU sees, its cache
        included, uc reads DRAM itself. A cacheable read of the firmware ROM or of devices hangs the CPU until a board
        reset."""
        data = (self._s.ReadPhysical(address, length, dest, cache, core) if physical
                else self._s.ReadLinear(address, length, dest, cache, core))
        return bytes(data)

    def write_memory(self, address: int, data, physical: bool = False, dest: Optional[str] = None,
                     cache: Optional[str] = None, core: Optional[int] = None):
        """Writes bytes (bytes, bytearray, memoryview or a list of ints 0..255) at a linear address (physical=True: a
        physical one); dest and cache as read_memory (a write with dram+uc- hangs the CPU). The TLB is not flushed: after writing page tables
        call flush_tlb()."""
        array = _net_bytes(to_bytes(data))
        if physical:
            self._s.WritePhysical(address, array, dest, cache, core)
        else:
            self._s.WriteLinear(address, array, dest, cache, core)

    def translate(self, address: int, core: Optional[int] = None) -> tuple:
        """(physical, page_size) of a linear address by the page tables of a core, read as the CPU sees them."""
        page = self._s.Translate(address, core)
        return int(page.Physical), int(page.PageSize)

    def flush_caches(self, core: Optional[int] = None):
        """WBINVD: writes back the caches of a core and empties them (not in cache-as-RAM early in POST)."""
        self._s.FlushCaches(core)

    def flush_tlb(self, core: Optional[int] = None):
        """Empties the TLBs of a core."""
        self._s.FlushTlb(core)

    # ---- breakpoints

    def set_breakpoint(self, address: int, kind: str = "execute", length: int = 1, equals: Optional[int] = None,
                       mask: Optional[int] = None, not_equal: bool = False, core: Optional[int] = None) -> Breakpoint:
        """A breakpoint in a free debug register: kind execute, write, access or io; length 1, 2 or 4. With equals
        the CPU stops only when value & mask equals it (differs from it with not_equal); mask is FFFFFFFF by
        default. kind software writes INT3 over the instruction while the CPU runs: no slot, no limit, only in RAM
        (ROM is refused), and only while this process holds the adapter. A hardware one goes to every core unless core
        names one; a software one is in memory, on every core, and takes no core."""
        if equals is None:
            if mask is not None or not_equal:
                raise ValueError("mask and not_equal need equals")

            return _breakpoint(self._s.SetBreakpoint(kind, address, length, core))

        return _breakpoint(self._s.SetConditionalBreakpoint(kind, address, length, equals,
                                                             0xFFFFFFFF if mask is None else mask, not_equal, core))

    def clear_breakpoint(self, kind: str, address: int) -> bool:
        """Clears the breakpoint of this kind at this address; False when there was none."""
        return bool(self._s.ClearBreakpoint(kind, address))

    def clear_breakpoints(self):
        """Clears every breakpoint."""
        self._s.ClearAllBreakpoints()

    def breakpoints(self) -> list:
        """Every Breakpoint set: the slots in use, then the software ones."""
        return [_breakpoint(b) for b in self._s.Breakpoints()]

    # ---- PCI

    def pci_read(self, bus: int, device: int, function: int, start: int = 0, length: int = 256) -> bytes:
        """Bytes start..start+length-1 of the PCI configuration space (0..FF) through CF8/CFC; by default the 256 bytes
        of the header, as lspci -xxx. CF8 is put back at the end."""
        return bytes(self._s.PciRead(bus, device, function, start, length))

    def pci_write(self, bus: int, device: int, function: int, start: int, data):
        """Writes bytes (as write_memory takes them) from start on, in aligned accesses of 4, 2 and 1 bytes; no other
        byte is touched. Nothing is refused: a bridge I/O window over CF8/CFC breaks the access until a board reset."""
        self._s.PciWrite(bus, device, function, start, _net_bytes(to_bytes(data)))

    # ---- cache arrays

    def cache_arrays(self) -> list:
        """The CacheArray descriptions of this CPU from the database; needs no halted CPU."""
        return [CacheArray(str(a.Name), int(a.ArrayId), int(a.Ways), int(a.Indexes), int(a.Banks), int(a.DataBits),
                           bool(a.CanKeepCheckBits), tuple(_field(f) for f in a.DataFields)) for a in self._s.CacheArrays()]

    def cache_read(self, array: str, way: int, index: int, bank: int = 0, core: Optional[int] = None) -> int:
        """One element of a cache array of a core by name, as data_bits bits; no bus cycle."""
        return from_hex(str(self._s.CacheRead(array, way, index, bank, core)))

    def cache_write(self, array: str, way: int, index: int, value: int, bank: int = 0, keep_check_bits: bool = False,
                    core: Optional[int] = None):
        """Writes one element; a wrong tag, state or parity can bring the CPU down. The CPU computes parity and ECC
        unless keep_check_bits: it sets SP and SE, whichever the array has."""
        self._s.CacheWrite(array, way, index, bank, to_hex(value), keep_check_bits, core)

    # ---- registers: by the HDT number (int) or by the name of the database (str)

    def read_gpr(self, register, core: Optional[int] = None) -> int:
        """A GPR by its HDT number or by name (rAX)."""
        if isinstance(register, str):
            return from_hex(str(self._s.ReadGprByName(register, core)))

        return int(self._s.ReadGprByNumber(register, core))

    def write_gpr(self, register, value: int, core: Optional[int] = None):
        """Writes a GPR by its HDT number or by name; by name the value may be narrower than the register."""
        if isinstance(register, str):
            self._s.WriteGprByName(register, to_hex(value), core)
        else:
            self._s.WriteGprByNumber(register, value, core)

    def read_srb(self, register, core: Optional[int] = None) -> int:
        """An SRB by its HDT number or by name (CS Sel)."""
        if isinstance(register, str):
            return from_hex(str(self._s.ReadSrbByName(register, core)))

        return int(self._s.ReadSrbByNumber(register, core))

    def write_srb(self, register, value: int, all_copies: bool = False, core: Optional[int] = None):
        """Writes an SRB by its HDT number or by name. all_copies, by name only, writes every copy of the SRB the
        database has, then its MISC (the debug registers and CR4 need it); an SRB without copies is written alone."""
        if isinstance(register, str):
            self._s.WriteSrbByName(register, to_hex(value), all_copies, core)
        elif all_copies:
            raise ValueError("all_copies: the copies are known by name only")
        else:
            self._s.WriteSrbByNumber(register, value, core)

    def read_msr(self, register, core: Optional[int] = None) -> int:
        """An MSR by number or by name (SYS_CFG)."""
        if isinstance(register, str):
            return from_hex(str(self._s.ReadMsrByName(register, core)))

        return int(self._s.ReadMsrByNumber(register, core))

    def write_msr(self, register, value: int, core: Optional[int] = None):
        """Writes an MSR by number or by name."""
        if isinstance(register, str):
            self._s.WriteMsrByName(register, to_hex(value), core)
        else:
            self._s.WriteMsrByNumber(register, value, core)

    def read_io(self, port: int, size: int = 1, core: Optional[int] = None) -> int:
        """An I/O port; size 1, 2 or 4 bytes."""
        return int(self._s.ReadIo(port, size, core))

    def write_io(self, port: int, value: int, size: int = 1, core: Optional[int] = None):
        """Writes an I/O port; size 1, 2 or 4 bytes. CF8..CFF are written as given: no PCI guard."""
        self._s.WriteIo(port, size, value, core)


def _net_bytes(data: bytes):
    from System import Array, Byte

    return Array[Byte](data)


def _address(a) -> Address:
    return Address(int(a.Cs), int(a.Ip))


def _stop(s) -> Optional[Stop]:
    if s is None:
        return None

    return Stop(_address(s.At), bool(s.WasRunning), bool(s.LeftHdt), None if s.Slot is None else int(s.Slot),
                None if s.Kind is None else str(s.Kind), None if s.Core is None else int(s.Core))


def _field(f) -> Field:
    return Field(str(f.Name), int(f.Lo), int(f.Hi), str(f.Access), None if f.Description is None else str(f.Description))


def _breakpoint(b) -> Breakpoint:
    has = bool(b.HasCondition)
    return Breakpoint(None if b.Slot is None else int(b.Slot), str(b.Kind), int(b.Address), int(b.Length), int(b.Value) if has else None,
                      int(b.Mask) if has else None, bool(b.NotEqual), int(b.Reported), int(b.Skipped),
                      None if b.Core is None else int(b.Core))
