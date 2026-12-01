// The RP2350's SPI controllers: fast serial to displays, SD cards, sensors,
// over a clock (SCK), data out (TX, "MOSI"), data in (RX, "MISO") and a chip
// select per device, with a byte coming in for every byte going out. Only
// for programs built with ./build.sh --pico2.
//
//   SpiController display = SpiController.Open(0, sckPin: 18, txPin: 19, rxPin: 16,
//       chipSelectPin: 17, clockFrequency: 10_000_000);
//   display.Write([0x2a, 0, 0, 0, 239]);
//   Span<byte> answer = stackalloc byte[4];
//   display.TransferFullDuplex([0x9f, 0, 0, 0], answer);
//
// The words are .NET's System.Device.Spi (its SpiDevice's Read, ReadByte,
// Write, WriteByte, TransferFullDuplex; SpiMode, DataFlow, ChipSelectLine,
// ClockFrequency), but a SpiController is a struct holding its block and pin,
// named apart from .NET's SpiDevice: that is lib/SystemDeviceSpi.cs's, for
// dotnet/iot's bindings, and spi.AsSystemDevice(settings) gives one to a
// binding.
// The chip select is a plain pin the driver sets around each transfer (low,
// as most devices want), as .NET's does: the controller's own goes high
// between bytes in mode 0, which many devices don't allow.
//
// Pins: GPIO n is SPI(n / 8 % 2): RX on n % 4 == 0, SCK on 2, TX on 3 (SPI0:
// GP0-7, 16-23; SPI1: GP8-15, 24-29). The chip select can be any pin.
//
// The controller is Arm's PL022: Open(SpiBlock, ...) runs one at any address
// (QEMU's boards have one, which is how this is tested). The sequence is the
// pico-sdk's hardware_spi.

using System;
using System.Device.Gpio;
using System.Device.Spi;
using Hardware;

namespace System.Device.Spi
{
    /// <summary>Clock polarity and phase, as .NET's System.Device.Spi has them.</summary>
    public enum SpiMode
    {
        /// <summary>Clock idles low; data sampled on its rising edge.</summary>
        Mode0,
        /// <summary>Clock idles low; data sampled on its falling edge.</summary>
        Mode1,
        /// <summary>Clock idles high; data sampled on its falling edge.</summary>
        Mode2,
        /// <summary>Clock idles high; data sampled on its rising edge.</summary>
        Mode3,
    }

    /// <summary>Which bit goes first, as .NET's System.Device.Spi has it.</summary>
    public enum DataFlow
    {
        /// <summary>The most significant bit first: what nearly every device wants, and all the PL022 can do.</summary>
        MsbFirst,
        /// <summary>The least significant first.</summary>
        LsbFirst,
    }
}

