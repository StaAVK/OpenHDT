using OpenHdt.Bits;
using OpenHdt.Hdt.Errors;
using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Link;
using OpenHdt.Hdt.Pipeline;
using OpenHdt.Jtag.Adapter;
using OpenHdt.Jtag.Queue;
using OpenHdt.Jtag.SideBand;

namespace OpenHdt.Hdt.Jtag.Link;

/// <summary>
/// Delivers HDT batches to one CPU over an adapter that shows one TAP: the adapter of a chain node, or the board adapter
/// when the chain has a single node. In HDT the CPU gets a frame in every DR scan,
/// a command or a zero one (NOP). A transfer starts with the IR scan that selects the HDT register and ends only after a
/// command that waits.
/// </summary>
public sealed class JtagHdtLink : IHdtLink
{
    /// <summary>
    /// The instruction that selects the HDT data register: the same on K7 and K8, both worked on the bench [H].
    /// </summary>
    public const uint HdtInstruction = 0x06;

    // the clock idle pauses are counted in when the adapter has not been told one; the bench runs at 10 MHz
    private const int DefaultClockHz = 10_000_000;

    private readonly JtagHdtNode _node;
    private readonly int _irBits;
    private readonly JtagHdtLinkOptions _options;
    private bool _inHdt;

    /// <param name="adapter">An adapter that shows one TAP: the CPU's.</param>
    /// <param name="irBits">IR length of the CPU's TAP: 5 on K7, 8 from K8 F/G on.</param>
    public JtagHdtLink(IJtagAdapter adapter, int irBits, JtagHdtNode node, JtagHdtLinkOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(adapter);
        ArgumentNullException.ThrowIfNull(node);
        // the HDT instruction is 3 bits wide; an IR longer than 32 bits could not be loaded from a uint
        ArgumentOutOfRangeException.ThrowIfLessThan(irBits, 3);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(irBits, 32);

        Adapter = adapter;
        _irBits = irBits;
        _node = node;
        _options = options ?? new JtagHdtLinkOptions();
    }

    public IJtagAdapter Adapter { get; }

    public IHdtFrameCodec Codec => _node.Codec;

    public bool IsInHdt => _inHdt;

    /// <summary>
    /// The adapter has SRST#: on the bench it is SYS_RST#, wired through a transistor to the RESET input of the board.
    /// </summary>
    public bool CanResetSystem => Adapter.Lines.Contains(StandardLines.Srst);

    public async ValueTask ExecuteAsync(HdtBatch batch, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(batch);
        if (batch.IsExecuted)
            throw new InvalidOperationException("the batch has already run");

        if (batch.Codec != Codec)
            throw new ArgumentException("the batch was made for another CPU", nameof(batch));

        try
        {
            RequireInHdt(batch.Items);
            if (!CanResetSystem && batch.Items.Any(i => i is HdtSystemReset))
                throw new NotSupportedException("the adapter has no SRST# line: the board cannot be reset");

            int start = 0;
            while (start < batch.Items.Count)
            {
                int end = SegmentEnd(batch.Items, start);
                await RunSegmentAsync(batch.Items, start, end, ct);
                start = end;
            }
        }
        finally
        {
            batch.MarkExecuted();
        }
    }

    // every command must go to the CPU while it is in HDT at its place in the batch; checked before anything is sent
    private void RequireInHdt(IReadOnlyList<IHdtBatchItem> items)
    {
        bool inHdt = _inHdt;
        foreach (var item in items)
        {
            switch (item)
            {
                case HdtEnter:
                    inHdt = true;
                    break;
                case HdtLeave:
                    inHdt = false;
                    break;
                case HdtCommand command when !inHdt:
                    throw new HdtException(HdtError.NotInHdt, $"{command}: the CPU is not in HDT mode");
            }
        }
    }

    // a segment is one transfer: it ends after a command that waits, the polls of which need transfers of their own
    private static int SegmentEnd(IReadOnlyList<IHdtBatchItem> items, int start)
    {
        for (int i = start; i < items.Count; i++)
        {
            if (items[i] is HdtCommand { Answer: HdtAnswer.WaitReady })
                return i + 1;
        }

        return items.Count;
    }

