// The RP2350's ADC: a pin's voltage as a number, 0 (ground) to 4095 (3.3 V
// on a Pico 2), and the chip's own temperature. Only for programs built
// with ./build.sh --pico2.
//
//   int raw = Adc.Read(0);                      // GP26
//   double volts = raw * 3.3 / 4096;
//   double celsius = Adc.ReadTemperature();
//
// Inputs 0 to 3 are GP26 to GP29 (on the Pico 2: 26, 27 and 28 on the
// header, 29 a third of the supply voltage, VSYS / 3); input 4 the
// temperature sensor. (The RP2350B, in 80 pins, has 8 on GP40 to GP47 and the
// sensor as input 8.) .NET has no ADC type of its own; this is a static
// class, as Board is.
//
// The ADC wants a 48 MHz clock: the first read starts PLL_USB for it (12 MHz
// x 100 / 5 / 5, the pico-sdk's numbers), so programs that don't read don't
// pay for it. A conversion takes 96 of its cycles, 2 µs.

using System;
using Hardware;

namespace Rp2350
{
    /// <summary>The RP2350's 12-bit analog-to-digital converter.</summary>
    public static class Adc
    {
        /// <summary>The input number of the temperature sensor.</summary>
        public const int TemperatureSensor = 4;

        static bool IsStarted => Chip.Adc.Cs.Read().En;

        /// <summary>
        /// Converts input <paramref name="input"/> (0 to 3: GP26 to GP29; 4:
        /// the temperature sensor) once, and returns the result, 0 to 4095.
        /// </summary>
        public static int Read(int input)
        {
            if ((uint)input > TemperatureSensor)
                throw new ArgumentOutOfRangeException(nameof(input), "The RP2350A's ADC inputs are 0 to 4.");
            if (!IsStarted)
                Start();
            if (input < TemperatureSensor)
                ConnectPin(26 + input);
            AdcBlock.CsValue cs = Chip.Adc.Cs.Read().WithAinsel((uint)input)
                .WithTsEn(input == TemperatureSensor).WithStartOnce(true);
            // The sensor needs a moment after it is turned on.
            if (input == TemperatureSensor && !Chip.Adc.Cs.Read().TsEn)
            {
                Chip.Adc.Cs.Write(cs.WithStartOnce(false));
                for (int i = 0; i < 1000; i++)
                    Chip.Adc.Cs.Read();
            }
            Chip.Adc.Cs.Write(cs);
            while (!Chip.Adc.Cs.Read().Ready) { }
            return (int)Chip.Adc.Result.Read().Result;
        }

        /// <summary>
        /// The chip's temperature in °C, from input 4: 27 − (V − 0.706) / 0.001721,
        /// the datasheet's formula, with V from a 3.3 V reference. Good to a
        /// few degrees.
        /// </summary>
        public static double ReadTemperature()
        {
            double volts = Read(TemperatureSensor) * 3.3 / 4096;
            return 27 - (volts - 0.706) / 0.001721;
        }

        // The pin as the pico-sdk's adc_gpio_init leaves it: no function,
        // no pulls, digital input off (so it draws nothing in between).
        static void ConnectPin(int pin)
        {
            Chip.IoBank0.GpioCtrl(pin).Write(IoBank0Block.GpioCtrlValue.AfterReset
                .WithFuncsel(IoBank0Block.GpioCtrlValue.FuncselValues.Null));
            Chip.PadsBank0.Gpio(pin).WriteMasked(new PadsBank0Block.GpioValue(0).WithOd(true),
                PadsBank0Block.GpioValue.IeBit | PadsBank0Block.GpioValue.OdBit
                    | PadsBank0Block.GpioValue.PueBit | PadsBank0Block.GpioValue.PdeBit);
            Chip.PadsBank0.Gpio(pin).ClearBits(PadsBank0Block.GpioValue.IsoBit);
        }

        // PLL_USB at 48 MHz for clk_adc, then the ADC out of reset and on.
        static void Start()
        {
            PllSysBlock pll = Chip.PllUsb;
            if (!pll.Cs.Read().Lock)
            {
                Peripherals.Restart(ResetsBlock.ResetValue.PllUsbBit);
                pll.Cs.Write(new PllSysBlock.CsValue(0).WithRefdiv(1));
                pll.FbdivInt.Write(new(100));
                pll.Pwr.ClearBits(PllSysBlock.PwrValue.PdBit | PllSysBlock.PwrValue.VcopdBit);
                while (!pll.Cs.Read().Lock) { }
                pll.Prim.Write(new PllSysBlock.PrimValue(0).WithPostdiv1(5).WithPostdiv2(5));
                pll.Pwr.ClearBits(PllSysBlock.PwrValue.PostdivpdBit);
            }
            // clk_adc has no glitchless switch: off, source, divide by 1, on.
            Chip.Clocks.ClkAdcCtrl.ClearBits(ClocksBlock.ClkUsbCtrlValue.EnableBit);
            Chip.Clocks.ClkAdcCtrl.WriteMasked(new ClocksBlock.ClkUsbCtrlValue(0)
                    .WithAuxsrc(ClocksBlock.ClkUsbCtrlValue.AuxsrcValues.ClksrcPllUsb),
                ClocksBlock.ClkUsbCtrlValue.AuxsrcMask);
            Chip.Clocks.ClkAdcDiv.Write(new(1u << 16));
            Chip.Clocks.ClkAdcCtrl.SetBits(ClocksBlock.ClkUsbCtrlValue.EnableBit);

            Peripherals.Restart(ResetsBlock.ResetValue.AdcBit);
            Chip.Adc.Cs.Write(new AdcBlock.CsValue(0).WithEn(true));
            while (!Chip.Adc.Cs.Read().Ready) { }
        }
    }
}
