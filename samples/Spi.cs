// Test: the SPI driver (lib/Spi.cs) on a real PL022, the controller the
// RP2350 has: QEMU's mps2-an505 board has one at 0x50205000 (secure
// address), where the program can run it in loopback. Pico 2 build only:
// ./build.sh --pico2 Spi, ./run.sh --pico2 Spi. Exit code = number of failed
// checks.

using System;
using System.Device.Spi;
using Rp2350;

namespace SpiSample;

public static class Program
{
    static int s_failures;

    static void Check(string what, bool ok)
    {
        if (!ok)
        {
            Console.Write("  FAIL: ");
            Console.WriteLine(what);
            s_failures++;
        }
    }

    public static int Main()
    {
        var registers = new SpiBlock(0x50205000);

        // The clock, as the pico-sdk's spi_set_baudrate works it out from
        // 150 MHz: 10 MHz asked, 150 / (2 * 8) = 9.375 MHz given; 1 MHz:
        // prescale 2, 150 / (2 * 75) = 1 MHz exactly; 100 kHz: prescale 6
        // (2 and 4 can't divide by more than 256), 150 / (6 * 250).
        Check("10 MHz from 150 MHz: 9.375 MHz",
            SpiController.Open(registers, 150_000_000, clockFrequency: 10_000_000).ClockFrequency == 9_375_000);
        Check("1 MHz from 150 MHz: exact",
            SpiController.Open(registers, 150_000_000, clockFrequency: 1_000_000).ClockFrequency == 1_000_000);
        Check("100 kHz from 150 MHz: exact, prescale 6",
            SpiController.Open(registers, 150_000_000, clockFrequency: 100_000).ClockFrequency == 100_000
                && registers.Sspcpsr.Read().Cpsdvsr == 6 && registers.Sspcr0.Read().Scr == 249);
        SpiController.Open(registers, 150_000_000, mode: SpiMode.Mode3);
        Check("mode 3: SPO and SPH set, 8 bits",
            registers.Sspcr0.Read().Spo && registers.Sspcr0.Read().Sph && registers.Sspcr0.Read().Dss == 7);

        // Loopback: what goes out comes back, 20 bytes, more than the
        // 8-byte FIFOs hold.
        SpiController spi = SpiController.Open(registers, 20_000_000, clockFrequency: 1_000_000);
        spi.SetLoopback(true);
        Span<byte> sent = stackalloc byte[20];
        Span<byte> received = stackalloc byte[20];
        for (int i = 0; i < sent.Length; i++)
            sent[i] = (byte)(i * 37 + 1);
        spi.TransferFullDuplex(sent, received);
        Check("TransferFullDuplex: 20 bytes back in loopback", received.SequenceEqual(sent));
        spi.Write(sent);
        Span<byte> zeros = stackalloc byte[3];
        zeros.Fill(0xff);
        spi.Read(zeros);
        Check("Write drops what comes back; Read sends zeros", zeros[0] == 0 && zeros[1] == 0 && zeros[2] == 0);
        spi.WriteByte(0x5a);
        Check("ReadByte after WriteByte: the zero it sent", spi.ReadByte() == 0);

        // dotnet/iot's SpiController over it (lib/SystemDeviceSpi.cs): the same
        // loopback through the abstract class, MSB first and LSB first
        // (bits reversed going out and coming back), 100 bytes: more than
        // the 64 the LSB-first path takes at a time.
        var settings = new System.Device.Spi.SpiConnectionSettings(0);
        Check("SpiConnectionSettings: dotnet/iot's defaults",
            settings.Mode == SpiMode.Mode0 && settings.DataBitLength == 8 && settings.ClockFrequency == 500_000
                && settings.DataFlow == DataFlow.MsbFirst && settings.ChipSelectLine == -1
                && settings.ChipSelectLineActiveState == System.Device.Gpio.PinValue.Low);
        System.Device.Spi.SpiDevice msb = spi.AsSystemDevice(settings);
        settings.DataFlow = DataFlow.LsbFirst;
        System.Device.Spi.SpiDevice lsb = spi.AsSystemDevice(settings);
        Check("the device keeps its own copy of the settings",
            msb.ConnectionSettings.DataFlow == DataFlow.MsbFirst && lsb.ConnectionSettings.DataFlow == DataFlow.LsbFirst);
        Span<byte> many = stackalloc byte[100];
        Span<byte> back = stackalloc byte[100];
        for (int i = 0; i < many.Length; i++)
            many[i] = (byte)(i * 13 + 5);
        msb.TransferFullDuplex(many, back);
        bool msbBack = back.SequenceEqual(many);
        back.Clear();
        lsb.TransferFullDuplex(many, back);
        Check("System.Device.Spi.SpiDevice: 100 bytes back, MSB first and LSB first", msbBack && back.SequenceEqual(many));
        lsb.WriteByte(0x81);
        Check("its ReadByte and WriteByte", lsb.ReadByte() == 0);
        byte[] twenty = new byte[20], ten = new byte[10];
        Check("buffers of different lengths are refused",
            Catch.Run(() => msb.TransferFullDuplex(twenty, ten)) is ArgumentException);
        settings.DataBitLength = 7;
        Check("LSB first with 7-bit data is refused", Catch.Run(() => spi.AsSystemDevice(settings)) is ArgumentOutOfRangeException);

        // dotnet/iot's I2C settings (lib/SystemDeviceI2c.cs; the I2C itself
        // needs the chip, samples/Buses).
        var a = new System.Device.I2c.I2cConnectionSettings(1, 0x76);
        Check("I2cConnectionSettings: equal by bus and address",
            a.Equals(new System.Device.I2c.I2cConnectionSettings(1, 0x76)) && !a.Equals(new System.Device.I2c.I2cConnectionSettings(0, 0x76))
                && a.GetHashCode() == new System.Device.I2c.I2cConnectionSettings(1, 0x76).GetHashCode());

        Console.WriteLine(s_failures == 0 ? "PASS" : "FAILED");
        return s_failures;
    }
}
