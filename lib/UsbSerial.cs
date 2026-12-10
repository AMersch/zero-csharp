// The Pico 2's own USB port as a serial port: plugged into a computer, the
// board shows up as one (a CDC-ACM device: /dev/cu.usbmodem… on a Mac,
// /dev/ttyACM0 on Linux, a COM port on Windows), and the program's console
// goes there too, beside the UART. No Debug Probe, no wiring. Only for
// programs built with ./build.sh --pico2, run on the chip.
//
//   UsbSerial.Start();
//   while (!UsbSerial.IsConnected) Board.WaitForInterrupt();  // a terminal opens it
//   Console.WriteLine("hello over USB");
//   string? line = Console.ReadLine();                         // typed in the terminal
//
// What it does: the RP2350's USB controller as a full-speed device, run by
// a C# interrupt handler (USBCTRL_IRQ): enumeration (the descriptors below,
// SET_ADDRESS, SET_CONFIGURATION), the CDC requests (line coding, DTR), and
// the data on two bulk endpoints. The console's C side (arm/rp2350.c) and
// the handler meet through two byte rings there: Console output waits for
// room while a terminal has the port open and is dropped while none does,
// so a program never hangs on an unplugged cable.
//
// Its USB ids are the pico-sdk's for its USB console (Raspberry Pi's vendor
// id 0x2E8A, product 0x0009), as a development board's: a product needs its
// own. The baud rate a terminal sets means nothing over USB.

using System;
using System.Runtime.InteropServices;
using System.Threading;
using Hardware;

namespace Rp2350
{
    /// <summary>The board's USB port as a serial port, carrying the console.</summary>
    public static class UsbSerial
    {
        [DllImport("libc")] static safe extern void zero_usb_console(int on);
        [DllImport("libc")] static safe extern void zero_usb_connected(int connected);
        [DllImport("libc")] static unsafe extern int zero_usb_console_take(byte* destination, int max);
        [DllImport("libc")] static unsafe extern int zero_usb_console_give(byte* source, int count);

        // The controller's memory: the setup packet, endpoint and buffer
        // control registers, then the buffers (64-byte aligned).
        const nuint Dpram = 0x50100000;
        const int Ep0Buffer = 0x100, Ep1InBuffer = 0x180, Ep2OutBuffer = 0x1c0, Ep2InBuffer = 0x200;

        // Buffer control bits (the first buffer's).
        const uint Full = 1u << 15, Last = 1u << 14, Data1 = 1u << 13, Stall = 1u << 11, Available = 1u << 10;

        // SIE_STATUS bits, written with 1 to clear.
        const uint SetupReceived = 1u << 17, BusResetSeen = 1u << 19;

        static bool s_started, s_configured, s_connected, s_ep2InBusy;
        static int s_address = -1;
        static uint s_ep0Pid, s_ep2InPid, s_ep2OutPid;
        // What's left of a descriptor being sent on endpoint 0, and whether
        // the next OUT packet on it is SET_LINE_CODING's data.
        static int s_pendingId, s_pendingAt, s_pendingLeft;
        static bool s_ep0DataIn, s_lineCodingNext;
        static LineCoding s_lineCoding;

        // 115200 baud, 8N1: what a terminal sees until it sets its own.
        struct LineCoding
        {
            internal uint Rate;
            internal byte StopBits, Parity, DataBits;
        }

        /// <summary>
        /// Starts the USB port: the board appears to the computer as a
        /// serial port, and the console goes there as well. Once.
        /// </summary>
        public static void Start()
        {
            if (s_started)
                return;
            s_started = true;
            s_lineCoding = new LineCoding { Rate = 115200, DataBits = 8 };

            // clk_usb: 48 MHz from PLL_USB.
            Peripherals.StartPllUsb();
            Chip.Clocks.ClkUsbCtrl.ClearBits(ClocksBlock.ClkUsbCtrlValue.EnableBit);
            Chip.Clocks.ClkUsbCtrl.WriteMasked(new ClocksBlock.ClkUsbCtrlValue(0)
                .WithAuxsrc(ClocksBlock.ClkUsbCtrlValue.AuxsrcValues.ClksrcPllUsb), ClocksBlock.ClkUsbCtrlValue.AuxsrcMask);
            Chip.Clocks.ClkUsbDiv.Write(new(1u << 16));
            Chip.Clocks.ClkUsbCtrl.SetBits(ClocksBlock.ClkUsbCtrlValue.EnableBit);

            // The controller as tinyusb's RP2040/RP2350 port starts it: out of
            // reset, its memory cleared, to the on-chip PHY, VBUS taken as
            // present (the board is powered by it), device mode with the PHY
            // out of isolation, endpoint 0 interrupting per buffer.
            Peripherals.Restart(ResetsBlock.ResetValue.UsbctrlBit);
            unsafe
            {
                // SAFETY: the controller's 4 KB memory, at its address.
                uint* ram = (uint*)Dpram;
                for (int i = 0; i < 1024; i++)
                    ram[i] = 0;
            }
            UsbBlock usb = Chip.Usb;
            usb.UsbMuxing.Write(new UsbBlock.UsbMuxingValue(0).WithToPhy(true).WithSoftcon(true));
            usb.UsbPwr.Write(new UsbBlock.UsbPwrValue(0).WithVbusDetect(true).WithVbusDetectOverrideEn(true));
            usb.MainCtrl.Write(new UsbBlock.MainCtrlValue(0).WithControllerEn(true));
            usb.SieCtrl.Write(new UsbBlock.SieCtrlValue(0).WithEp0Int1buf(true));
            usb.Inte.Write(UsbBlock.InteValue.BuffStatusBit | UsbBlock.InteValue.BusResetBit | UsbBlock.InteValue.SetupReqBit);

            zero_usb_console(1);
            unsafe { Interrupts.Attach(Interrupt.UsbctrlIrq, &OnUsb); } // SAFETY: a static [UnmanagedCallersOnly] method.
            // The pull-up on D+: the computer sees a full-speed device arrive.
            usb.SieCtrl.Write(usb.SieCtrl.Read().WithPullupEn(true));
        }

