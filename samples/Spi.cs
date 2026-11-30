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
            SpiDevice.Open(registers, 150_000_000, clockFrequency: 10_000_000).ClockFrequency == 9_375_000);
        Check("1 MHz from 150 MHz: exact",
            SpiDevice.Open(registers, 150_000_000, clockFrequency: 1_000_000).ClockFrequency == 1_000_000);
        Check("100 kHz from 150 MHz: exact, prescale 6",
            SpiDevice.Open(registers, 150_000_000, clockFrequency: 100_000).ClockFrequency == 100_000
                && registers.Sspcpsr.Read().Cpsdvsr == 6 && registers.Sspcr0.Read().Scr == 249);
        SpiDevice.Open(registers, 150_000_000, mode: SpiMode.Mode3);
        Check("mode 3: SPO and SPH set, 8 bits",
            registers.Sspcr0.Read().Spo && registers.Sspcr0.Read().Sph && registers.Sspcr0.Read().Dss == 7);

        // Loopback: what goes out comes back, 20 bytes, more than the
        // 8-byte FIFOs hold.
        SpiDevice spi = SpiDevice.Open(registers, 20_000_000, clockFrequency: 1_000_000);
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

        Console.WriteLine(s_failures == 0 ? "PASS" : "FAILED");
        return s_failures;
    }
}
