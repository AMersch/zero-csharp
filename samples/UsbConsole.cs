// Example: the console over the Pico 2's own USB port (lib/UsbSerial.cs),
// on the chip itself: ./build.sh --pico2 UsbConsole, copy
// bin/pico2/board/UsbConsole.uf2 to the board in BOOTSEL mode (or
// ./run.sh --pico2 --board UsbConsole with the Debug Probe), then open the
// port it brings up with a terminal:
//
//   macOS:   screen /dev/cu.usbmodem* 115200      (Ctrl-A K to leave)
//   Linux:   screen /dev/ttyACM0 115200
//   Windows: PuTTY on the new COM port
//
// It waits for a terminal to open the port, greets it, asks for a line,
// answers, counts to 5, and ends. Everything it prints also goes to the
// UART (the Debug Probe's port), as before. QEMU has no RP2350 USB, so the
// QEMU build of this program isn't run.

using System;
using Rp2350;

namespace UsbConsoleSample;

public static class Program
{
    public static int Main()
    {
        UsbSerial.Start();
        Console.WriteLine("Waiting for a terminal on the USB port...");
        while (!UsbSerial.IsConnected)
            Board.WaitForInterrupt();

        Console.WriteLine("Hello over USB, from C#. Type a line and press Enter:");
        string? line = Console.ReadLine();
        Console.Write("You typed: ");
        Console.WriteLine(line ?? "(nothing: the input ended)");
        for (int i = 1; i <= 5; i++)
        {
            Console.WriteLine(i);
            Fiber.Sleep(500);
        }
        Console.WriteLine("Done.");
        return 0;
    }
}
