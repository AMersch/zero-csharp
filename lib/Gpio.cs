// The RP2350's pins (GPIO): set, clear and read them from C#, and have a C#
// method called when one changes. Only for programs built with ./build.sh
// --pico2, run on the chip (a real Pico 2, or Wokwi's): QEMU has no RP2350.
//
//   Pin led = Pin.Open(25, PinMode.Output);
//   led.High();                                  // one store to SIO
//   Pin button = Pin.Open(15, PinMode.InputPullUp);
//   if (button.Read() == PinValue.Low) ...
//   unsafe { button.OnChange(PinEventTypes.Falling, &OnPressed); }
//   static void OnPressed(Pin pin, PinEventTypes events) { ... }
//
// The words are System.Device.Gpio's (PinMode, PinValue, PinEventTypes), so
// code written against .NET's GpioController reads the same; there is no
// controller object, a Pin is just its number. The handler of OnChange runs
// in an interrupt, with Interrupts.Attach's rules: short, no allocating, no
// printing.
//
// The registers are lib/Rp2350Registers.cs's: IO_BANK0 picks what drives a
// pin (SIO: the processor), PADS_BANK0 sets its electrical side (input on,
// pull-up or -down, isolation), and SIO sets and reads it, with registers
// that set, clear or flip only the bits written, so there is nothing to
// read first and no interrupt can come in between.

using System;
using System.Device.Gpio;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using Hardware;
using Inline = System.Runtime.CompilerServices.MethodImplAttribute;
using static System.Runtime.CompilerServices.MethodImplOptions;

namespace System.Device.Gpio
{
    /// <summary>How a pin is used, as .NET's System.Device.Gpio has it.</summary>
    public enum PinMode
    {
        /// <summary>Read, with nothing pulling it: it floats when nothing drives it.</summary>
        Input,
        /// <summary>Driven high or low by the program.</summary>
        Output,
        /// <summary>Read, pulled low (to 0) when nothing drives it.</summary>
        InputPullDown,
        /// <summary>Read, pulled high (to 1) when nothing drives it: a button to ground reads Low when pressed.</summary>
        InputPullUp,
    }

    /// <summary>What a pin changed to, as .NET's System.Device.Gpio has it.</summary>
    [Flags]
    public enum PinEventTypes
    {
        /// <summary>Nothing.</summary>
        None = 0,
        /// <summary>From low to high.</summary>
        Rising = 1,
        /// <summary>From high to low.</summary>
        Falling = 2,
    }

    /// <summary>A pin's level, High or Low, as .NET's System.Device.Gpio has it.</summary>
    public readonly struct PinValue : IEquatable<PinValue>, IKeepsNoArgument
    {
        readonly byte _value;

        PinValue(byte value) => _value = value;

        /// <summary>1: the supply voltage (3.3 V on a Pico 2).</summary>
        public static PinValue High => new(1);

        /// <summary>0: ground.</summary>
        public static PinValue Low => new(0);

        /// <summary>0 is Low, anything else High.</summary>
        public static implicit operator PinValue(int value) => new(value != 0 ? (byte)1 : (byte)0);

        /// <summary>true is High.</summary>
        public static implicit operator PinValue(bool value) => new(value ? (byte)1 : (byte)0);

        /// <summary>High is 1, Low 0.</summary>
        public static explicit operator int(PinValue value) => value._value;

        /// <summary>High is 1, Low 0.</summary>
        public static explicit operator byte(PinValue value) => value._value;

        /// <summary>High is true.</summary>
        public static explicit operator bool(PinValue value) => value._value != 0;

        /// <summary>The other level.</summary>
        public static PinValue operator !(PinValue value) => new((byte)(value._value ^ 1));

        public static bool operator ==(PinValue a, PinValue b) => a._value == b._value;
        public static bool operator !=(PinValue a, PinValue b) => a._value != b._value;
        public bool Equals(PinValue other) => _value == other._value;
        public override bool Equals(object? obj) => obj is PinValue other && Equals(other);
        public override int GetHashCode() => _value;

        /// <summary>"High" or "Low".</summary>
        public override string ToString() => _value != 0 ? "High" : "Low";
    }
}