    private async ValueTask RunSegmentAsync(IReadOnlyList<IHdtBatchItem> items, int start, int end, CancellationToken ct)
    {
        // Enter and Leave count from their place on and are kept once the transfer has run
        bool inHdt = _inHdt;
        var queue = new JtagQueue();
        var scans = new ScanState();

        // IR 0x06 at the start of every transfer with commands
        if (items.Skip(start).Take(end - start).Any(i => i is HdtCommand))
            QueueSelect(queue, inHdt, scans);

        // the answer of a command comes in the next DR scan: the next command's, or a NOP
        var answers = new List<(HdtCommand Command, ScanCommand Scan, bool ByNop)>();
        var reads = new List<(HdtReadDebugReady Read, ReadLineCommand Command)>();
        HdtCommand? waiting = null;

        // a NOP brings the answer still owed before the CPU leaves HDT or the TAP is reset
        void Flush()
        {
            if (waiting is null)
                return;

            answers.Add((waiting, QueueScan(queue, inHdt, null, scans), true));
            waiting = null;
        }

        for (int i = start; i < end; i++)
        {
            switch (items[i])
            {
                case HdtCommand command:
                {
                    var scan = QueueScan(queue, inHdt, command, scans);
                    if (waiting is not null)
                        answers.Add((waiting, scan, false));

                    waiting = command.Answer == HdtAnswer.None ? null : command;
                    break;
                }
                case HdtReadDebugReady read:
                    reads.Add((read, queue.ReadLine(_node.DebugReady)));
                    break;
                case HdtDebugRequest request:
                    queue.SetLine(_node.DebugRequest, request.Asserted);
                    break;
                case HdtSystemReset reset:
                    queue.SetLine(StandardLines.Srst, reset.Asserted);
                    break;
                case HdtIdle idle:
                    queue.Idle(Clocks(idle.Duration));
                    break;
                case HdtEnter:
                    if (!inHdt)
                    {
                        inHdt = true;
                        scans.Selected = false;
                    }

                    break;
                case HdtLeave:
                    if (inHdt)
                    {
                        Flush();
                        inHdt = false;
                        // a running CPU is left with BYPASS in its IR after every resume [H]
                        QueueSelect(queue, inHdt, scans);
                    }

                    break;
                case HdtResync:
                    Flush();
                    queue.ResetTap();
                    scans.Selected = false;
                    break;
                default:
                    // a new item type must be handled here, not silently left out of the transfer
                    throw new NotSupportedException($"unknown batch item {items[i].GetType().Name}");
            }
        }

        Flush();

        if (queue.Commands.Count > 0)
            await Adapter.ExecuteAsync(queue, ct);

        _inHdt = inHdt;

        foreach (var (read, command) in reads)
            read.SetLevel(command.Level);

        foreach (var (command, scan, byNop) in answers)
        {
            var response = Codec.Unpack(scan.Tdo);
            if (response.Ready)
            {
                command.SetResponse(response);
            }
            else if (command.Answer == HdtAnswer.WaitReady || byNop)
            {
                // only NOP followed the command: nothing was lost, the answer is simply late (a read over the I/O bus
                // is not ready at the first NOP on the board [H])
                await PollAsync(command, ct);
            }
            else
            {
                // the CPU lost every command sent after this one: nothing is sent again
                throw new HdtException(HdtError.NotReady,
                    $"{command}: the answer is not ready (status 0x{response.Status:X}); the commands after it may be lost");
            }
        }
    }

    private async ValueTask PollAsync(HdtCommand command, CancellationToken ct)
    {
        HdtResponse response = default;
        for (int poll = 0; poll < _options.ReadyPolls; poll++)
        {
            if (!_inHdt)
                throw new HdtException(HdtError.NotReady, $"{command}: the CPU left HDT before its answer was ready");

            var queue = new JtagQueue();
            var scans = new ScanState();
            QueueSelect(queue, _inHdt, scans);
            var scan = QueueScan(queue, _inHdt, null, scans);
            await Adapter.ExecuteAsync(queue, ct);

            response = Codec.Unpack(scan.Tdo);
            if (response.Ready)
            {
                command.SetResponse(response);

                return;
            }
        }

        throw new HdtException(HdtError.NotReady,
            $"{command}: not ready after {_options.ReadyPolls} polls (status 0x{response.Status:X})");
    }

    // IR 0x06 in HDT, BYPASS out of it
    private void QueueSelect(JtagQueue queue, bool inHdt, ScanState scans)
    {
        var instruction = inHdt ? BitString.FromUInt128(HdtInstruction, _irBits) : BitString.AllOnes(_irBits);
        queue.ScanIr(instruction);
        scans.Selected = true;
    }

    // one DR scan: the frame of the command, or a zero frame (NOP)
    private ScanCommand QueueScan(JtagQueue queue, bool inHdt, HdtCommand? command, ScanState scans)
    {
        // after Enter or a TAP reset the HDT register must be selected again
        if (!scans.Selected)
            QueueSelect(queue, inHdt, scans);

        if (!scans.FirstDrScan && _options.ScanGapClocks > 0)
            queue.Idle(_options.ScanGapClocks);

        scans.FirstDrScan = false;

        var frame = command is not null
            ? Codec.Pack((byte)command.Command, command.Value, command.Cores)
            : BitString.AllZeros(Codec.Bits);

        return queue.ScanDr(frame, readTdo: true);
    }

    private int Clocks(TimeSpan duration)
    {
        long hz = Adapter.ClockHz > 0 ? Adapter.ClockHz : DefaultClockHz;

        // rounded up in whole ticks, so a pause is never shorter than asked
        return checked((int)((duration.Ticks * hz + TimeSpan.TicksPerSecond - 1) / TimeSpan.TicksPerSecond));
    }

    // what the transfer being built has done so far
    private sealed class ScanState
    {
        /// <summary>The IR matches the HDT state; false at the start, after Enter and after a TAP reset.</summary>
        public bool Selected { get; set; }

        public bool FirstDrScan { get; set; } = true;
    }
}
