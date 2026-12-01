// The RP2350's PIO: three blocks of four small state machines running
// programs of their own (lib/PioAssembler.cs) on the pins, a cycle an
// instruction, beside the processor: protocols no peripheral has (WS2812
// LEDs, DVI, extra UARTs), timed to the cycle. Only for programs built with
// ./build.sh --pico2, run on the chip.
//
//   PioStateMachine leds = PioStateMachine.Start(ws2812, new PioConfig
//   {
//       SideSetPinBase = 2,              // GP2 drives the LEDs' data line
//       Frequency = 8_000_000,           // 10 cycles a bit: 800 kHz
//       OutShiftRight = false, AutoPull = true, PullThreshold = 24,
//       FifoJoin = PioFifoJoin.Transmit,
//   });
//   leds.Put(0x00ff0000u << 8);          // green, as GRB in the top 24 bits
//
// Start loads the program into a block with room for it (32 instructions a
// block; jumps moved to where it lands), takes a free state machine there,
// configures it and its pins, and sets it running at the program's start.
// Put and Get go through its FIFOs (4 words each way, 8 joined), waiting;
// TryPut and TryGet don't. TxFifoAddress, RxFifoAddress and TxRequest /
// RxRequest are for DMA (lib/Dma.cs).

using System;
using Hardware;

namespace Rp2350
{
    /// <summary>How a state machine's two FIFOs are used.</summary>
    public enum PioFifoJoin
    {
        /// <summary>4 words to the state machine, 4 from it.</summary>
        None,
        /// <summary>8 words to it, none back.</summary>
        Transmit,
        /// <summary>8 words from it, none to it.</summary>
        Receive,
    }

    /// <summary>
    /// How a state machine runs a program: its clock, its pins, its shift
    /// registers. Set what the program uses; the rest can stay as they are.
    /// </summary>
    public struct PioConfig
    {
        /// <summary>Instructions a second; 0 (the default): one a system clock cycle.</summary>
        public int Frequency;

        /// <summary>The first pin `out pins` drives, and how many (0 to 32).</summary>
        public int OutPinBase, OutPinCount;

        /// <summary>The first pin `set pins` drives, and how many (0 to 5).</summary>
        public int SetPinBase, SetPinCount;

        /// <summary>The first pin side-set drives (the program says how many).</summary>
        public int SideSetPinBase;

        /// <summary>The first pin `in pins` and `wait pin` read, and how many to hand to the PIO (as inputs).</summary>
        public int InPinBase, InPinCount;

        /// <summary>The pin `jmp pin` tests, or -1.</summary>
        public int JmpPin;

        /// <summary>Whether `out` takes bits from the right (least significant first): .NET's default here, the pico-sdk's too.</summary>
        public bool OutShiftRight;

        /// <summary>Whether `in` shifts bits in from the left, so they end up on the right.</summary>
        public bool InShiftRight;

        /// <summary>Refill the output shift register from the FIFO by itself after PullThreshold bits.</summary>
        public bool AutoPull;

        /// <summary>Push the input shift register to the FIFO by itself after PushThreshold bits.</summary>
        public bool AutoPush;

        /// <summary>Bits before an automatic pull or push, 1 to 32.</summary>
        public int PullThreshold, PushThreshold;

        /// <summary>How the FIFOs are used.</summary>
        public PioFifoJoin FifoJoin;

        /// <summary>The defaults: full speed, no pins, shifting right, thresholds 32.</summary>
        public PioConfig()
        {
            JmpPin = -1;
            OutShiftRight = true;
            InShiftRight = true;
            PullThreshold = 32;
            PushThreshold = 32;
        }
    }

