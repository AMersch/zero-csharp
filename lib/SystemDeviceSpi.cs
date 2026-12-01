// .NET IoT's SPI types (System.Device.Spi in dotnet/iot), over the RP2350's
// SPI driver (lib/Spi.cs), so that a dotnet/iot device binding's code builds
// as it is: it takes a SpiDevice, made with SpiDevice.Create.
//
//   var settings = new SpiConnectionSettings(0, chipSelectLine: 17) { ClockFrequency = 10_000_000 };
//   SpiDevice device = SpiDevice.Create(settings);
//
// The bus opens on the Pico 2's default pins, as the pico-sdk's: SPI0 with
// SCK on GP18, TX (MOSI) on GP19, RX (MISO) on GP16; SPI1 on GP10, GP11 and
// GP12. ChipSelectLine is the GPIO number of the device's chip select
// (dotnet/iot's Linux driver means spidev's line; here there is a pin), or
// -1 for none; it is driven to ChipSelectLineActiveState around each
// transfer. For other pins, open the bus with Rp2350.SpiController.Open and wrap
// it: spi.AsSystemDevice(settings).
//
// DataFlow.LsbFirst, which the PL022 can't do itself, is done here, by
// reversing each byte's bits (8-bit data only). Not here:
// QueryComponentInformation. Only for programs built with ./build.sh
// --pico2. A file using both these and Rp2350's SpiDevice must say which it
// means (an alias, or the full name).

using System;
using System.Device.Gpio;

namespace System.Device.Spi
{
    /// <summary>How a device on an SPI bus is talked to, as dotnet/iot has it.</summary>
    public sealed class SpiConnectionSettings
    {
        /// <summary>A device on bus <paramref name="busId"/> (0 or 1), selected by GPIO <paramref name="chipSelectLine"/> (-1: none).</summary>
        public SpiConnectionSettings(int busId, int chipSelectLine = -1)
        {
            BusId = busId;
            ChipSelectLine = chipSelectLine;
        }

        internal SpiConnectionSettings(SpiConnectionSettings other)
        {
            BusId = other.BusId;
            ChipSelectLine = other.ChipSelectLine;
            Mode = other.Mode;
            DataBitLength = other.DataBitLength;
            ClockFrequency = other.ClockFrequency;
            DataFlow = other.DataFlow;
            ChipSelectLineActiveState = other.ChipSelectLineActiveState;
        }

        /// <summary>The bus: 0 or 1.</summary>
        public int BusId { get; set; }

        /// <summary>The chip select's GPIO number, or -1 for none.</summary>
        public int ChipSelectLine { get; set; }

        /// <summary>Clock polarity and phase.</summary>
        public SpiMode Mode { get; set; } = SpiMode.Mode0;

        /// <summary>Bits per word: 4 to 8 here.</summary>
        public int DataBitLength { get; set; } = 8;

        /// <summary>The clock rate wanted, in hertz.</summary>
        public int ClockFrequency { get; set; } = 500_000;

        /// <summary>Which bit goes first.</summary>
        public DataFlow DataFlow { get; set; } = DataFlow.MsbFirst;

        /// <summary>The chip select's level while the device is selected.</summary>
        public PinValue ChipSelectLineActiveState { get; set; } = PinValue.Low;
    }

    /// <summary>A device on an SPI bus, as dotnet/iot has it.</summary>
    public abstract class SpiDevice : IDisposable
    {
        /// <summary>The device the settings describe, its bus opened on the Pico 2's default pins.</summary>
        public static SpiDevice Create(SpiConnectionSettings settings)
        {
            ArgumentNullException.ThrowIfNull(settings);
            if ((uint)settings.BusId > 1)
                throw new ArgumentOutOfRangeException(nameof(settings), "The RP2350 has SPI0 and SPI1.");
            bool zero = settings.BusId == 0;
            // The chip select is the shim's (it may be active high): the
            // driver gets none.
            Rp2350.SpiController spi = Rp2350.SpiController.Open(settings.BusId, sckPin: zero ? 18 : 10, txPin: zero ? 19 : 11,
                rxPin: zero ? 16 : 12, chipSelectPin: -1, settings.ClockFrequency, settings.Mode,
                settings.DataBitLength, DataFlow.MsbFirst);
            return new Rp2350SpiDevice(spi, settings);
        }

        /// <summary>The settings it was made with.</summary>
        public abstract SpiConnectionSettings ConnectionSettings { get; }

        /// <summary>Reads one byte, sending a zero.</summary>
        public virtual byte ReadByte()
        {
            Span<byte> one = stackalloc byte[1];
            Read(one);
            return one[0];
        }

