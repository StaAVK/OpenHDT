namespace OpenHdt.Session.Memory;

/// <summary>
/// Bits 9:7 of PHYS_TYPE (SRB 0x1C): how an access of the debugger treats the CPU cache. The values are the encoding of
/// x86 memory types (MTRR, PAT; "Memory Type Descriptor" in HDT 7), 2 is none of them. On a K8 DH_E6 over DRAM
/// (2026-11-24) [H]: UC and WC do not see the CPU cache at all, a write leaves a stale line behind; WT and WP see it,
/// write a dirty line back and keep it, fill a line on a read miss, and a write takes the line out; CD sees it, writes a
/// dirty line back and takes it out; WB is what the CPU itself sees, a write goes into the cache.
/// Some values hang the CPU until a board reset, on the same K8: CD to I/O on a read, UC- to DRAM on a write, and a
/// cacheable read of the ROM, as no line is filled from ROM or devices; for them UC.
/// </summary>
public enum HdtCacheMode
{
    Uc = 0,
    Wc = 1,
    Cd = 3,
    Wt = 4,
    Wp = 5,
    Wb = 6,
    UcMinus = 7,
}
