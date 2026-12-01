// The RP2350's I2C controllers: talk to sensors, displays and other chips
// on two wires (SDA, data; SCL, clock), each device at its own 7-bit
// address. Only for programs built with ./build.sh --pico2, run on the chip.
//
//   I2cController i2c = I2cController.Open(0, sdaPin: 4, sclPin: 5); // 100 kHz
//   I2cTarget oled = i2c.Target(0x3c);
//   oled.Write([0x00, 0xaf]);                              // display on
//   Span<byte> id = stackalloc byte[1];
//   sensor.WriteRead([0xd0], id);                          // register 0xd0
//
// The method names are .NET's (System.Device.I2c.I2cDevice: Read, ReadByte,
// Write, WriteByte, WriteRead), and so is what a failure does: IOException,
// saying what went wrong. TryWrite, TryRead and TryWriteRead return the
// failure instead, as an I2cError, for code that expects some (a scan of
// the bus, a device that may be unplugged). The types' names are the I2C
// specification's (controller, target), not .NET's: those are
// lib/SystemDeviceI2c.cs's, for dotnet/iot's bindings, and a program can
// use both. target.AsSystemDevice() gives a target to a binding.
//
// Pins: I2C0's SDA is on GP0, 4, 8, 12, 16, 20, 24 or 28, its SCL on the pin
// after; I2C1's SDA on GP2, 6, 10, 14, 18, 22 or 26. The bus needs pull-up
// resistors; most breakout boards have them, and the pins' own (about
// 50 kΩ, too weak for more than a short wire at 100 kHz) are turned on too.
//
// The controller is Synopsys's DesignWare I2C; the sequence is the
// pico-sdk's hardware_i2c (i2c_init, i2c_set_baudrate, i2c_write_blocking,
// i2c_read_blocking).

using System;
using System.Diagnostics;
using System.IO;
using Hardware;

namespace Rp2350
{
    /// <summary>Why an I2C transfer failed.</summary>
    public enum I2cError
    {
        /// <summary>It didn't: every byte went.</summary>
        None,
        /// <summary>No device answered at the address (or it was busy).</summary>
        AddressNotAcknowledged,
        /// <summary>The device answered its address, then refused a byte written to it.</summary>
        DataNotAcknowledged,
        /// <summary>Another controller on the bus took it over.</summary>
        ArbitrationLost,
        /// <summary>The transfer didn't finish in time: a device holding the clock low, or nothing on the bus at all (no pull-ups).</summary>
        Timeout,
    }

