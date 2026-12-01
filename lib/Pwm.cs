// The RP2350's PWM: a pin switched on and off at a steady rate, on for a
// share of each period (the duty cycle), by the hardware, with nothing for
// the program to do: an LED's brightness, a motor's speed, a servo's angle,
// a buzzer's note. Only for programs built with ./build.sh --pico2.
//
//   PwmChannel led = PwmChannel.Open(25, frequency: 1000, dutyCycle: 0.1);
//   led.Start();
//   led.DutyCycle = 0.8;                       // brighter
//
// The words are .NET's System.Device.Pwm.PwmChannel (Frequency, DutyCycle
// from 0 to 1, Start, Stop); a PwmChannel is a struct holding its pin.
//
// The chip has 12 slices of two channels, A and B; GPIO n is channel n % 2
// of slice n / 2 % 8 (GP32 and up: slices 8 to 11). The two channels of a
// slice share its frequency: setting one's sets the other's.

using System;
using Hardware;

namespace Rp2350
{
    /// <summary>A pin driven by a PWM channel. Just the pin's number: copying one is free.</summary>
    public readonly struct PwmChannel
    {
        /// <summary>The GPIO number.</summary>
        public int Pin { get; }

        PwmChannel(int pin) => Pin = pin;

        int Slice => Pin < 32 ? (Pin >> 1) & 7 : 8 + ((Pin >> 1) & 3);
        bool IsB => (Pin & 1) != 0;

        /// <summary>
        /// Gives <paramref name="pin"/> to its PWM slice, at
        /// <paramref name="frequency"/> hertz and <paramref name="dutyCycle"/>
        /// (0 to 1) on; Start sets it going. .NET's defaults: 400 Hz, half on.
        /// </summary>
        public static PwmChannel Open(int pin, int frequency = 400, double dutyCycle = 0.5)
        {
            if ((uint)pin >= 48)
                throw new ArgumentOutOfRangeException(nameof(pin), "The RP2350's pins are GPIO 0 to 47.");
            // The block once, out of reset; its slices start off.
            if ((Chip.Resets.Reset.Read().Raw & ResetsBlock.ResetValue.PwmBit.Raw) != 0)
                Peripherals.Restart(ResetsBlock.ResetValue.PwmBit);
            var channel = new PwmChannel(pin);
            channel.Frequency = frequency;
            channel.DutyCycle = dutyCycle;
            Peripherals.Connect(pin, IoBank0Block.GpioCtrlValue.FuncselValues.Pwm);
            return channel;
        }

        /// <summary>
        /// Periods a second. Setting it keeps the duty cycle; the counter's
        /// top is kept as high as the divider allows, for the finest steps
        /// (65536 below about 2.3 kHz, fewer above).
        /// </summary>
        public int Frequency
        {
            get
            {
                uint divider = Chip.Pwm.ChDiv(Slice).Read().Raw & 0xfff; // 8.4 fixed point
                uint top = Chip.Pwm.ChTop(Slice).Read().Raw;
                return (int)(Peripherals.ClockHz * 16UL / (divider * (top + 1)));
            }
            set
            {
                if (value <= 0)
                    throw new ArgumentOutOfRangeException(nameof(value), "The frequency must be positive.");
                // Both channels' shares, kept across the change of period.
                uint oldTop = Chip.Pwm.ChTop(Slice).Read().Raw + 1;
                PwmBlock.ChCcValue oldCompare = Chip.Pwm.ChCc(Slice).Read();
                double dutyA = (double)oldCompare.A / oldTop, dutyB = (double)oldCompare.B / oldTop;
                // f = clock * 16 / (divider16 * (top + 1)): the smallest
                // divider (in 16ths, at least 1) that lets top fit 16 bits.
                ulong clock16 = Peripherals.ClockHz * 16UL;
                ulong divider = (clock16 + (ulong)value * 65536 - 1) / ((ulong)value * 65536);
                if (divider < 16)
                    divider = 16;
                if (divider > 0xfff)
                    throw new ArgumentOutOfRangeException(nameof(value), "Too slow for the PWM's divider.");
                ulong top = clock16 / (divider * (ulong)value);
                if (top < 2)
                    throw new ArgumentOutOfRangeException(nameof(value), "Too fast for the PWM's clock.");
                Chip.Pwm.ChDiv(Slice).Write(new((uint)divider));
                Chip.Pwm.ChTop(Slice).Write(new((uint)(top - 1)));
                SetCompare(false, dutyA);
                SetCompare(true, dutyB);
            }
        }

        /// <summary>The share of each period the pin is high, 0 to 1.</summary>
        public double DutyCycle
        {
            get
            {
                uint top = Chip.Pwm.ChTop(Slice).Read().Raw + 1;
                PwmBlock.ChCcValue cc = Chip.Pwm.ChCc(Slice).Read();
                return (double)(IsB ? cc.B : cc.A) / top;
            }
            set
            {
                if (!(value >= 0 && value <= 1))
                    throw new ArgumentOutOfRangeException(nameof(value), "The duty cycle is 0 to 1.");
                SetCompare(IsB, value);
            }
        }

        // The counter runs 0 to TOP; the pin is high while it is below CC.
        void SetCompare(bool b, double duty)
        {
            uint top = Chip.Pwm.ChTop(Slice).Read().Raw + 1;
            uint compare = (uint)(duty * top + 0.5);
            if (compare > top)
                compare = top;
            Chip.Pwm.ChCc(Slice).WriteMasked(new PwmBlock.ChCcValue(0).WithA(compare).WithB(compare),
                b ? PwmBlock.ChCcValue.BMask : PwmBlock.ChCcValue.AMask);
        }

        /// <summary>Sets the slice counting: the pin starts switching (and the slice's other channel too, if it is open).</summary>
        public void Start() => Chip.Pwm.ChCsr(Slice).Write(Chip.Pwm.ChCsr(Slice).Read().WithEn(true));

        /// <summary>Stops the slice: the pin stays at the level it had.</summary>
        public void Stop() => Chip.Pwm.ChCsr(Slice).Write(Chip.Pwm.ChCsr(Slice).Read().WithEn(false));
    }
}