namespace Rp2350
{
    /// <summary>A device on an SPI bus: the controller (Arm PL022), its settings, and the device's chip select pin.</summary>
    public readonly struct SpiController
    {
        readonly SpiBlock _registers;

        /// <summary>The chip select pin, or -1 for none.</summary>
        public int ChipSelectLine { get; }

        /// <summary>The clock rate the controller gives, in hertz: the one asked for or the nearest below it.</summary>
        public int ClockFrequency { get; }

        SpiController(SpiBlock registers, int chipSelectLine, int clockFrequency)
        {
            _registers = registers;
            ChipSelectLine = chipSelectLine;
            ClockFrequency = clockFrequency;
        }

        /// <summary>
        /// Takes SPI <paramref name="busId"/> (0 or 1) out of reset and runs it
        /// on the pins given (-1 for one not used), with the device selected
        /// by <paramref name="chipSelectPin"/> going low (-1: no chip select).
        /// </summary>
        public static SpiController Open(int busId, int sckPin, int txPin, int rxPin, int chipSelectPin = -1,
            int clockFrequency = 500_000, SpiMode mode = SpiMode.Mode0, int dataBitLength = 8,
            DataFlow dataFlow = DataFlow.MsbFirst)
        {
            if ((uint)busId > 1)
                throw new ArgumentOutOfRangeException(nameof(busId), "The RP2350 has SPI0 and SPI1.");
            CheckPin(busId, sckPin, 2, nameof(sckPin), required: true);
            CheckPin(busId, txPin, 3, nameof(txPin), required: false);
            CheckPin(busId, rxPin, 0, nameof(rxPin), required: false);
            if (chipSelectPin >= 48)
                throw new ArgumentOutOfRangeException(nameof(chipSelectPin), "The RP2350's pins are GPIO 0 to 47.");
            Peripherals.Restart(busId == 0 ? ResetsBlock.ResetValue.Spi0Bit : ResetsBlock.ResetValue.Spi1Bit);
            // The chip select first, high: nothing selected while the clock
            // pin changes function.
            if (chipSelectPin >= 0)
            {
                Pin select = Pin.Open(chipSelectPin, PinMode.Output);
                select.High();
            }
            SpiController device = Open(busId == 0 ? Chip.Spi0 : Chip.Spi1, Peripherals.ClockHz,
                chipSelectPin, clockFrequency, mode, dataBitLength, dataFlow);
            Peripherals.Connect(sckPin, IoBank0Block.GpioCtrlValue.FuncselValues.Spi);
            if (txPin >= 0)
                Peripherals.Connect(txPin, IoBank0Block.GpioCtrlValue.FuncselValues.Spi);
            if (rxPin >= 0)
                Peripherals.Connect(rxPin, IoBank0Block.GpioCtrlValue.FuncselValues.Spi);
            return device;
        }

        static void CheckPin(int busId, int pin, int role, string name, bool required)
        {
            if (pin < 0 && !required)
                return;
            if ((uint)pin >= 48 || (pin >> 3 & 1) != busId || (pin & 3) != role)
                throw new ArgumentException($"GPIO{pin} can't be that pin of SPI{busId}.", name);
        }

        /// <summary>
        /// Runs the PL022 at <paramref name="registers"/>, whose clock runs at
        /// <paramref name="clockHz"/>, as the bus's controller: for a chip other
        /// than the RP2350, or one whose reset and pins are seen to. The chip
        /// select pin, if any, must be an RP2350 pin already open as an output.
        /// </summary>
        public static SpiController Open(SpiBlock registers, uint clockHz, int chipSelectPin = -1,
            int clockFrequency = 500_000, SpiMode mode = SpiMode.Mode0, int dataBitLength = 8,
            DataFlow dataFlow = DataFlow.MsbFirst)
        {
            if (dataBitLength < 4 || dataBitLength > 8)
                throw new ArgumentOutOfRangeException(nameof(dataBitLength), "Bytes of 4 to 8 bits.");
            if (dataFlow != DataFlow.MsbFirst)
                throw new ArgumentOutOfRangeException(nameof(dataFlow), "The PL022 sends the most significant bit first only.");
            if ((uint)mode > (uint)SpiMode.Mode3)
                throw new ArgumentOutOfRangeException(nameof(mode));
            if (clockFrequency <= 0)
                throw new ArgumentOutOfRangeException(nameof(clockFrequency), "The clock rate must be positive.");

            // The clock is clockHz / (prescale * (1 + SCR)), prescale even,
            // 2 to 254: the smallest prescale that can reach the rate, then
            // the smallest divisor not faster than it (pico-sdk
            // spi_set_baudrate).
            uint prescale = 2;
            while (prescale <= 254 && clockHz >= prescale * 256UL * (uint)clockFrequency)
                prescale += 2;
            if (prescale > 254)
                throw new ArgumentOutOfRangeException(nameof(clockFrequency), "Too slow for the controller's clock.");
            uint divisor = 256;
            while (divisor > 1 && clockHz / (prescale * (divisor - 1)) <= (uint)clockFrequency)
                divisor--;

            registers.Sspcr1.Write(new(0));
            registers.Sspcpsr.Write(new(prescale));
            registers.Sspcr0.Write(new SpiBlock.Sspcr0Value(0)
                .WithScr(divisor - 1)
                .WithDss((uint)dataBitLength - 1)
                .WithFrf(SpiBlock.Sspcr0Value.FrfValues.Motorola)
                .WithSpo(mode == SpiMode.Mode2 || mode == SpiMode.Mode3)
                .WithSph(mode == SpiMode.Mode1 || mode == SpiMode.Mode3));
            registers.Sspcr1.Write(new SpiBlock.Sspcr1Value(0).WithSse(true));
            return new SpiController(registers, chipSelectPin, (int)(clockHz / (prescale * divisor)));
        }

        /// <summary>Its registers.</summary>
        public SpiBlock Registers => _registers;

        /// <summary>Sends <paramref name="buffer"/>; what comes back is dropped.</summary>
        public void Write(ReadOnlySpan<byte> buffer) => Transfer(buffer, default);

        /// <summary>Sends one byte.</summary>
        public void WriteByte(byte value) => Write([value]);

        /// <summary>Fills <paramref name="buffer"/>, sending zeros for it.</summary>
        public void Read(Span<byte> buffer) => Transfer(default, buffer);

        /// <summary>Reads one byte, sending a zero.</summary>
        public byte ReadByte()
        {
            Span<byte> one = stackalloc byte[1];
            Read(one);
            return one[0];
        }

        /// <summary>
        /// Sends <paramref name="writeBuffer"/> and fills <paramref name="readBuffer"/>
        /// with what came back at the same time; the two are the same length.
        /// </summary>
        public void TransferFullDuplex(ReadOnlySpan<byte> writeBuffer, Span<byte> readBuffer)
        {
            if (writeBuffer.Length != readBuffer.Length)
                throw new ArgumentException("The write and read buffers must be the same length.");
            Transfer(writeBuffer, readBuffer);
        }

        /// <summary>
        /// Connects the controller's output to its input inside the chip (the
        /// PL022's loopback): what is sent comes back. For testing without wires.
        /// </summary>
        public void SetLoopback(bool on) => _registers.Sspcr1.Write(_registers.Sspcr1.Read().WithLbm(on));

        // One transfer with the device selected: write's bytes out (zeros if
        // it is empty), read filled from what comes in (dropped if empty).
        // The FIFOs hold 8: never more than 8 sent ahead of what was read,
        // or incoming bytes would be lost (pico-sdk spi_write_read_blocking).
        void Transfer(ReadOnlySpan<byte> write, Span<byte> read)
        {
            int length = Math.Max(write.Length, read.Length);
            if (length == 0)
                return;
            if (ChipSelectLine >= 0)
                Pin.FromNumber(ChipSelectLine).Low();
            // Bytes left from an earlier transfer.
            while (_registers.Sspsr.Read().Rne)
                _registers.Sspdr.Read();
            int sent = 0, received = 0;
            while (received < length)
            {
                SpiBlock.SspsrValue status = _registers.Sspsr.Read();
                if (sent < length && status.Tnf && sent - received < 8)
                {
                    _registers.Sspdr.Write(new(write.IsEmpty ? 0u : write[sent]));
                    sent++;
                }
                if (status.Rne)
                {
                    byte b = (byte)_registers.Sspdr.Read().Data;
                    if (!read.IsEmpty)
                        read[received] = b;
                    received++;
                }
            }
            while (_registers.Sspsr.Read().Bsy) { }
            if (ChipSelectLine >= 0)
                Pin.FromNumber(ChipSelectLine).High();
        }
    }
}
