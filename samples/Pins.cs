// Test: the RP2350's pins (lib/Gpio.cs) and its clock, on the chip itself:
// a real Pico 2 (./build.sh --pico2 Pins, then ./run.sh --pico2 --board Pins)
// or Wokwi's (./run.sh --pico2 --wokwi Pins). QEMU has no RP2350, so the
// QEMU build of this program isn't run. Exit code = number of failed checks.
//
// Nothing needs wiring: GP15 (pin 20 of the board) is left unconnected. Its
// pulls are read first, then it is driven, read back (a pin reads its own
// level), and toggled with OnChange watching, so the pin's own edges call
// the handler. Then the LED blinks, and the clock is measured: the
// processor's cycle counter against the microsecond timer.

using System;
using System.Device.Gpio;
using System.Diagnostics;
using System.Threading;
using Rp2350;

namespace PinsSample;

public static class Program
{
    const int Free = 15;
    static int s_rising, s_falling, s_wrongPin;
    static int s_failures;

    static void Check(string what, bool ok)
    {
        Console.Write(ok ? "ok   " : "FAIL ");
        Console.WriteLine(what);
        if (!ok)
            s_failures++;
    }

    static void OnEdge(Pin pin, PinEventTypes events)
    {
        if (pin.Number != Free)
            Interlocked.Increment(ref s_wrongPin);
        if ((events & PinEventTypes.Rising) != 0)
            Interlocked.Increment(ref s_rising);
        if ((events & PinEventTypes.Falling) != 0)
            Interlocked.Increment(ref s_falling);
    }

    static void Wait(int microseconds)
    {
        long end = Stopwatch.GetTimestamp() + microseconds * 1000L;
        while (Stopwatch.GetTimestamp() < end) { }
    }

    // The processor's cycle counter (DWT CYCCNT), on.
    static uint Cycles() => Board.Read(0xE0001004);

    public static int Main()
    {
        // Pull-down first: RP2350 erratum E9 (chips before stepping A4) can
        // hold a pin with a pull-down at about 2 V once it has been driven
        // high.
        Pin pin = Pin.Open(Free, PinMode.InputPullDown);
        Wait(100);
        Check("an input with a pull-down reads Low", pin.Read() == PinValue.Low);
        pin.SetMode(PinMode.InputPullUp);
        Wait(100);
        Check("with a pull-up, High", pin.Read() == PinValue.High);

        pin.SetMode(PinMode.Output);
        pin.Low();
        Wait(10);
        Check("an output driven Low reads Low", pin.Read() == PinValue.Low);
        pin.High();
        Wait(10);
        Check("driven High, High", pin.Read() == PinValue.High);
        pin.Toggle();
        Wait(10);
        Check("Toggle: Low again", pin.Read() == PinValue.Low);
        pin.Write(PinValue.High);
        Wait(10);
        Check("Write(High)", (bool)pin.Read());

        // Its own edges, through IO_BANK0's interrupt and Pin.OnChange.
        pin.Low();
        Wait(10);
        unsafe { pin.OnChange(PinEventTypes.Rising | PinEventTypes.Falling, &OnEdge); } // SAFETY: a static method.
        for (int i = 0; i < 5; i++)
        {
            pin.High();
            Wait(50);
            pin.Low();
            Wait(50);
        }
        Check("5 rising edges, 5 falling, each its handler call",
            Volatile.Read(ref s_rising) == 5 && Volatile.Read(ref s_falling) == 5 && s_wrongPin == 0);
        unsafe { pin.OnChange(PinEventTypes.Rising, &OnEdge); } // SAFETY: a static method.
        pin.High();
        Wait(50);
        pin.Low();
        Wait(50);
        Check("Rising only: the falling edge not passed on", s_rising == 6 && s_falling == 5);
        unsafe { pin.OnChange(PinEventTypes.None, null); } // SAFETY: a static method.
        pin.High();
        Wait(50);
        Check("None: no more calls", s_rising == 6);
        pin.SetMode(PinMode.Input);

        // The LED, GP25, through the same Pin.
        Pin led = Pin.Open(25, PinMode.Output);
        for (int i = 0; i < 6; i++)
        {
            led.Toggle();
            Wait(150_000);
        }

        // 150 MHz: cycles counted over 100 ms of the timer's microseconds.
        Board.Write(0xE000EDFC, Board.Read(0xE000EDFC) | (1u << 24)); // DEMCR.TRCENA
        Board.Write(0xE0001000, Board.Read(0xE0001000) | 1u);         // DWT_CTRL.CYCCNTENA
        uint before = Cycles();
        Wait(100_000);
        uint megahertz = (Cycles() - before + 50_000) / 100_000;
        Console.Write("clock: ");
        Console.Write(megahertz);
        Console.WriteLine(" MHz");
        Check("the processor runs at 150 MHz", megahertz >= 149 && megahertz <= 151 && Board.ClockHz == 150_000_000);

        Console.WriteLine(s_failures == 0 ? "PASS" : "FAILED");
        return s_failures;
    }
}