namespace Rp2350
{
    /// <summary>
    /// One of the RP2350's pins, GPIO 0 to 47 (a Pico 2 brings out 0 to 22
    /// and 26 to 28; 25 is its LED). Just the number: copying one is free,
    /// and two with the same number are the same pin.
    /// </summary>
    public readonly struct Pin : IEquatable<Pin>, IKeepsNoArgument
    {
        /// <summary>The GPIO number.</summary>
        public int Number { get; }

        Pin(int number) => Number = number;

        // For the interrupt handler, which has the number from the hardware.
        internal static Pin FromNumber(int number) => new(number);

        /// <summary>
        /// Makes <paramref name="number"/> a pin the program drives or reads
        /// (FUNCSEL = SIO), in <paramref name="mode"/>. An output starts low.
        /// </summary>
        [Inline(AggressiveInlining)]
        public static Pin Open(int number, PinMode mode)
        {
            // Inlined, so that the caller sees the number it gave come back:
            // with a constant, High() and Low() are a store to a constant
            // address of a constant.
            Configure(number, mode);
            return new Pin(number);
        }

        static void Configure(int number, PinMode mode)
        {
            if ((uint)number >= 48)
                throw new ArgumentOutOfRangeException(nameof(number), "The RP2350's pins are GPIO 0 to 47.");
            var pin = new Pin(number);
            // As the pico-sdk's gpio_init and gpio_set_function: output off
            // and low, the pad's input on, the processor driving it, and then
            // the pad out of isolation (where it starts after a reset, so
            // that nothing changes on the pin until it is set up).
            pin.SetMode(mode);
            pin.Low();
            Chip.IoBank0.GpioCtrl(number).Write(IoBank0Block.GpioCtrlValue.AfterReset
                .WithFuncsel(IoBank0Block.GpioCtrlValue.FuncselValues.Sio));
            Chip.PadsBank0.Gpio(number).ClearBits(PadsBank0Block.GpioValue.IsoBit);
        }

        /// <summary>Changes the pin's mode: an output keeps its level.</summary>
        public void SetMode(PinMode mode)
        {
            bool output = mode == PinMode.Output;
            // 4 mA, Schmitt trigger on, slow edges (the reset values), input
            // on, no output disable, and the pull asked for.
            Chip.PadsBank0.Gpio(Number).WriteMasked(new PadsBank0Block.GpioValue(0)
                    .WithIe(true).WithOd(false)
                    .WithPue(mode == PinMode.InputPullUp).WithPde(mode == PinMode.InputPullDown),
                PadsBank0Block.GpioValue.IeBit | PadsBank0Block.GpioValue.OdBit
                    | PadsBank0Block.GpioValue.PueBit | PadsBank0Block.GpioValue.PdeBit);
            if (Number < 32)
            {
                if (output)
                    Chip.Sio.GpioOeSet.Write(1u << Number);
                else
                    Chip.Sio.GpioOeClr.Write(1u << Number);
            }
            else if (output)
                Chip.Sio.GpioHiOeSet.Write(new(1u << (Number - 32)));
            else
                Chip.Sio.GpioHiOeClr.Write(new(1u << (Number - 32)));
        }

        /// <summary>Drives the pin high.</summary>
        [Inline(AggressiveInlining)]
        public void High()
        {
            if (Number < 32)
                Chip.Sio.GpioOutSet.Write(1u << Number);
            else
                Chip.Sio.GpioHiOutSet.Write(new(1u << (Number - 32)));
        }

        /// <summary>Drives the pin low.</summary>
        [Inline(AggressiveInlining)]
        public void Low()
        {
            if (Number < 32)
                Chip.Sio.GpioOutClr.Write(1u << Number);
            else
                Chip.Sio.GpioHiOutClr.Write(new(1u << (Number - 32)));
        }

        /// <summary>Drives the pin to the other level.</summary>
        [Inline(AggressiveInlining)]
        public void Toggle()
        {
            if (Number < 32)
                Chip.Sio.GpioOutXor.Write(1u << Number);
            else
                Chip.Sio.GpioHiOutXor.Write(new(1u << (Number - 32)));
        }

        /// <summary>Drives the pin to <paramref name="value"/>.</summary>
        [Inline(AggressiveInlining)]
        public void Write(PinValue value)
        {
            if ((bool)value)
                High();
            else
                Low();
        }

        /// <summary>
        /// The level on the pin, also for an output (what it is driven to,
        /// unless something stronger holds it).
        /// </summary>
        [Inline(AggressiveInlining)]
        public PinValue Read() => Number < 32
            ? (int)((Chip.Sio.GpioIn.Read() >> Number) & 1u)
            : (int)((Chip.Sio.GpioHiIn.Read().Raw >> (Number - 32)) & 1u);

        /// <summary>
        /// Calls <paramref name="handler"/> from an interrupt each time the
        /// pin changes as <paramref name="events"/> says (Rising, Falling, or
        /// both), with the pin and what happened. A change while the handler
        /// runs calls it again after. One handler per pin: this replaces the
        /// last. The pin must be open. PinEventTypes.None stops the calls.
        /// </summary>
        public unsafe void OnChange(PinEventTypes events, delegate*<Pin, PinEventTypes, void> handler)
        {
            if (events != PinEventTypes.None && handler == null)
                throw new ArgumentNullException(nameof(handler));
            int register = Number >> 3, shift = (Number & 7) * 4;
            // Each pin has four bits in PROC0_INTE: level low, level high,
            // edge low (falling), edge high (rising). Off while the handler
            // changes, then old edges forgotten (INTR: write 1 to clear).
            Chip.IoBank0.Proc0Inte(register).ClearBits(new(0xfu << shift));
            // Stored before the interrupt is on: a release, so the handler's
            // acquire sees it (Gpio.OnBank0).
            Volatile.Write(ref PinHandlers.Table[Number], (nint)handler);
            if (events == PinEventTypes.None)
                return;
            Chip.IoBank0.Intr(register).Write(new(0xcu << shift));
            uint edges = ((events & PinEventTypes.Rising) != 0 ? 8u : 0u) | ((events & PinEventTypes.Falling) != 0 ? 4u : 0u);
            Chip.IoBank0.Proc0Inte(register).SetBits(new(edges << shift));
            // SAFETY: a static [UnmanagedCallersOnly] method.
            unsafe { Interrupts.Attach(Interrupt.IoIrqBank0, &PinHandlers.OnBank0); }
        }

        public bool Equals(Pin other) => Number == other.Number;
        public override bool Equals(object? obj) => obj is Pin other && Equals(other);
        public override int GetHashCode() => Number;
        public static bool operator ==(Pin a, Pin b) => a.Number == b.Number;
        public static bool operator !=(Pin a, Pin b) => a.Number != b.Number;

        /// <summary>"GPIO" and the number.</summary>
        public override string ToString() => "GPIO" + Number.ToString();
    }