        /// <summary>Fills <paramref name="buffer"/>, sending zeros.</summary>
        public abstract void Read(Span<byte> buffer);

        /// <summary>Sends one byte.</summary>
        public virtual void WriteByte(byte value) => Write([value]);

        /// <summary>Sends <paramref name="buffer"/>.</summary>
        public abstract void Write(ReadOnlySpan<byte> buffer);

        /// <summary>Sends and receives at once; the buffers are the same length.</summary>
        public abstract void TransferFullDuplex(ReadOnlySpan<byte> writeBuffer, Span<byte> readBuffer);

        public void Dispose()
        {
            Dispose(true);
        }

        protected virtual void Dispose(bool disposing) { }
    }

    sealed class Rp2350SpiDevice : SpiDevice
    {
        readonly Rp2350.SpiController _spi;
        readonly SpiConnectionSettings _settings;
        readonly bool _lsbFirst;

        internal Rp2350SpiDevice(Rp2350.SpiController spi, SpiConnectionSettings settings)
        {
            if (settings.DataFlow == DataFlow.LsbFirst && settings.DataBitLength != 8)
                throw new ArgumentOutOfRangeException(nameof(settings), "LSB-first is done for 8-bit data only.");
            _spi = spi;
            _settings = new SpiConnectionSettings(settings);
            _lsbFirst = settings.DataFlow == DataFlow.LsbFirst;
            if (settings.ChipSelectLine >= 0)
            {
                Rp2350.Pin select = Rp2350.Pin.Open(settings.ChipSelectLine, PinMode.Output);
                select.Write(!settings.ChipSelectLineActiveState);
            }
        }

        public override SpiConnectionSettings ConnectionSettings => _settings;

        public override void Read(Span<byte> buffer) => Transfer(default, buffer);

        public override void Write(ReadOnlySpan<byte> buffer) => Transfer(buffer, default);

        public override void TransferFullDuplex(ReadOnlySpan<byte> writeBuffer, Span<byte> readBuffer)
        {
            if (writeBuffer.Length != readBuffer.Length)
                throw new ArgumentException("The write and read buffers must be the same length.");
            Transfer(writeBuffer, readBuffer);
        }

        // Selected for the whole transfer, which goes in pieces of 64 bytes
        // when the bits must be reversed.
        void Transfer(ReadOnlySpan<byte> write, Span<byte> read)
        {
            Select(true);
            if (!_lsbFirst)
            {
                if (write.IsEmpty)
                    _spi.Read(read);
                else if (read.IsEmpty)
                    _spi.Write(write);
                else
                    _spi.TransferFullDuplex(write, read);
            }
            else
            {
                Span<byte> reversed = stackalloc byte[64];
                int length = Math.Max(write.Length, read.Length);
                for (int at = 0; at < length; at += 64)
                {
                    int n = Math.Min(64, length - at);
                    Span<byte> piece = reversed[..n];
                    for (int i = 0; i < n; i++)
                        piece[i] = write.IsEmpty ? (byte)0 : Reverse(write[at + i]);
                    if (read.IsEmpty)
                        _spi.Write(piece);
                    else
                    {
                        _spi.TransferFullDuplex(piece, read.Slice(at, n));
                        for (int i = 0; i < n; i++)
                            read[at + i] = Reverse(read[at + i]);
                    }
                }
            }
            Select(false);
        }

        void Select(bool on)
        {
            if (_settings.ChipSelectLine < 0)
                return;
            PinValue active = _settings.ChipSelectLineActiveState;
            Rp2350.Pin.FromNumber(_settings.ChipSelectLine).Write(on ? active : !active);
        }

        static byte Reverse(byte b)
        {
            b = (byte)((b & 0xf0) >> 4 | (b & 0x0f) << 4);
            b = (byte)((b & 0xcc) >> 2 | (b & 0x33) << 2);
            return (byte)((b & 0xaa) >> 1 | (b & 0x55) << 1);
        }
    }
}

namespace Rp2350
{
    /// <summary>The RP2350's SPI controllers as dotnet/iot's devices.</summary>
    public static class SpiControllerExtensions
    {
        /// <summary>
        /// The open controller as a System.Device.Spi.SpiDevice, for a dotnet/iot
        /// binding. The controller keeps its pins, clock and mode; from
        /// <paramref name="settings"/>, the shim takes the chip select (open it
        /// without one here), its active level and the data flow.
        /// </summary>
        public static System.Device.Spi.SpiDevice AsSystemDevice(this SpiController spi, System.Device.Spi.SpiConnectionSettings settings) =>
            new System.Device.Spi.Rp2350SpiDevice(spi, settings ?? throw new ArgumentNullException(nameof(settings)));
    }
}
