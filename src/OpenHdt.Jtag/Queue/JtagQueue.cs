using OpenHdt.Bits;
using OpenHdt.Jtag.SideBand;
using OpenHdt.Jtag.Tap;

namespace OpenHdt.Jtag.Queue;

/// <summary>
/// Commands for an adapter, collected first and executed together by <c>IJtagAdapter.ExecuteAsync</c>. The adapter
/// decides how to split them into transfers; a whole queue in one USB transfer is what makes batches of scans fast.
/// Arguments are checked here, when a command is queued; what depends on the adapter (which lines it has, the TAP state
/// at execution time) is checked by the adapter.
/// </summary>
public sealed class JtagQueue
{
    private readonly List<JtagCommand> _commands = [];

    public IReadOnlyList<JtagCommand> Commands => _commands;

    /// <summary>True after <see cref="MarkExecuted"/>; no more commands can be added until <see cref="Clear"/>.</summary>
    public bool IsExecuted { get; private set; }

    public ScanCommand ScanIr(BitString tdi, bool readTdo = false, TapState end = TapState.RunTestIdle) =>
        Scan(ScanRegister.Ir, tdi, readTdo, end);

    public ScanCommand ScanDr(BitString tdi, bool readTdo = false, TapState end = TapState.RunTestIdle) =>
        Scan(ScanRegister.Dr, tdi, readTdo, end);

    /// <summary>Moves to a stable state (<see cref="TapStateExtensions.IsStable"/>).</summary>
    public void MoveTo(TapState state)
    {
        RequireStable(state, nameof(state));
        Add(new MoveCommand(state));
    }

    public void ResetTap() => Add(new ResetTapCommand());

    public void Idle(int clocks)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(clocks);
        Add(new IdleCommand(clocks));
    }

    public void SetLine(LineId line, bool asserted)
    {
        if (line.Direction != LineDirection.Output)
            throw new ArgumentException($"{line} is an input and cannot be driven", nameof(line));
        Add(new SetLineCommand(line, asserted));
    }

    public ReadLineCommand ReadLine(LineId line)
    {
        var command = new ReadLineCommand(line);
        Add(command);
        return command;
    }

    /// <summary>Executor side: called once every command has run; makes the results readable.</summary>
    public void MarkExecuted()
    {
        foreach (var command in _commands) command.MarkExecuted();
        IsExecuted = true;
    }

    /// <summary>Empties the queue for reuse. Commands taken out earlier keep their results.</summary>
    public void Clear()
    {
        _commands.Clear();
        IsExecuted = false;
    }

    private ScanCommand Scan(ScanRegister register, BitString tdi, bool readTdo, TapState end)
    {
        if (tdi.Length == 0)
            throw new ArgumentException("a scan needs at least one bit", nameof(tdi));

        RequireStable(end, nameof(end));
        var command = new ScanCommand(register, tdi, readTdo, end);
        Add(command);
        return command;
    }

    private void Add(JtagCommand command)
    {
        // results of an executed queue must not be mixed with commands that never ran
        if (IsExecuted) throw new InvalidOperationException("the queue has been executed; call Clear before adding commands");
        _commands.Add(command);
    }

    private static void RequireStable(TapState state, string paramName)
    {
        if (!state.IsStable())
            throw new ArgumentException($"{state} is not a stable TAP state", paramName);
    }
}