        /// <summary>Whether a program on the computer has the port open (it set DTR, as terminals do).</summary>
        public static bool IsConnected => Volatile.Read(ref s_connected);

        // ---- the handler -------------------------------------------------------

        [UnmanagedCallersOnly]
        static void OnUsb()
        {
            UsbBlock usb = Chip.Usb;
            UsbBlock.IntrValue status = usb.Ints.Read();
            if (status.BusReset)
            {
                usb.SieStatus.Write(new(BusResetSeen));
                usb.AddrEndp.Write(new(0));
                s_address = -1;
                s_configured = false;
                SetConnected(false);
            }
            if (status.SetupReq)
            {
                usb.SieStatus.Write(new(SetupReceived));
                Setup();
            }
            if (status.BuffStatus)
            {
                uint done = usb.BuffStatus.Read().Raw;
                usb.BuffStatus.Write(new(done));
                if ((done & 1) != 0)
                    Ep0InDone();
                if ((done & 2) != 0)
                    Ep0OutDone();
                if ((done & (1 << 4)) != 0)
                    s_ep2InBusy = false;
                if ((done & (1 << 5)) != 0)
                    Ep2OutDone();
            }
            // Also how write (arm/rp2350.c) asks for its bytes to go: by
            // raising this line itself.
            SendConsole();
        }

        static void SetConnected(bool connected)
        {
            Volatile.Write(ref s_connected, connected);
            zero_usb_connected(connected ? 1 : 0);
        }

        // A buffer handed to the controller: the control word without
        // AVAILABLE first, then with it, a few cycles later (the controller
        // runs at 48 MHz and samples the word on its own clock).
        static void Arm(nuint control, uint value)
        {
            Board.Write(control, value);
            Board.Read(control);
            Board.Read(control);
            Board.Read(control);
            Board.Write(control, value | Available);
        }

        // The endpoints' registers in the USB RAM, where Chip.UsbDeviceDpram's
        // EpInControl(n), EpInBufferControl(n) and the others put them. Not
        // through those: this is interrupt code, and their range check's
        // throw would allocate there (scripts/no-alloc).
        static nuint InControl(int endpoint) => Dpram + 0x8 + (nuint)(endpoint - 1) * 8;
        static nuint OutControl(int endpoint) => Dpram + 0xc + (nuint)(endpoint - 1) * 8;
        static nuint InBufferControl(int endpoint) => Dpram + 0x80 + (nuint)endpoint * 8;
        static nuint OutBufferControl(int endpoint) => Dpram + 0x84 + (nuint)endpoint * 8;
        static nuint Ep0InControl => InBufferControl(0);
        static nuint Ep0OutControl => OutBufferControl(0);

        // Sends data on endpoint 0 (empty: a status packet).
        static void Ep0Send(ReadOnlySpan<byte> data)
        {
            // SAFETY: endpoint 0's 64-byte buffer in the controller's memory;
            // data is at most 64 bytes.
            unsafe
            {
                byte* buffer = (byte*)(Dpram + Ep0Buffer);
                for (int i = 0; i < data.Length && i < 64; i++)
                    buffer[i] = data[i];
            }
            Interlocked.MemoryBarrier();
            Arm(Ep0InControl, Full | (s_ep0Pid != 0 ? Data1 : 0) | (uint)data.Length);
            s_ep0Pid ^= 1;
        }

