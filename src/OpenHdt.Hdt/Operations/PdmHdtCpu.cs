using System.Diagnostics;
using OpenHdt.Hdt.Errors;
using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Link;
using OpenHdt.Hdt.Pipeline;

namespace OpenHdt.Hdt.Operations;

/// <summary>
/// A CPU over the PDM commands of HDT, the selected cores of it, over <see cref="HdtBatch"/> and <see cref="IHdtLink"/>:
/// MSRs by halves, the high one in SRB 0x24C, and memory by dwords. K7 works so [H]; K8 is described so by HDT 9, whose
/// database gives every K8 no 64-bit MSR access and 32-bit memory commands [S]. The frame comes with the link. Address
/// translation, breakpoints and cache policy are layers above.
/// </summary>
public sealed class PdmHdtCpu : IHdtCpu
{
    private readonly HdtCpuOptions _options;

    public PdmHdtCpu(IHdtLink link, CoreSelection? cores = null, HdtCpuOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(link);
        Link = link;
        Cores = cores ?? CoreSelection.All;
        if (!link.Codec.CanAddress(Cores))
            throw new ArgumentException($"{Cores} is not addressable in a {link.Codec.Name}-bit frame", nameof(cores));

        _options = options ?? new HdtCpuOptions();
    }

    public IHdtLink Link { get; }

    public CoreSelection Cores { get; }

    public bool IsInHdt => Link.IsInHdt;

    // ---- run control

    /// <summary>
    /// Halts the CPU: DBREQ# until DBRDY rises, then released. DBREQ# goes out even when DBRDY is high: on a dual core K8
    /// one core may run while the other is in HDT, DBRDY is high then, and DBREQ# halts the running one too; on a halted
    /// package it did no harm (BH_E4/E9, 2026-11-28) [H].
    /// </summary>
    public async ValueTask HaltAsync(CancellationToken ct = default)
    {
        // the link is brought into a known state (a JTAG link resets the TAP) before DBREQ# [H]. Without it a halt after a
        // resume in the same session failed on the board while halts after opening the adapter worked (2026-11-15) [?]
        var request = NewBatch();
        request.Resync();
        request.DebugRequest(true);
        await Link.ExecuteAsync(request, ct);
        try
        {
            await WaitHaltedAsync(_options.HaltTimeout, "DBRDY did not rise after DBREQ#", ct);
        }
        finally
        {
            await ReleaseDebugRequestAsync();
        }

        await SetInHdtAsync(true, ct);
    }

    /// <summary>Reads DBRDY; a CPU that stopped by itself (a breakpoint) is taken into HDT.</summary>
    public async ValueTask<bool> IsHaltedAsync(CancellationToken ct = default)
    {
        bool halted = await ReadyAsync(ct);
        await SetInHdtAsync(halted, ct);

        return halted;
    }

    /// <summary>
    /// Lets the CPU run with a MISC code that does; <see cref="HdtResumeKind.Resume"/>
    /// is the one that is safe after debugger registers were written [H]. Returns false when DBRDY never fell: the CPU
    /// stopped again before it could be seen running, and stays in HDT.
    /// </summary>
    public async ValueTask<bool> ResumeAsync(HdtResumeKind kind = HdtResumeKind.Resume, CancellationToken ct = default)
    {
        var code = kind.ToMiscCode();
        await CheckReadyAsync(ct);

        // a running CPU leaves HDT: a JTAG link loads BYPASS into its IR after every resume [H]
        var batch = NewBatch();
        batch.Command(HdtCommandCode.Misc, (ulong)code, Cores, HdtAnswer.None);
        var ready = batch.ReadDebugReady();
        batch.Leave();
        await Link.ExecuteAsync(batch, ct);

        if (!ready.Level)
            return true;

        var clock = Stopwatch.StartNew();
        while (clock.Elapsed <= _options.ResumeConfirmTimeout)
        {
            if (!await ReadyAsync(ct))
                return true;
        }

        await SetInHdtAsync(true, ct);

        return false;
    }

    /// <summary>One instruction: SINGLE_STEP and a first look at DBRDY in one transfer, then polls until it rises.</summary>
    public async ValueTask StepAsync(CancellationToken ct = default)
    {
        await CheckReadyAsync(ct);

        var batch = NewBatch();
        batch.Command(HdtCommandCode.Misc, (ulong)HdtMiscCode.SingleStep, Cores, HdtAnswer.None);
        if (_options.StepSettleMicroseconds > 0)
            batch.Idle(TimeSpan.FromMicroseconds(_options.StepSettleMicroseconds));

        var ready = batch.ReadDebugReady();
        await Link.ExecuteAsync(batch, ct);

        if (ready.Level)
            return;

        var clock = Stopwatch.StartNew();
        while (!await ReadyAsync(ct))
        {
            if (clock.Elapsed > _options.StepTimeout)
            {
                await SetInHdtAsync(false, ct);

                throw new HdtException(HdtError.StepTimeout, "DBRDY did not rise after SINGLE_STEP");
            }
        }
    }