    /// <summary>One of the RP2350's two I2C controllers, on two pins, as the controller of its bus.</summary>
    public readonly struct I2cController
    {
        readonly I2cBlock _registers;

        /// <summary>0 or 1.</summary>
        public int BusId { get; }

        /// <summary>The clock rate the bus was opened with, in hertz.</summary>
        public int Frequency { get; }

        I2cController(int busId, int frequency)
        {
            BusId = busId;
            Frequency = frequency;
            _registers = busId == 0 ? Chip.I2c0 : Chip.I2c1;
        }

        internal I2cBlock Registers => _registers;

        /// <summary>
        /// Takes controller <paramref name="busId"/> (0 or 1) out of reset and
        /// runs its bus on <paramref name="sdaPin"/> and <paramref name="sclPin"/>
        /// at <paramref name="frequency"/> hertz: 100 000 (standard), 400 000
        /// (fast) or up to 1 000 000 (fast mode plus).
        /// </summary>
        public static I2cController Open(int busId, int sdaPin, int sclPin, int frequency = 100_000)
        {
            if ((uint)busId > 1)
                throw new ArgumentOutOfRangeException(nameof(busId), "The RP2350 has I2C0 and I2C1.");
            // GPIO n has I2C(n / 2 % 2): SDA on even pins, SCL on odd.
            if ((uint)sdaPin >= 48 || (sdaPin & 1) != 0 || (sdaPin >> 1 & 1) != busId)
                throw new ArgumentException($"GPIO{sdaPin} isn't an SDA pin of I2C{busId}.", nameof(sdaPin));
            if ((uint)sclPin >= 48 || (sclPin & 1) != 1 || (sclPin >> 1 & 1) != busId)
                throw new ArgumentException($"GPIO{sclPin} isn't an SCL pin of I2C{busId}.", nameof(sclPin));
            if (frequency <= 0 || frequency > 1_000_000)
                throw new ArgumentOutOfRangeException(nameof(frequency), "I2C runs at up to 1 MHz.");

            var bus = new I2cController(busId, frequency);
            I2cBlock r = bus._registers;
            Peripherals.Restart(busId == 0 ? ResetsBlock.ResetValue.I2c0Bit : ResetsBlock.ResetValue.I2c1Bit);
            r.IcEnable.Write(new(0));
            // Controller only, 7-bit addresses, repeated starts allowed, and
            // TX_EMPTY meaning "the last byte has gone out", not just "left
            // the FIFO".
            r.IcCon.Write(new I2cBlock.IcConValue(0)
                .WithSpeed(I2cBlock.IcConValue.SpeedValues.Fast)
                .WithMasterMode(true).WithIcSlaveDisable(true)
                .WithIcRestartEn(true).WithTxEmptyCtrl(true));
            r.IcTxTl.Write(new(0));
            r.IcRxTl.Write(new(0));

            // The clock: a period of clk_peri cycles, 3/5 low and 2/5 high;
            // spikes shorter than a 16th of the low time ignored; the data
            // held 300 ns after the clock falls (120 ns above 400 kHz).
            uint clock = Peripherals.ClockHz;
            uint period = (clock + (uint)frequency / 2) / (uint)frequency;
            uint low = period * 3 / 5, high = period - low;
            uint hold = frequency < 1_000_000 ? clock * 3 / 10_000_000 + 1 : clock * 3 / 25_000_000 + 1;
            if (high < 8 || low < 8 || hold > low - 2)
                throw new ArgumentOutOfRangeException(nameof(frequency), "Too fast for the peripheral clock.");
            r.IcFsSclHcnt.Write(new(high));
            r.IcFsSclLcnt.Write(new(low));
            r.IcFsSpklen.Write(new(low < 16 ? 1u : low / 16));
            r.IcSdaHold.WriteMasked(new I2cBlock.IcSdaHoldValue(0).WithIcSdaTxHold(hold), I2cBlock.IcSdaHoldValue.IcSdaTxHoldMask);
            r.IcEnable.Write(new I2cBlock.IcEnableValue(0).WithEnable(true));

            Peripherals.Connect(sdaPin, IoBank0Block.GpioCtrlValue.FuncselValues.I2c, pullUp: true);
            Peripherals.Connect(sclPin, IoBank0Block.GpioCtrlValue.FuncselValues.I2c, pullUp: true);
            return bus;
        }

        /// <summary>The device at 7-bit address <paramref name="deviceAddress"/> on this bus.</summary>
        public I2cTarget Target(int deviceAddress)
        {
            // 0-7 and 0x78-0x7f are reserved: general call, other buses'
            // codes, 10-bit addresses.
            if (deviceAddress < 0x08 || deviceAddress > 0x77)
                throw new ArgumentOutOfRangeException(nameof(deviceAddress), "A 7-bit I2C address is 0x08 to 0x77.");
            return new I2cTarget(this, deviceAddress);
        }
    }

