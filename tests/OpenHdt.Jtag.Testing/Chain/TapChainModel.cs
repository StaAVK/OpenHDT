using OpenHdt.Bits;
using OpenHdt.Jtag.Tap;

namespace OpenHdt.Jtag.Testing.Chain;

/// <summary>
/// A JTAG chain clocked one TCK at a time. It has its own copy of the TAP transition table on purpose: the code under
/// test is checked against an independent model, not against itself. The action of a state (capture, shift, update)
/// happens on the clock that leaves it, which is where the rising edge of the standard falls.
/// </summary>
public sealed class TapChainModel
{
    private readonly Node[] _nodes;

    public TapChainModel(ChainDescription chain)
    {
        ArgumentNullException.ThrowIfNull(chain);
        if (chain.Nodes.Count == 0) throw new ArgumentException("the chain has no nodes", nameof(chain));
        _nodes = chain.Nodes.Select(n => new Node(n)).ToArray();
        foreach (var node in _nodes) node.Reset();
    }

    /// <summary>The TAP state of every node (they move together). A real TAP powers up in Test-Logic-Reset.</summary>
    public TapState State { get; private set; } = TapState.TestLogicReset;

    public long Clocks { get; private set; }

    /// <summary>The current instruction of a node.</summary>
    public uint Instruction(int node) => _nodes[node].Instruction;

    /// <summary>The value of a node's extra data register as written by its last Update-DR.</summary>
    public ulong DataRegister(int node, uint instruction) => _nodes[node].Latch(instruction);

    /// <summary>Connects a data register of any length to a node; <paramref name="instruction"/> selects it.</summary>
    public void Attach(int node, uint instruction, IModelDataRegister register)
    {
        ArgumentNullException.ThrowIfNull(register);
        _nodes[node].Attach(instruction, register);
    }

    /// <summary>One TCK clock. Returns TDO as sampled on this clock (false outside the Shift states).</summary>
    public bool Clock(bool tms, bool tdi)
    {
        bool tdo = false;
        switch (State)
        {
            case TapState.TestLogicReset:
                foreach (var node in _nodes) node.Reset();
                break;
            case TapState.CaptureIr:
                foreach (var node in _nodes) node.CaptureIr();
                break;
            case TapState.CaptureDr:
                foreach (var node in _nodes) node.CaptureDr();
                break;
            case TapState.ShiftIr:
            case TapState.ShiftDr:
                // TDI enters node 0, TDO leaves node N - 1
                bool carry = tdi;
                for (int i = 0; i < _nodes.Length; i++) carry = _nodes[i].Shift(carry);
                tdo = carry;
                break;
            case TapState.UpdateIr:
                foreach (var node in _nodes) node.UpdateIr();
                break;
            case TapState.UpdateDr:
                foreach (var node in _nodes) node.UpdateDr();
                break;
        }
        State = NextState(State, tms);
        Clocks++;
        return tdo;
    }

    /// <summary>The transition table of IEEE 1149.1, written out independently of the library's <c>TapGraph</c>.</summary>
    public static TapState NextState(TapState state, bool tms) => (state, tms) switch
    {
        (TapState.TestLogicReset, false) => TapState.RunTestIdle,
        (TapState.TestLogicReset, true) => TapState.TestLogicReset,
        (TapState.RunTestIdle, false) => TapState.RunTestIdle,
        (TapState.RunTestIdle, true) => TapState.SelectDrScan,
        (TapState.SelectDrScan, false) => TapState.CaptureDr,
        (TapState.SelectDrScan, true) => TapState.SelectIrScan,
        (TapState.CaptureDr, false) => TapState.ShiftDr,
        (TapState.CaptureDr, true) => TapState.Exit1Dr,
        (TapState.ShiftDr, false) => TapState.ShiftDr,
        (TapState.ShiftDr, true) => TapState.Exit1Dr,
        (TapState.Exit1Dr, false) => TapState.PauseDr,
        (TapState.Exit1Dr, true) => TapState.UpdateDr,
        (TapState.PauseDr, false) => TapState.PauseDr,
        (TapState.PauseDr, true) => TapState.Exit2Dr,
        (TapState.Exit2Dr, false) => TapState.ShiftDr,
        (TapState.Exit2Dr, true) => TapState.UpdateDr,
        (TapState.UpdateDr, false) => TapState.RunTestIdle,
        (TapState.UpdateDr, true) => TapState.SelectDrScan,
        (TapState.SelectIrScan, false) => TapState.CaptureIr,
        (TapState.SelectIrScan, true) => TapState.TestLogicReset,
        (TapState.CaptureIr, false) => TapState.ShiftIr,
        (TapState.CaptureIr, true) => TapState.Exit1Ir,
        (TapState.ShiftIr, false) => TapState.ShiftIr,
        (TapState.ShiftIr, true) => TapState.Exit1Ir,
        (TapState.Exit1Ir, false) => TapState.PauseIr,
        (TapState.Exit1Ir, true) => TapState.UpdateIr,
        (TapState.PauseIr, false) => TapState.PauseIr,
        (TapState.PauseIr, true) => TapState.Exit2Ir,
        (TapState.Exit2Ir, false) => TapState.ShiftIr,
        (TapState.Exit2Ir, true) => TapState.UpdateIr,
        (TapState.UpdateIr, false) => TapState.RunTestIdle,
        (TapState.UpdateIr, true) => TapState.SelectDrScan,
        _ => throw new ArgumentOutOfRangeException(nameof(state)),
    };