    /// <summary>
    /// A MISC code that keeps the CPU halted: <see cref="HdtMiscKind.FlushTlb"/> and <see cref="HdtMiscKind.Wbinvd"/>
    /// wait until ready.
    /// </summary>
    public async ValueTask MiscAsync(HdtMiscKind kind, CancellationToken ct = default)
    {
        var code = kind.ToMiscCode();
        await CheckReadyAsync(ct);

        var answer = kind is HdtMiscKind.Wbinvd or HdtMiscKind.FlushTlb ? HdtAnswer.WaitReady : HdtAnswer.Pipelined;
        var batch = NewBatch();
        batch.Command(HdtCommandCode.Misc, (ulong)code, Cores, answer);
        await Link.ExecuteAsync(batch, ct);
    }

    /// <summary>
    /// RESUME_RESET or RESUME_INIT with DBREQ# held: the CPU halts at the reset vector (CS F000, rIP FFF0) [H]. It was seen to halt at F000:7D58 too; MSRs and MTRRs keep their values.
    /// </summary>
    public async ValueTask ResetCpuAsync(HdtResetKind kind, CancellationToken ct = default)
    {
        var code = kind.ToMiscCode();
        await CheckReadyAsync(ct);

        var batch = NewBatch();
        batch.DebugRequest(true);
        batch.Command(HdtCommandCode.Misc, (ulong)code, Cores, HdtAnswer.None);
        batch.Leave();
        try
        {
            await Link.ExecuteAsync(batch, ct);
            await WaitHaltedAsync(_options.CpuResetTimeout, $"DBRDY did not rise after MISC {code}", ct);
        }
        finally
        {
            await ReleaseDebugRequestAsync();
        }

        await ResyncIntoHdtAsync(ct);
    }

    /// <summary>
    /// SYS_RST# for <see cref="HdtCpuOptions.BoardResetHold"/> with DBREQ# held, then DBRDY: the board starts again and
    /// the CPU halts at the reset vector, the only reset that proved reliable on the board [H]. The CPU may be running.
    /// </summary>
    public async ValueTask ResetBoardAsync(CancellationToken ct = default)
    {
        if (!Link.CanResetSystem)
            throw new NotSupportedException("the link has no system reset line");

        // the hold is a delay on the host, not idle clocks: 250 ms of TCK would fill transfers with nothing
        var assert = NewBatch();
        assert.Leave();
        assert.Resync();
        assert.DebugRequest(true);
        assert.SystemReset(true);
        try
        {
            try
            {
                await Link.ExecuteAsync(assert, ct);
                await Task.Delay(_options.BoardResetHold, ct);
            }
            finally
            {
                // released even on a cancel: the board must not stay in reset behind the caller's back
                var release = NewBatch();
                release.SystemReset(false);
                await Link.ExecuteAsync(release, CancellationToken.None);
            }

            await WaitHaltedAsync(_options.BoardResetTimeout, "DBRDY did not rise after the board reset", ct);
        }
        finally
        {
            await ReleaseDebugRequestAsync();
        }

        await ResyncIntoHdtAsync(ct);
    }

    // ---- registers

    /// <summary>A GPR by its HDT number.</summary>
    public async ValueTask<ulong> ReadGprByNumberAsync(uint number, CancellationToken ct = default)
    {
        await CheckReadyAsync(ct);

        return await ReadOneAsync(HdtCommandCode.ReadGpr, number, ct);
    }

    /// <inheritdoc cref="ReadGprByNumberAsync"/>
    public async ValueTask WriteGprByNumberAsync(uint number, ulong value, CancellationToken ct = default)
    {
        await CheckReadyAsync(ct);
        await WriteOneAsync(HdtCommandCode.WriteGpr, number, value, ct);
    }

    public async ValueTask<ulong> ReadSrbAsync(uint number, CancellationToken ct = default)
    {
        await CheckReadyAsync(ct);

        return await ReadOneAsync(HdtCommandCode.ReadSrb, number, ct);
    }

    public async ValueTask WriteSrbAsync(uint number, ulong value, CancellationToken ct = default)
    {
        await CheckReadyAsync(ct);
        await WriteOneAsync(HdtCommandCode.WriteSrb, number, value, ct);
    }