    /// <summary>A device on an I2C bus, at its address. Copying it is free.</summary>
    public readonly struct I2cTarget
    {
        /// <summary>The controller of the bus it is on.</summary>
        public I2cController Controller { get; }

        /// <summary>Its 7-bit address.</summary>
        public int DeviceAddress { get; }

        internal I2cTarget(I2cController controller, int deviceAddress)
        {
            Controller = controller;
            DeviceAddress = deviceAddress;
        }

        /// <summary>Writes <paramref name="buffer"/> to the device, then a stop. IOException if it fails.</summary>
        public void Write(ReadOnlySpan<byte> buffer) => Check(TryWrite(buffer));

        /// <summary>Writes one byte.</summary>
        public void WriteByte(byte value) => Write([value]);

        /// <summary>Fills <paramref name="buffer"/> from the device, then a stop. IOException if it fails.</summary>
        public void Read(Span<byte> buffer) => Check(TryRead(buffer));

        /// <summary>Reads one byte.</summary>
        public byte ReadByte()
        {
            Span<byte> one = stackalloc byte[1];
            Read(one);
            return one[0];
        }

        /// <summary>
        /// Writes <paramref name="writeBuffer"/>, then, without letting go of
        /// the bus (a repeated start), reads <paramref name="readBuffer"/>: how
        /// most devices' registers are read, the register's number written
        /// first. IOException if it fails.
        /// </summary>
        public void WriteRead(ReadOnlySpan<byte> writeBuffer, Span<byte> readBuffer) =>
            Check(TryWriteRead(writeBuffer, readBuffer));

        /// <summary>As Write, returning what went wrong instead of throwing.</summary>
        public I2cError TryWrite(ReadOnlySpan<byte> buffer) => Transfer(buffer, default, stop: true);

        /// <summary>As Read, returning what went wrong instead of throwing. A one-byte read is how a scan asks whether a device is there.</summary>
        public I2cError TryRead(Span<byte> buffer) => Transfer(default, buffer, stop: true);

        /// <summary>As WriteRead, returning what went wrong instead of throwing.</summary>
        public I2cError TryWriteRead(ReadOnlySpan<byte> writeBuffer, Span<byte> readBuffer) =>
            Transfer(writeBuffer, readBuffer, stop: true);

        void Check(I2cError error)
        {
            if (error == I2cError.None)
                return;
            string address = "0x" + DeviceAddress.ToString("x2");
            throw new IOException(error switch
            {
                I2cError.AddressNotAcknowledged => $"No I2C device answered at {address}.",
                I2cError.DataNotAcknowledged => $"The I2C device at {address} refused a byte.",
                I2cError.ArbitrationLost => $"Another controller took over the I2C bus while talking to {address}.",
                _ => $"The I2C transfer with {address} timed out.",
            });
        }

        // The bytes to write, then the bytes to read, as one transaction: a
        // start, the address, the writes; if there are reads, a repeated
        // start and the address again; a stop after the last byte.
        I2cError Transfer(ReadOnlySpan<byte> write, Span<byte> read, bool stop)
        {
            if (write.IsEmpty && read.IsEmpty)
                throw new ArgumentException("An I2C transfer needs at least one byte (TryRead with one byte asks whether a device is there).");
            I2cBlock r = Controller.Registers;
            // Long enough for every byte at the bus's rate, ten times over,
            // and a device stretching the clock a while: 10 ms more.
            int bits = (write.Length + read.Length + 2) * 9;
            long deadline = Stopwatch.GetTimestamp()
                + (long)bits * 10 * Stopwatch.Frequency / Controller.Frequency + Stopwatch.Frequency / 100;

            // The target address can change only while the controller is off.
            r.IcEnable.Write(new(0));
            r.IcTar.Write(new((uint)DeviceAddress));
            r.IcEnable.Write(new I2cBlock.IcEnableValue(0).WithEnable(true));

            for (int i = 0; i < write.Length; i++)
            {
                bool last = i == write.Length - 1 && read.IsEmpty;
                r.IcDataCmd.Write(new I2cBlock.IcDataCmdValue(write[i]).WithStop(last && stop));
                // TX_EMPTY (with TX_EMPTY_CTRL): this byte is on the wire
                // and acknowledged, or the transfer was aborted.
                while (!r.IcRawIntrStat.Read().TxEmpty)
                    if (Stopwatch.GetTimestamp() > deadline)
                        return Abandon(r);
                I2cError error = Aborted(r);
                if (error != I2cError.None || (last && stop))
                {
                    // After an abort the controller sends a stop by itself.
                    if (!WaitForStop(r, deadline))
                        return Abandon(r);
                    if (error != I2cError.None)
                        return error;
                }
            }

            for (int i = 0; i < read.Length; i++)
            {
                bool first = i == 0, last = i == read.Length - 1;
                // Room in the command FIFO (16 entries).
                while (r.IcTxflr.Read().Raw >= 16)
                    if (Stopwatch.GetTimestamp() > deadline)
                        return Abandon(r);
                r.IcDataCmd.Write(new I2cBlock.IcDataCmdValue(0).WithCmd(true)
                    .WithRestart(first && !write.IsEmpty).WithStop(last && stop));
                while (r.IcRxflr.Read().Raw == 0)
                {
                    I2cError error = Aborted(r);
                    if (error != I2cError.None)
                    {
                        WaitForStop(r, deadline);
                        return error;
                    }
                    if (Stopwatch.GetTimestamp() > deadline)
                        return Abandon(r);
                }
                read[i] = (byte)r.IcDataCmd.Read().Dat;
            }
            if (!read.IsEmpty && stop && !WaitForStop(r, deadline))
                return Abandon(r);
            return I2cError.None;
        }

        // Why the controller gave up, if it did: TX_ABRT_SOURCE, cleared by
        // reading CLR_TX_ABRT.
        static I2cError Aborted(I2cBlock r)
        {
            I2cBlock.IcTxAbrtSourceValue source = r.IcTxAbrtSource.Read();
            if ((source.Raw & 0x1ffff) == 0)
                return I2cError.None;
            r.IcClrTxAbrt.Read();
            if (source.Abrt7bAddrNoack)
                return I2cError.AddressNotAcknowledged;
            if (source.AbrtTxdataNoack)
                return I2cError.DataNotAcknowledged;
            if (source.ArbLost)
                return I2cError.ArbitrationLost;
            return I2cError.AddressNotAcknowledged;
        }

        // STOP_DET, cleared by reading CLR_STOP_DET.
        static bool WaitForStop(I2cBlock r, long deadline)
        {
            while (!r.IcRawIntrStat.Read().StopDet)
                if (Stopwatch.GetTimestamp() > deadline)
                    return false;
            r.IcClrStopDet.Read();
            return true;
        }

        // Out of time: abort what's left (IC_ENABLE.ABORT sends a stop and
        // empties the FIFO), and start the next transfer clean.
        static I2cError Abandon(I2cBlock r)
        {
            r.IcEnable.SetBits(I2cBlock.IcEnableValue.AbortBit);
            long until = Stopwatch.GetTimestamp() + Stopwatch.Frequency / 1000;
            while (r.IcEnable.Read().Abort && Stopwatch.GetTimestamp() < until) { }
            r.IcClrTxAbrt.Read();
            r.IcClrStopDet.Read();
            return I2cError.Timeout;
        }
    }
}