        // Ready for a packet on endpoint 0 from the host.
        static void Ep0Receive(int length)
        {
            Arm(Ep0OutControl, (s_ep0Pid != 0 ? Data1 : 0) | (uint)length);
            s_ep0Pid ^= 1;
        }

        static void Ep0Stall()
        {
            Chip.Usb.EpStallArm.Write(new(3)); // EP0 in and out
            Board.Write(Ep0InControl, Stall);
            Board.Write(Ep0OutControl, Stall);
        }

        static void Setup()
        {
            uint low = Chip.UsbDeviceDpram.SetupPacketLow.Read().Raw;
            uint high = Chip.UsbDeviceDpram.SetupPacketHigh.Read().Raw;
            int type = (int)(low & 0xff), request = (int)(low >> 8 & 0xff), value = (int)(low >> 16);
            int length = (int)(high >> 16);
            // A setup packet resets endpoint 0's sequence: data starts at DATA1.
            s_ep0Pid = 1;
            s_ep0DataIn = false;
            s_lineCodingNext = false;
            switch (type << 8 | request)
            {
                case 0x8006: // GET_DESCRIPTOR
                    SendDescriptor(value, length);
                    break;
                case 0x0005: // SET_ADDRESS: takes effect after the status packet
                    s_address = value & 0x7f;
                    Ep0Send(default);
                    break;
                case 0x0009: // SET_CONFIGURATION
                    Configure();
                    Ep0Send(default);
                    break;
                case 0x8000: // GET_STATUS: bus powered, no remote wakeup
                    SendIn([0, 0], length);
                    break;
                case 0x8008: // GET_CONFIGURATION
                    SendIn([s_configured ? (byte)1 : (byte)0], length);
                    break;
                case 0x2120: // SET_LINE_CODING: 7 bytes follow
                    s_lineCodingNext = true;
                    Ep0Receive(7);
                    break;
                case 0xa121: // GET_LINE_CODING
                    uint rate = s_lineCoding.Rate;
                    SendIn([(byte)rate, (byte)(rate >> 8), (byte)(rate >> 16), (byte)(rate >> 24),
                        s_lineCoding.StopBits, s_lineCoding.Parity, s_lineCoding.DataBits], length);
                    break;
                case 0x2122: // SET_CONTROL_LINE_STATE: DTR in bit 0
                    SetConnected((value & 1) != 0);
                    Ep0Send(default);
                    break;
                case 0x2123: // SEND_BREAK
                    Ep0Send(default);
                    break;
                default:
                    Ep0Stall();
                    break;
            }
        }

        // A short answer, in one packet; the host then sends an empty one.
        static void SendIn(ReadOnlySpan<byte> data, int length)
        {
            s_ep0DataIn = true;
            Ep0Send(data.Length > length ? data[..length] : data);
        }

        static void SendDescriptor(int value, int length)
        {
            int kind = value >> 8, index = value & 0xff;
            int id = kind == 1 ? 1 : kind == 2 ? 2 : kind == 3 && index <= 3 ? 10 + index : 0;
            if (id == 0)
            {
                Ep0Stall();
                return;
            }
            s_pendingId = id;
            s_pendingAt = 0;
            s_pendingLeft = Math.Min(Descriptor(id).Length, length);
            s_ep0DataIn = true;
            SendNextChunk();
        }

        static void SendNextChunk()
        {
            int n = Math.Min(64, s_pendingLeft);
            Ep0Send(Descriptor(s_pendingId).Slice(s_pendingAt, n));
            s_pendingAt += n;
            s_pendingLeft -= n;
            // A last packet of exactly 64 bytes needs an empty one after it
            // only when less was asked for than the descriptor has; the
            // descriptors here are 67 bytes at most, so the second packet is
            // always short.
        }

        static void Ep0InDone()
        {
            if (s_address >= 0)
            {
                Chip.Usb.AddrEndp.Write(new((uint)s_address));
                s_address = -1;
            }
            if (s_pendingLeft > 0)
            {
                SendNextChunk();
                return;
            }
            if (s_ep0DataIn)
            {
                // The data stage is over: the host's empty OUT packet ends it.
                s_ep0DataIn = false;
                s_ep0Pid = 1;
                Ep0Receive(0);
            }
        }

        static void Ep0OutDone()
        {
            if (!s_lineCodingNext)
                return;
            s_lineCodingNext = false;
            unsafe
            {
                // SAFETY: endpoint 0's buffer, 7 bytes just received.
                byte* b = (byte*)(Dpram + Ep0Buffer);
                s_lineCoding = new LineCoding
                {
                    Rate = b[0] | (uint)b[1] << 8 | (uint)b[2] << 16 | (uint)b[3] << 24,
                    StopBits = b[4], Parity = b[5], DataBits = b[6],
                };
            }
            s_ep0Pid = 1;
            Ep0Send(default);
        }