    /// <summary>A PIO state machine running a program. Its block and number: copying one is free.</summary>
    public readonly struct PioStateMachine
    {
        // Which instruction slots and state machines each block has given
        // out (bits), for Start to find room.
        static uint s_usedInstructions0, s_usedInstructions1, s_usedInstructions2;
        static int s_usedMachines;

        /// <summary>The block, 0 to 2.</summary>
        public int Block { get; }

        /// <summary>The state machine in it, 0 to 3.</summary>
        public int Index { get; }

        /// <summary>Where the program starts in the block's instruction memory.</summary>
        public int Offset { get; }

        PioStateMachine(int block, int index, int offset)
        {
            Block = block;
            Index = index;
            Offset = offset;
        }

        PioBlock Registers => Of(Block);

        static PioBlock Of(int block) => block == 0 ? Chip.Pio0 : block == 1 ? Chip.Pio1 : Chip.Pio2;

        static ref uint UsedInstructions(int block)
        {
            if (block == 0)
                return ref s_usedInstructions0;
            if (block == 1)
                return ref s_usedInstructions1;
            return ref s_usedInstructions2;
        }

        /// <summary>
        /// Loads <paramref name="program"/> into a block with room, takes a
        /// free state machine there and starts it with <paramref name="config"/>.
        /// <paramref name="block"/>: 0 to 2, or -1 for any.
        /// </summary>
        public static PioStateMachine Start(PioProgram program, PioConfig config, int block = -1)
        {
            ArgumentNullException.ThrowIfNull(program);
            for (int b = block < 0 ? 0 : block; b <= (block < 0 ? 2 : block); b++)
            {
                int machine = FreeMachine(b);
                int offset = machine < 0 ? -1 : Room(b, program);
                if (offset < 0)
                    continue;
                s_usedMachines |= 1 << (b * 4 + machine);
                int length = program.Instructions.Length;
                UsedInstructions(b) |= (length == 32 ? uint.MaxValue : (1u << length) - 1) << offset;
                var sm = new PioStateMachine(b, machine, offset);
                sm.Load(program);
                sm.Configure(program, config);
                return sm;
            }
            throw new InvalidOperationException(block < 0
                ? "No PIO block has a free state machine and room for the program."
                : $"PIO{block} has no free state machine or no room for the program.");
        }

        static int FreeMachine(int block)
        {
            for (int i = 0; i < 4; i++)
                if ((s_usedMachines & (1 << (block * 4 + i))) == 0)
                    return i;
            return -1;
        }

        // The lowest offset where the program fits (its .origin, if it has one).
        static int Room(int block, PioProgram program)
        {
            int length = program.Instructions.Length;
            uint mask = length == 32 ? uint.MaxValue : (1u << length) - 1;
            uint used = UsedInstructions(block);
            if (program.Origin >= 0)
                return program.Origin + length <= 32 && (used & (mask << program.Origin)) == 0 ? program.Origin : -1;
            for (int offset = 0; offset + length <= 32; offset++)
                if ((used & (mask << offset)) == 0)
                    return offset;
            return -1;
        }

        void Load(PioProgram program)
        {
            // The block out of reset the first time.
            var reset = Block == 0 ? ResetsBlock.ResetValue.Pio0Bit : Block == 1 ? ResetsBlock.ResetValue.Pio1Bit : ResetsBlock.ResetValue.Pio2Bit;
            if ((Chip.Resets.Reset.Read().Raw & reset.Raw) != 0)
                Peripherals.Restart(reset);
            ushort[] code = program.Instructions;
            for (int i = 0; i < code.Length; i++)
            {
                uint instruction = code[i];
                // JMP (top three bits 000) to an address in the program:
                // moved by where the program landed.
                if ((instruction & 0xe000) == 0)
                    instruction = (instruction & ~0x1fu) | (((instruction & 0x1f) + (uint)Offset) & 0x1f);
                Registers.InstrMem(Offset + i).Write(new(instruction));
            }
        }

        void Configure(PioProgram program, PioConfig config)
        {
            PioBlock r = Registers;
            int n = Index;
            SetEnabled(false);

            // The clock: system clock / divider, the divider in 1/256ths.
            uint divider = 1u << 16;
            if (config.Frequency > 0)
            {
                ulong d = (Peripherals.ClockHz * 256UL + (ulong)config.Frequency / 2) / (ulong)config.Frequency;
                if (d < 256 || d > 0xffffffUL)
                    throw new ArgumentOutOfRangeException(nameof(config), "The PIO frequency is out of the divider's range.");
                divider = (uint)(d >> 8) << 16 | (uint)(d & 0xff) << 8;
            }
            r.SmClkdiv(n).Write(new(divider));

            int sideCount = program.SideSetBits - (program.SideSetOptional ? 1 : 0);
            r.SmExecctrl(n).Write(new PioBlock.SmExecctrlValue(0)
                .WithWrapTop((uint)(Offset + program.Wrap))
                .WithWrapBottom((uint)(Offset + program.WrapTarget))
                .WithSideEn(program.SideSetOptional)
                .WithSidePindir(program.SideSetPinDirections)
                .WithJmpPin(config.JmpPin < 0 ? 0u : (uint)config.JmpPin));
            r.SmShiftctrl(n).Write(new PioBlock.SmShiftctrlValue(0)
                .WithOutShiftdir(config.OutShiftRight).WithInShiftdir(config.InShiftRight)
                .WithAutopull(config.AutoPull).WithAutopush(config.AutoPush)
                .WithPullThresh((uint)config.PullThreshold & 31).WithPushThresh((uint)config.PushThreshold & 31)
                .WithFjoinTx(config.FifoJoin == PioFifoJoin.Transmit)
                .WithFjoinRx(config.FifoJoin == PioFifoJoin.Receive));
            var pinctrl = new PioBlock.SmPinctrlValue(0)
                .WithOutBase((uint)config.OutPinBase).WithOutCount((uint)config.OutPinCount)
                .WithSetBase((uint)config.SetPinBase).WithSetCount((uint)config.SetPinCount)
                .WithSidesetBase((uint)config.SideSetPinBase).WithSidesetCount((uint)program.SideSetBits)
                .WithInBase((uint)config.InPinBase);

            // The pins to PIO, and those it drives made outputs: a `set
            // pindirs` run on the machine, 5 pins at a time (pico-sdk
            // pio_sm_set_consecutive_pindirs).
            var function = Block == 0 ? IoBank0Block.GpioCtrlValue.FuncselValues.Pio0
                : Block == 1 ? IoBank0Block.GpioCtrlValue.FuncselValues.Pio1 : IoBank0Block.GpioCtrlValue.FuncselValues.Pio2;
            Outputs(config.OutPinBase, config.OutPinCount, function);
            Outputs(config.SetPinBase, config.SetPinCount, function);
            Outputs(config.SideSetPinBase, sideCount, function);
            if (config.InPinBase < 0 || config.InPinBase + config.InPinCount > 48)
                throw new ArgumentOutOfRangeException(nameof(config), "PIO pins are GPIO 0 to 47.");
            for (int pin = config.InPinBase; pin < config.InPinBase + config.InPinCount; pin++)
                Peripherals.Connect(pin, function);
            if (config.JmpPin >= 0)
                Peripherals.Connect(config.JmpPin, function);
            r.SmPinctrl(n).Write(pinctrl);

            // Empty FIFOs (changing a join empties them), the sticky flags
            // cleared, the machine and its clock restarted, then a jump to
            // the program's first instruction, and go.
            r.SmShiftctrl(n).ToggleBits(PioBlock.SmShiftctrlValue.FjoinRxBit);
            r.SmShiftctrl(n).ToggleBits(PioBlock.SmShiftctrlValue.FjoinRxBit);
            r.Fdebug.Write(new((1u << n) | (1u << (8 + n)) | (1u << (16 + n)) | (1u << (24 + n))));
            r.Ctrl.Write(new(r.Ctrl.Read().Raw | (1u << (4 + n)) | (1u << (8 + n))));
            Exec((ushort)Offset); // jmp Offset: JMP is 000, "always" 000, then the address
            SetEnabled(true);
        }

        void Outputs(int basePin, int count, IoBank0Block.GpioCtrlValue.FuncselValues function)
        {
            if (count <= 0)
                return;
            if (basePin < 0 || basePin + count > 48)
                throw new ArgumentOutOfRangeException(nameof(basePin), "PIO pins are GPIO 0 to 47.");
            PioBlock r = Registers;
            int n = Index;
            var saved = r.SmPinctrl(n).Read();
            for (int pin = basePin; pin < basePin + count; pin += 5)
            {
                int chunk = Math.Min(5, basePin + count - pin);
                r.SmPinctrl(n).Write(new PioBlock.SmPinctrlValue(0).WithSetBase((uint)pin).WithSetCount((uint)chunk));
                Exec((ushort)(0xe080 | ((1 << chunk) - 1))); // set pindirs, all ones
            }
            r.SmPinctrl(n).Write(saved);
            for (int pin = basePin; pin < basePin + count; pin++)
                Peripherals.Connect(pin, function);
        }

        /// <summary>Runs one instruction on the machine at once (its own program paused for it).</summary>
        public void Exec(ushort instruction) => Registers.SmInstr(Index).Write(new(instruction));

        void SetEnabled(bool on)
        {
            uint bit = 1u << Index;
            uint ctrl = Registers.Ctrl.Read().Raw;
            Registers.Ctrl.Write(new(on ? ctrl | bit : ctrl & ~bit));
        }

        /// <summary>Stops the machine where it is; Resume sets it going again.</summary>
        public void Stop() => SetEnabled(false);

        /// <summary>Sets a stopped machine going again.</summary>
        public void Resume() => SetEnabled(true);

        /// <summary>Puts a word in the FIFO to the machine, waiting for room.</summary>
        public void Put(uint value)
        {
            while ((Registers.Fstat.Read().Txfull & (1u << Index)) != 0) { }
            Registers.Txf(Index).Write(value);
        }

        /// <summary>Puts a word in the FIFO to the machine if there is room.</summary>
        public bool TryPut(uint value)
        {
            if ((Registers.Fstat.Read().Txfull & (1u << Index)) != 0)
                return false;
            Registers.Txf(Index).Write(value);
            return true;
        }

        /// <summary>Takes a word from the FIFO from the machine, waiting for one.</summary>
        public uint Get()
        {
            while ((Registers.Fstat.Read().Rxempty & (1u << Index)) != 0) { }
            return Registers.Rxf(Index).Read();
        }

        /// <summary>Takes a word from the FIFO from the machine if there is one.</summary>
        public bool TryGet(out uint value)
        {
            if ((Registers.Fstat.Read().Rxempty & (1u << Index)) != 0)
            {
                value = 0;
                return false;
            }
            value = Registers.Rxf(Index).Read();
            return true;
        }

        /// <summary>The FIFO to the machine's address, for DMA to write to.</summary>
        public nuint TxFifoAddress => Registers.Txf(Index).Address;

        /// <summary>The FIFO from the machine's address, for DMA to read from.</summary>
        public nuint RxFifoAddress => Registers.Rxf(Index).Address;

        /// <summary>The request line that paces DMA writing to the machine.</summary>
        public DmaBlock.ChCtrlTrigValue.TreqSelValues TxRequest => (DmaBlock.ChCtrlTrigValue.TreqSelValues)(Block * 8 + Index);

        /// <summary>The request line that paces DMA reading from the machine.</summary>
        public DmaBlock.ChCtrlTrigValue.TreqSelValues RxRequest => (DmaBlock.ChCtrlTrigValue.TreqSelValues)(Block * 8 + 4 + Index);
    }
}
