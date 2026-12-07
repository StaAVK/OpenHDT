using OpenHdt.Hdt.Testing.Cpu;
using OpenHdt.Jtag.Ftdi.Pins;
using OpenHdt.Jtag.SideBand;
using OpenHdt.Jtag.Testing.Adapters;
using OpenHdt.Jtag.Testing.Ftdi;

namespace OpenHdt.Hdt.Testing.Wiring;

/// <summary>
/// Wires DBREQ# and DBRDY of modelled CPUs to a fake adapter. Several CPUs may share one pair:
/// a shared DBREQ# reaches all of them, a shared DBRDY reads 1 only when all of them are halted. How real boards
/// combine DBRDY is not known [?]. Each call adds to the handlers already there, so separate pairs can be wired in turn.
/// </summary>
public static class HdtModelLines
{
    public static void Connect(FakeJtagAdapter adapter, LineId request, LineId ready, params FakeHdtCpu[] cpus)
    {
        ArgumentNullException.ThrowIfNull(adapter);

        var input = adapter.InputLevel;
        var output = adapter.OutputChanged;

        adapter.InputLevel = line => line == ready ? AllReady(cpus) : input?.Invoke(line);
        adapter.OutputChanged = (line, asserted) =>
        {
            if (line == request)
                Request(cpus, asserted);

            output?.Invoke(line, asserted);
        };
    }

    public static void Connect(FakeFtdiPort port, PinAssignment request, PinAssignment ready, params FakeHdtCpu[] cpus)
    {
        ArgumentNullException.ThrowIfNull(port);

        var input = port.InputLevel;
        var output = port.OutputChanged;

        port.InputLevel = pin => pin == ready.Pin ? ready.PinLevel(AllReady(cpus)) : input?.Invoke(pin);
        port.OutputChanged = (pin, high) =>
        {
            if (pin == request.Pin)
                Request(cpus, request.Logical(high));

            output?.Invoke(pin, high);
        };
    }

    /// <summary>Wires the system reset of the board (SRST#, SYS_RST# on the bench) to the modelled CPUs.</summary>
    public static void ConnectSystemReset(FakeJtagAdapter adapter, LineId reset, params FakeHdtCpu[] cpus)
    {
        ArgumentNullException.ThrowIfNull(adapter);

        var output = adapter.OutputChanged;
        adapter.OutputChanged = (line, asserted) =>
        {
            if (line == reset)
                SystemReset(cpus, asserted);

            output?.Invoke(line, asserted);
        };
    }

    /// <inheritdoc cref="ConnectSystemReset(FakeJtagAdapter, LineId, FakeHdtCpu[])"/>
    public static void ConnectSystemReset(FakeFtdiPort port, PinAssignment reset, params FakeHdtCpu[] cpus)
    {
        ArgumentNullException.ThrowIfNull(port);

        var output = port.OutputChanged;
        port.OutputChanged = (pin, high) =>
        {
            if (pin == reset.Pin)
                SystemReset(cpus, reset.Logical(high));

            output?.Invoke(pin, high);
        };
    }

    private static void SystemReset(FakeHdtCpu[] cpus, bool asserted)
    {
        foreach (var cpu in cpus)
            cpu.SetSystemReset(asserted);
    }

    private static void Request(FakeHdtCpu[] cpus, bool asserted)
    {
        foreach (var cpu in cpus)
            cpu.SetDebugRequest(asserted);
    }

    // every CPU is read, so that each one counts the read as time
    private static bool AllReady(FakeHdtCpu[] cpus)
    {
        bool all = true;
        foreach (var cpu in cpus)
            all &= cpu.ReadDebugReady();

        return all;
    }
}
