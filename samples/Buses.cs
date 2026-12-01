// Test: the RP2350's I2C, UART, SPI, PWM and ADC drivers (lib/I2c.cs,
// Uart.cs, Spi.cs, Pwm.cs, Adc.cs) on the chip itself: a real Pico 2
// (./build.sh --pico2 Buses, then ./run.sh --pico2 --board Buses) or Wokwi's.
// QEMU has no RP2350; samples/Spi.cs tests the SPI driver there. Exit code =
// number of failed checks.
//
// Nothing needs wiring:
//   I2C0 on GP4 (SDA) and GP5 (SCL) scans its bus and lists what answers;
//        with nothing attached, nothing does, and every address must say
//        so (not time out). Attach the sensor stick or the OLED there to see
//        their addresses.
//   UART1 (GP8, GP9) and SPI1 (GP10, GP11, GP12) talk to themselves through
//        their controllers' loopback.
//   PWM on GP15 is read back through the pin's own input.
//   The ADC reads the chip's temperature.

using System;
using System.Diagnostics;
using Rp2350;

namespace BusesSample;

public static class Program
{
    static int s_failures;

    static void Check(string what, bool ok)
    {
        Console.Write(ok ? "ok   " : "FAIL ");
        Console.WriteLine(what);
        if (!ok)
            s_failures++;
    }

    public static int Main()
    {
        // I2C: a one-byte read at every address asks who is there.
        I2cController i2c = I2cController.Open(0, sdaPin: 4, sclPin: 5);
        Span<byte> one = stackalloc byte[1];
        int found = 0, broken = 0;
        Console.Write("I2C0 devices:");
        for (int address = 0x08; address <= 0x77; address++)
        {
            I2cError error = i2c.Target(address).TryRead(one);
            if (error == I2cError.None)
            {
                Console.Write(" 0x");
                Console.Write(address.ToString("x2"));
                found++;
            }
            else if (error != I2cError.AddressNotAcknowledged)
                broken++;
        }
        Console.WriteLine(found == 0 ? " none" : "");
        Check("the I2C scan ended at every address with an answer or a refusal", broken == 0);

        // dotnet/iot's I2cDevice (lib/SystemDeviceI2c.cs) on the same bus:
        // nothing answers at 0x08, and that is an IOException, as in .NET.
        System.Device.I2c.I2cDevice nobody = System.Device.I2c.I2cDevice.Create(new System.Device.I2c.I2cConnectionSettings(0, 0x08));
        Check("System.Device.I2c: no device at 0x08 throws IOException",
            nobody.ConnectionSettings.DeviceAddress == 0x08 && Catch.Run(() => nobody.WriteByte(0)) is System.IO.IOException);

        // UART: 115200 baud into itself.
        Uart uart = Uart.Open(1, txPin: 8, rxPin: 9);
        uart.SetLoopback(true);
        uart.Write("hello, uart");
        Span<byte> back = stackalloc byte[11];
        int got = 0;
        while (got < back.Length)
            got += uart.Read(back[got..]);
        Check("UART1 in loopback reads back what it wrote", back.SequenceEqual("hello, uart"u8) && !uart.DataAvailable);

        // SPI: 30 bytes at 10 MHz into itself.
        SpiController spi = SpiController.Open(1, sckPin: 10, txPin: 11, rxPin: 12, clockFrequency: 10_000_000);
        spi.SetLoopback(true);
        Span<byte> sent = stackalloc byte[30];
        Span<byte> received = stackalloc byte[30];
        for (int i = 0; i < sent.Length; i++)
            sent[i] = (byte)(i * 41 + 7);
        spi.TransferFullDuplex(sent, received);
        Check("SPI1 in loopback: 30 bytes back, at 9.375 MHz", received.SequenceEqual(sent) && spi.ClockFrequency == 9_375_000);

        // PWM: 1 kHz, a quarter on; the pin's level sampled for 50 ms.
        PwmChannel pwm = PwmChannel.Open(15, frequency: 1000, dutyCycle: 0.25);
        pwm.Start();
        long end = Stopwatch.GetTimestamp() + Stopwatch.Frequency / 20;
        int high = 0, samples = 0;
        while (Stopwatch.GetTimestamp() < end)
        {
            if (((Chip.Sio.GpioIn.Read() >> 15) & 1) != 0)
                high++;
            samples++;
        }
        pwm.Stop();
        double share = (double)high / samples;
        Console.Write("PWM high ");
        Console.Write((int)(share * 100 + 0.5));
        Console.WriteLine("% of the time");
        Check("PWM: 1000 Hz, 25% on (24-26% seen)",
            pwm.Frequency == 1000 && Math.Abs(pwm.DutyCycle - 0.25) < 0.001 && share > 0.24 && share < 0.26);

        // ADC: the temperature sensor.
        double celsius = Adc.ReadTemperature();
        Console.Write("chip temperature: ");
        Console.Write((int)Math.Round(celsius));
        Console.WriteLine(" C");
        Check("a temperature between 5 and 60 C", celsius > 5 && celsius < 60);

        Console.WriteLine(s_failures == 0 ? "PASS" : "FAILED");
        return s_failures;
    }
}
