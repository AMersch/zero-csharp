// Test: SSD1306 OLED screens (lib/Ssd1306.cs) on a real Pico 2
// (./build.sh --pico2 Oled, then ./run.sh --pico2 --board Oled). QEMU has no
// RP2350 and no screen. Exit code = number of failed checks.
//
// Wiring: the screen's VCC to 3V3 (pin 36), GND to GND (pin 38), SDA to GP4
// (pin 6), SCL to GP5 (pin 7). Joy-IT's SBC-OLED01 is one; it answers at
// 0x3C (some boards at 0x3D).
//
// First the driver against a stand-in I2cDevice that keeps what it is sent:
// the setup, the pixels text lights, the bytes Show sends. Then the real
// screen: text, a frame, and a counter shown 20 times, timed. The screen
// only takes writes: what it shows is for the eye, and ends with the result.

using System;
using System.Device.I2c;
using System.Diagnostics;
using Hardware;
using Rp2350;

namespace OledSample;

// Keeps the last write and counts them.
sealed class Recorder : System.Device.I2c.I2cDevice
{
    public readonly byte[] Last = new byte[1100];
    public int LastLength, Writes;
    readonly I2cConnectionSettings _settings = new(0, 0x3C);
    public override I2cConnectionSettings ConnectionSettings => _settings;
    public override void Read(Span<byte> buffer) => buffer.Clear();
    public override void Write(ReadOnlySpan<byte> buffer)
    {
        buffer.CopyTo(Last);
        LastLength = buffer.Length;
        Writes++;
    }
    public override void WriteRead(ReadOnlySpan<byte> writeBuffer, Span<byte> readBuffer) => readBuffer.Clear();
}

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

    static void Driver()
    {
        var recorder = new Recorder();
        var screen = new Ssd1306(recorder);
        // Setup, the window, the blank picture, then on.
        Check("setup: four writes, the last one turns the panel on",
            recorder.Writes == 4 && recorder.LastLength == 2 && recorder.Last[0] == 0x00 && recorder.Last[1] == 0xAF);

        int end = screen.DrawText(0, 0, "A");
        // 'A' in the 5x7 font: columns 0x3E 0x09 0x09 0x3E, then a gap.
        bool a = end == 5 && screen.GetPixel(0, 1) && !screen.GetPixel(0, 0) && screen.GetPixel(1, 0)
            && screen.GetPixel(1, 3) && !screen.GetPixel(4, 1) && !screen.GetPixel(1, 6);
        Check("'A' lights the font's pixels and ends 5 to the right", a);
        screen.Show();
        Check("Show sends 0x40, then the picture: A's columns first",
            recorder.LastLength == 1025 && recorder.Last[0] == 0x40 && recorder.Last[1] == 0x3E && recorder.Last[2] == 0x09
            && recorder.Last[3] == 0x09 && recorder.Last[4] == 0x3E && recorder.Last[5] == 0x00);

        screen.Clear();
        screen.DrawText(10, 5, "A"); // across two bands of 8 rows
        screen.Show();
        // Column 10: 0x3E << 5 = bits 6, 7 of band 0 and 0, 1, 2 of band 1.
        Check("text off the bands' rows splits between two of them",
            recorder.Last[1 + 10] == 0xC0 && recorder.Last[1 + 128 + 10] == 0x07);

        screen.Clear();
        screen.DrawText(0, 0, "\u00e9");
        Span<bool> accented = stackalloc bool[35];
        for (int i = 0; i < 35; i++)
            accented[i] = screen.GetPixel(i % 5, i / 5);
        screen.Clear();
        screen.DrawText(0, 0, "?");
        bool same = screen.GetPixel(2, 0) && screen.GetPixel(1, 1); // '?': 0x00 0x02 0x29 0x06
        for (int i = 0; i < 35; i++)
            same &= accented[i] == screen.GetPixel(i % 5, i / 5);
        Check("a character outside ASCII draws as '?'", same);

        screen.Clear();
        screen.SetPixel(-1, 0);
        screen.SetPixel(128, 0);
        screen.SetPixel(0, 64);
        screen.SetPixel(127, 63);
        screen.SetPixel(127, 63, false);
        screen.DrawText(126, 60, "WW");
        screen.Show();
        bool nothingElse = true;
        for (int i = 1; i < 1025; i++)
            if (recorder.Last[i] != 0 && !(i - 1 >= 7 * 128 + 126))
                nothingElse = false;
        Check("pixels off the screen are left out, and put out pixels stay out", nothingElse && !screen.GetPixel(0, 0));

        int lines = screen.DrawText(0, 0, "ab\ncd");
        // 'c' (columns 0x18 0x24 0x24) under 'a', 8 rows down.
        Check("'\\n' starts the next line at the same x", lines == 10 && screen.GetPixel(0, 8 + 3) && screen.GetPixel(1, 8 + 2) && !screen.GetPixel(0, 8 + 2));
    }

    public static int Main()
    {
        Driver();

        I2cController i2c = I2cController.Open(0, sdaPin: 4, sclPin: 5, frequency: 400_000);
        Span<byte> one = stackalloc byte[1];
        int address = 0;
        foreach (int candidate in (ReadOnlySpan<int>)[0x3C, 0x3D])
            if (i2c.Target(candidate).TryRead(one) == I2cError.None)
            {
                address = candidate;
                break;
            }
        Console.Write("screen at: ");
        Console.WriteLine(address == 0 ? "none" : "0x" + address.ToString("x2"));
        Check("an SSD1306 answers at 0x3C or 0x3D", address != 0);
        if (address == 0)
        {
            Console.WriteLine("FAILED");
            return s_failures;
        }

        var screen = new Ssd1306(i2c.Target(address).AsSystemDevice());
        long slowest = 0;
        Span<char> number = stackalloc char[12];
        for (int count = 0; count <= 20; count++)
        {
            screen.Clear();
            for (int x = 0; x < Ssd1306.Width; x++)
            {
                screen.SetPixel(x, 0);
                screen.SetPixel(x, Ssd1306.Height - 1);
            }
            for (int y = 0; y < Ssd1306.Height; y++)
            {
                screen.SetPixel(0, y);
                screen.SetPixel(Ssd1306.Width - 1, y);
            }
            screen.DrawText(4, 4, "Zero C# on a Pico 2");
            screen.DrawText(4, 14, "SSD1306, 128 x 64, I2C");
            int x2 = screen.DrawText(4, 30, "count: ");
            count.TryFormat(number, out int written);
            screen.DrawText(x2, 30, number[..written]);
            long start = Stopwatch.GetTimestamp();
            screen.Show();
            long microseconds = (Stopwatch.GetTimestamp() - start) * 1_000_000 / Stopwatch.Frequency;
            slowest = Math.Max(slowest, microseconds);
            Fiber.Sleep(100);
        }
        Console.Write("slowest Show at 400 kHz: ");
        Console.Write(slowest);
        Console.WriteLine(" us");
        Check("Show takes under 30 ms at 400 kHz", slowest < 30_000);

        screen.DrawText(4, 46, s_failures == 0 ? "checks: PASS" : "checks: FAILED");
        screen.Show();
        Console.WriteLine(s_failures == 0 ? "PASS" : "FAILED");
        return s_failures;
    }
}