        // SET_CONFIGURATION: the notification endpoint (1 in, interrupt,
        // never used) and the data endpoints (2 out and 2 in, bulk, 64 bytes).
        static void Configure()
        {
            uint enable = 1u << 31, perBuffer = 1u << 29;
            Board.Write(InControl(1), enable | perBuffer | 3u << 26 | Ep1InBuffer);
            Board.Write(OutControl(2), enable | perBuffer | 2u << 26 | Ep2OutBuffer);
            Board.Write(InControl(2), enable | perBuffer | 2u << 26 | Ep2InBuffer);
            s_ep2InPid = 0;
            s_ep2OutPid = 0;
            s_ep2InBusy = false;
            s_configured = true;
            ReceiveEp2();
        }

        static void ReceiveEp2()
        {
            Arm(OutBufferControl(2), (s_ep2OutPid != 0 ? Data1 : 0) | 64);
            s_ep2OutPid ^= 1;
        }

        static void Ep2OutDone()
        {
            uint control = Board.Read(OutBufferControl(2));
            int length = Math.Min((int)(control & 0x3ff), 64);
            // SAFETY: endpoint 2's out buffer, length bytes just received.
            unsafe { zero_usb_console_give((byte*)(Dpram + Ep2OutBuffer), length); }
            ReceiveEp2();
        }

        // The console's bytes (arm/rp2350.c), a packet at a time, while a
        // terminal listens and the last packet has gone.
        static void SendConsole()
        {
            if (!s_configured || !s_connected || s_ep2InBusy)
                return;
            int n;
            // SAFETY: endpoint 2's in buffer, 64 bytes.
            unsafe { n = zero_usb_console_take((byte*)(Dpram + Ep2InBuffer), 64); }
            if (n == 0)
                return;
            Interlocked.MemoryBarrier();
            s_ep2InBusy = true;
            Arm(InBufferControl(2), Full | (s_ep2InPid != 0 ? Data1 : 0) | (uint)n);
            s_ep2InPid ^= 1;
        }

        // ---- descriptors -------------------------------------------------------

        static ReadOnlySpan<byte> Descriptor(int id) => id switch
        {
            1 => DeviceDescriptor,
            2 => ConfigurationDescriptor,
            10 => [4, 3, 0x09, 0x04],                    // languages: English (US)
            11 => Manufacturer,
            12 => Product,
            _ => Serial,
        };

        // USB 2.0, class CDC, 64-byte endpoint 0, the pico-sdk console's ids,
        // strings 1 to 3, one configuration.
        static ReadOnlySpan<byte> DeviceDescriptor =>
        [
            18, 1, 0x00, 0x02, 0x02, 0x00, 0x00, 64,
            0x8a, 0x2e, 0x09, 0x00, 0x00, 0x01, 1, 2, 3, 1,
        ];

        // One configuration (bus powered, 100 mA) of two interfaces: CDC
        // control (ACM, with its header, call management, ACM and union
        // descriptors, and an interrupt endpoint 1 in) and CDC data (bulk
        // endpoints 2 out and 2 in, 64 bytes). 67 bytes.
        static ReadOnlySpan<byte> ConfigurationDescriptor =>
        [
            9, 2, 67, 0, 2, 1, 0, 0x80, 50,
            9, 4, 0, 0, 1, 0x02, 0x02, 0x00, 0,
            5, 0x24, 0x00, 0x20, 0x01,
            5, 0x24, 0x01, 0x00, 0x01,
            4, 0x24, 0x02, 0x02,
            5, 0x24, 0x06, 0x00, 0x01,
            7, 5, 0x81, 0x03, 8, 0, 16,
            9, 4, 1, 0, 2, 0x0a, 0x00, 0x00, 0,
            7, 5, 0x02, 0x02, 64, 0, 0,
            7, 5, 0x82, 0x02, 64, 0, 0,
        ];

        // Strings, UTF-16LE after their length and type (3).
        static ReadOnlySpan<byte> Manufacturer =>
            [24, 3, (byte)'z', 0, (byte)'e', 0, (byte)'r', 0, (byte)'o', 0, (byte)'-', 0, (byte)'c', 0,
             (byte)'s', 0, (byte)'h', 0, (byte)'a', 0, (byte)'r', 0, (byte)'p', 0];
        static ReadOnlySpan<byte> Product =>
            [20, 3, (byte)'P', 0, (byte)'i', 0, (byte)'c', 0, (byte)'o', 0, (byte)' ', 0, (byte)'2', 0,
             (byte)' ', 0, (byte)'C', 0, (byte)'#', 0];
        static ReadOnlySpan<byte> Serial => [4, 3, (byte)'1', 0];
    }
}