    // What the drivers (I2C, UART, SPI, PWM) share: a pin handed to a
    // peripheral, and a peripheral taken out of reset.
    static class Peripherals
    {
        // As Pin.Open, with the function asked for instead of SIO and the
        // pull asked for: input on, output not disabled (the peripheral
        // drives it when it wants to).
        internal static void Connect(int number, IoBank0Block.GpioCtrlValue.FuncselValues function, bool pullUp = false)
        {
            Chip.PadsBank0.Gpio(number).WriteMasked(new PadsBank0Block.GpioValue(0)
                    .WithIe(true).WithOd(false).WithPue(pullUp).WithPde(false),
                PadsBank0Block.GpioValue.IeBit | PadsBank0Block.GpioValue.OdBit
                    | PadsBank0Block.GpioValue.PueBit | PadsBank0Block.GpioValue.PdeBit);
            Chip.IoBank0.GpioCtrl(number).Write(IoBank0Block.GpioCtrlValue.AfterReset.WithFuncsel(function));
            Chip.PadsBank0.Gpio(number).ClearBits(PadsBank0Block.GpioValue.IsoBit);
        }

        // Reset and back, so the block starts as after power-up, and wait
        // until it is out.
        internal static void Restart(ResetsBlock.ResetValue block)
        {
            Chip.Resets.Reset.SetBits(block);
            Chip.Resets.Reset.ClearBits(block);
            while ((Chip.Resets.ResetDone.Read().Raw & block.Raw) != block.Raw) { }
        }