    private sealed class Node
    {
        private readonly ChainNodeDescription _description;
        private readonly Dictionary<uint, IModelDataRegister> _registers = [];
        private readonly Dictionary<uint, LatchRegister> _latches = [];
        private byte[] _shift = new byte[8];
        private int _length;
        private bool _shiftingIr;
        private IModelDataRegister? _captured;

        public Node(ChainNodeDescription description)
        {
            _description = description;
            foreach (var (instruction, bits) in description.DataRegisters ?? new Dictionary<uint, int>())
            {
                var latch = new LatchRegister(bits);
                _latches[instruction] = latch;
                _registers[instruction] = latch;
            }
        }

        public uint Instruction { get; private set; }

        public ulong Latch(uint instruction) => _latches[instruction].Value;

        public void Attach(uint instruction, IModelDataRegister register)
        {
            if (instruction == _description.IdcodeInstruction)
                throw new ArgumentException($"instruction 0x{instruction:X} selects IDCODE", nameof(instruction));

            if (register.Bits < 1)
                throw new ArgumentException("a data register has at least one bit", nameof(register));

            if (!_registers.TryAdd(instruction, register))
                throw new ArgumentException($"instruction 0x{instruction:X} already has a register", nameof(instruction));
        }

        public void Reset() => Instruction = _description.IdcodeInstruction;

        public void CaptureIr()
        {
            Load(_description.IrBits, 0b01);
            _shiftingIr = true;
            _captured = null;
        }

        public void CaptureDr()
        {
            _shiftingIr = false;
            _captured = null;
            if (Instruction == _description.IdcodeInstruction)
            {
                Load(32, _description.Idcode);
            }
            else if (_registers.TryGetValue(Instruction, out var register))
            {
                Load(register.Bits, 0);
                var captured = register.Capture();
                if (captured.Length != register.Bits)
                    throw new InvalidOperationException($"the register captured {captured.Length} bits, it has {register.Bits}");

                // the shift register stays in bytes inside the model; BitString is only its boundary
                captured.AsBytes().CopyTo(_shift);
                _captured = register;
            }
            else
            {
                Load(1, 0);                 // BYPASS captures 0
            }
        }

        // shifts one bit in at the TDI end, returns the bit that falls out at the TDO end
        public bool Shift(bool tdi)
        {
            bool tdo = (_shift[0] & 1) != 0;
            int bytes = ByteCount(_length);
            for (int i = 0; i < bytes; i++)
            {
                int next = i + 1 < bytes ? _shift[i + 1] & 1 : 0;
                _shift[i] = (byte)((_shift[i] >> 1) | (next << 7));
            }

            if (tdi)
                _shift[(_length - 1) >> 3] |= (byte)(1 << ((_length - 1) & 7));

            return tdo;
        }

        public void UpdateIr()
        {
            if (!_shiftingIr)
                return;

            ulong value = 0;
            for (int i = 0; i < ByteCount(_length); i++)
                value |= (ulong)_shift[i] << (8 * i);

            Instruction = (uint)(value & ((1UL << _description.IrBits) - 1));
            if (_registers.TryGetValue(Instruction, out var register) && register is IModelInstructionSelected selected)
                selected.Selected();
        }

        // a DR scan always passes Capture-DR before Update-DR, so the register that captured is the one selected
        public void UpdateDr()
        {
            if (!_shiftingIr)
                _captured?.Update(BitString.FromBytes(_shift, _length));
        }

        private void Load(int bits, ulong value)
        {
            if (_shift.Length < ByteCount(bits))
                _shift = new byte[ByteCount(bits)];

            Array.Clear(_shift);
            for (int i = 0; i < Math.Min(8, ByteCount(bits)); i++)
                _shift[i] = (byte)(value >> (8 * i));

            _length = bits;
        }

        private static int ByteCount(int bits) => (bits + 7) >> 3;
    }
}