    /// <summary>64 bits: the low half by READ_MSR itself, the high half from SRB 0x24C, in one transfer.</summary>
    public async ValueTask<ulong> ReadMsrAsync(uint number, CancellationToken ct = default)
    {
        await CheckReadyAsync(ct);

        var batch = NewBatch();
        var low = Add(batch, HdtCommandCode.ReadMsr, number);
        var high = Add(batch, HdtCommandCode.ReadSrb, HdtSrb.MsrHigh);
        await Link.ExecuteAsync(batch, ct);

        return (high.Data & uint.MaxValue) << 32 | (low.Data & uint.MaxValue);
    }

    /// <summary>64 bits: the high half into SRB 0x24C first, then WRITE_MSR with the low half.</summary>
    public async ValueTask WriteMsrAsync(uint number, ulong value, CancellationToken ct = default)
    {
        await CheckReadyAsync(ct);

        // WRITE_MSR takes the high half from SRB 0x24C, so that goes first
        var batch = NewBatch();
        Add(batch, HdtCommandCode.LoadAddress, HdtSrb.MsrHigh);
        Add(batch, HdtCommandCode.WriteSrb, value >> 32);
        Add(batch, HdtCommandCode.LoadAddress, number);
        Add(batch, HdtCommandCode.WriteMsr, value & uint.MaxValue);
        await Link.ExecuteAsync(batch, ct);
    }

    // ---- memory, physical

    // PHYS_TYPE is whatever the SRB holds: the layers above set it

    /// <summary>
    /// Reads physical memory: aligned dwords after one LOAD_ADDRESS (the address advances by 4 [H]), as a block or one
    /// transfer each (<paramref name="access"/>); the bytes around them one by one, each after its own LOAD_ADDRESS.
    /// </summary>
    public async ValueTask<byte[]> ReadMemoryAsync(ulong address, int length, HdtMemoryAccess access = HdtMemoryAccess.Block,
        CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        await CheckReadyAsync(ct);

        return await ReadPhysicalAsync(address, length, access, ct);
    }

    /// <summary>
    /// Writes physical memory, split as <see cref="ReadMemoryAsync(ulong, int, HdtMemoryAccess, CancellationToken)"/>
    /// does. Whether the CPU sees the bytes or a stale line of its cache depends on the cache mode of PHYS_TYPE: the
    /// layers above decide.
    /// </summary>
    public async ValueTask WriteMemoryAsync(ulong address, ReadOnlyMemory<byte> data, HdtMemoryAccess access = HdtMemoryAccess.Block,
        CancellationToken ct = default)
    {
        await CheckReadyAsync(ct);
        await WritePhysicalAsync(address, data, access, ct);
    }

    // the public operations check DBRDY once per call, these do not: a block is several batches
    private async ValueTask<byte[]> ReadPhysicalAsync(ulong address, int length, HdtMemoryAccess access, CancellationToken ct)
    {
        var result = new byte[length];
        int done = 0;

        while (done < length)
        {
            ulong at = address + (ulong)done;
            var batch = NewBatch();

            if (at % 4 == 0 && length - done >= 4)
            {
                int dwords = Math.Min((length - done) / 4, DwordsPerBatch(access));
                Add(batch, HdtCommandCode.LoadAddress, at);
                var reads = Enumerable.Range(0, dwords).Select(_ => Add(batch, HdtCommandCode.Read, (ulong)HdtReadKind.Mem32)).ToArray();
                await Link.ExecuteAsync(batch, ct);

                foreach (var read in reads)
                {
                    BitConverter.TryWriteBytes(result.AsSpan(done, 4), (uint)read.Data);
                    done += 4;
                }
            }
            else
            {
                Add(batch, HdtCommandCode.LoadAddress, at);
                var read = Add(batch, HdtCommandCode.Read, (ulong)HdtReadKind.Mem8);
                await Link.ExecuteAsync(batch, ct);

                result[done++] = (byte)read.Data;
            }
        }

        return result;
    }

    private async ValueTask WritePhysicalAsync(ulong address, ReadOnlyMemory<byte> data, HdtMemoryAccess access, CancellationToken ct)
    {
        int done = 0;

        while (done < data.Length)
        {
            ulong at = address + (ulong)done;
            var batch = NewBatch();

            if (at % 4 == 0 && data.Length - done >= 4)
            {
                int dwords = Math.Min((data.Length - done) / 4, DwordsPerBatch(access));
                Add(batch, HdtCommandCode.LoadAddress, at);
                for (int i = 0; i < dwords; i++)
                    Add(batch, HdtCommandCode.WriteMem32, BitConverter.ToUInt32(data.Span.Slice(done + 4 * i, 4)));

                done += 4 * dwords;
            }
            else
            {
                Add(batch, HdtCommandCode.LoadAddress, at);
                Add(batch, HdtCommandCode.WriteMem8, data.Span[done]);
                done++;
            }

            await Link.ExecuteAsync(batch, ct);
        }
    }