        // The peripherals' clock (clk_peri), from the system clock
        // (arm/rp2350.c): 150 MHz.
        internal static uint ClockHz => Board.ClockHz;

        // PLL_USB at 48 MHz, for the ADC and USB clocks: 12 MHz x 100 / 5 / 5,
        // the pico-sdk's numbers and its pll_init order. Started by the
        // first that needs it, so programs that need neither don't pay.
        internal static void StartPllUsb()
        {
            PllSysBlock pll = Chip.PllUsb;
            if (pll.Cs.Read().Lock)
                return;
            Restart(ResetsBlock.ResetValue.PllUsbBit);
            pll.Cs.Write(new PllSysBlock.CsValue(0).WithRefdiv(1));
            pll.FbdivInt.Write(new(100));
            pll.Pwr.ClearBits(PllSysBlock.PwrValue.PdBit | PllSysBlock.PwrValue.VcopdBit);
            while (!pll.Cs.Read().Lock) { }
            pll.Prim.Write(new PllSysBlock.PrimValue(0).WithPostdiv1(5).WithPostdiv2(5));
            pll.Pwr.ClearBits(PllSysBlock.PwrValue.PostdivpdBit);
        }
    }

    // The pins' handlers, and the one interrupt handler for all of them
    // (IO_IRQ_BANK0). A static struct: the table is in the program's data,
    // not on the heap, and only programs that call OnChange have it.
    static class PinHandlers
    {
        [InlineArray(48)]
        internal struct Handlers
        {
            nint _first;
        }

        internal static Handlers Table;

        // Which pins changed, for this core (PROC0_INTS: what INTR has that
        // PROC0_INTE lets through), eight pins a register.
        [UnmanagedCallersOnly]
        internal static void OnBank0()
        {
            for (int register = 0; register < 6; register++)
            {
                uint pending = Chip.IoBank0.Proc0Ints(register).Read().Raw;
                if (pending == 0)
                    continue;
                // The edges are latched: cleared before the handlers run, so
                // that a change during one comes again.
                Chip.IoBank0.Intr(register).Write(new(pending & 0xccccccccu));
                while (pending != 0)
                {
                    int slot = BitOperations.TrailingZeroCount(pending) >> 2;
                    uint bits = (pending >> (slot * 4)) & 0xfu;
                    pending &= ~(0xfu << (slot * 4));
                    var events = ((bits & 8) != 0 ? PinEventTypes.Rising : 0) | ((bits & 4) != 0 ? PinEventTypes.Falling : 0);
                    int number = register * 8 + slot;
                    nint handler = Volatile.Read(ref Table[number]);
                    // SAFETY: OnChange stored a static method's address, of this type.
                    if (handler != 0 && events != PinEventTypes.None)
                        unsafe { ((delegate*<Pin, PinEventTypes, void>)handler)(Pin.FromNumber(number), events); }
                }
            }
        }
    }
}