    // ---- ports

    public async ValueTask<uint> ReadIoAsync(ushort port, HdtIoWidth width, CancellationToken ct = default)
    {
        var kind = width.ToReadKind();
        await CheckReadyAsync(ct);

        var batch = NewBatch();
        Add(batch, HdtCommandCode.LoadAddress, port);
        var read = Add(batch, HdtCommandCode.Read, (ulong)kind);
        await Link.ExecuteAsync(batch, ct);

        return (uint)(read.Data & Mask(width.Bytes()));
    }

    public async ValueTask WriteIoAsync(ushort port, HdtIoWidth width, uint value, CancellationToken ct = default)
    {
        var write = width.ToWriteCode();
        await CheckReadyAsync(ct);

        var batch = NewBatch();
        Add(batch, HdtCommandCode.LoadAddress, port);
        Add(batch, write, value & Mask(width.Bytes()));
        await Link.ExecuteAsync(batch, ct);
    }

    // ---- helpers

    private HdtBatch NewBatch() => new(Link.Codec);

    // a single dword per batch is followed only by the closing NOP, so a late answer is polled, not lost
    private int DwordsPerBatch(HdtMemoryAccess access) => access == HdtMemoryAccess.Single ? 1 : _options.MemoryDwordsPerBatch;

    private HdtCommand Add(HdtBatch batch, HdtCommandCode command, ulong value) => batch.Command(command, value, Cores);

    private async ValueTask<ulong> ReadOneAsync(HdtCommandCode command, ulong value, CancellationToken ct)
    {
        var batch = NewBatch();
        var read = Add(batch, command, value);
        await Link.ExecuteAsync(batch, ct);

        return read.Data;
    }

    // a write takes its target from LOAD_ADDRESS, not from its own operand
    private async ValueTask WriteOneAsync(HdtCommandCode command, ulong target, ulong value, CancellationToken ct)
    {
        var batch = NewBatch();
        Add(batch, HdtCommandCode.LoadAddress, target);
        Add(batch, command, value);
        await Link.ExecuteAsync(batch, ct);
    }

    // the state lives in the link; an Enter or Leave that changes nothing would only cost a transfer
    private async ValueTask SetInHdtAsync(bool inHdt, CancellationToken ct)
    {
        if (Link.IsInHdt == inHdt)
            return;

        var batch = NewBatch();
        if (inHdt)
            batch.Enter();
        else
            batch.Leave();

        await Link.ExecuteAsync(batch, ct);
    }

    private async ValueTask WaitHaltedAsync(TimeSpan timeout, string message, CancellationToken ct)
    {
        var clock = Stopwatch.StartNew();
        while (!await ReadyAsync(ct))
        {
            if (clock.Elapsed > timeout)
                throw new HdtException(HdtError.HaltTimeout, message);
        }
    }

    // released even on failure or a cancel: the line must never stay asserted behind the caller's back
    private async ValueTask ReleaseDebugRequestAsync()
    {
        var release = NewBatch();
        release.DebugRequest(false);
        await Link.ExecuteAsync(release, CancellationToken.None);
    }

    // after a reset the TAP is brought into a known state before HDT is entered again [H]
    private async ValueTask ResyncIntoHdtAsync(CancellationToken ct)
    {
        var batch = NewBatch();
        batch.Resync();
        if (!Link.IsInHdt)
            batch.Enter();

        await Link.ExecuteAsync(batch, ct);
    }

    // before an operation on a CPU taken for halted: a read of DBRDY of its own, since in one batch with the command the
    // command would already be on its way to a running CPU
    private async ValueTask CheckReadyAsync(CancellationToken ct)
    {
        if (!_options.CheckReady || !Link.IsInHdt)
            return;

        if (await ReadyAsync(ct))
            return;

        await SetInHdtAsync(false, ct);

        throw new HdtException(HdtError.LeftHdt, "the CPU left HDT by itself (reset, power); halt takes it again");
    }

    private async ValueTask<bool> ReadyAsync(CancellationToken ct)
    {
        var batch = NewBatch();
        var ready = batch.ReadDebugReady();
        await Link.ExecuteAsync(batch, ct);

        return ready.Level;
    }


    private static uint Mask(int bytes) => bytes == 4 ? uint.MaxValue : (1u << (8 * bytes)) - 1;
}
