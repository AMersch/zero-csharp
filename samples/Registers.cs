// Example: a chip's hardware registers as types (lib/Registers.cs, and
// lib/Rp2350Registers.cs, generated from the RP2350's SVD file). For the
// microcontrollers only: ./build.sh --pico2 Registers, ./run.sh --pico2
// Registers.
//
// QEMU's board isn't an RP2350, so the real addresses would fault there.
// A block is just a struct holding an address, though: this program points
// the RP2350's blocks at an array and checks that each access lands where
// the chip would see it, with the right bits. scripts/svd2cs/check.sh checks
// every address and field against the pico-sdk's headers; this checks that
// the generated code does the same on the chip's own compiler.

using System;
using Hardware;
using Rp2350;

namespace RegistersSample;

public static class Program
{
    // A block and its three aliases: XOR at +0x1000, SET at +0x2000, CLEAR
    // at +0x3000. Arrays don't move here (no garbage collector), so their
    // address is good for the whole program.
    static readonly uint[] s_memory = new uint[0x4000 / 4];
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

    static uint Word(nuint offset) => s_memory[(int)(offset / 4)];

    // How a driver takes I2C0 out of reset, on a real Pico 2:
    //   Chip.Resets.Reset.ClearBits(ResetsBlock.ResetValue.I2c0Bit);
    //   while (!Chip.Resets.ResetDone.Read().I2c0) { }
    static void TakeOutOfReset(ResetsBlock resets)
    {
        resets.Reset.ClearBits(ResetsBlock.ResetValue.I2c0Bit | ResetsBlock.ResetValue.I2c1Bit);
    }

    public static int Main()
    {
        nuint at;
        unsafe
        {
            fixed (uint* memory = s_memory)
                at = (nuint)memory;
        }

        // RESETS: SetBits, ClearBits and ToggleBits write only the bits named,
        // to the alias, with no read; Write writes the whole word.
        var resets = new ResetsBlock(at);
        resets.Reset.Write(ResetsBlock.ResetValue.AdcBit | ResetsBlock.ResetValue.Uart0Bit);
        Check("Write: the whole word, at the register", Word(0) == (1u << 0 | 1u << 26));
        Check("Read: it reads back", resets.Reset.Read().Uart0 && resets.Reset.Read().Adc && !resets.Reset.Read().Uart1);
        TakeOutOfReset(resets);
        Check("ClearBits: I2C0 and I2C1 (bits 4, 5), at +0x3000", Word(0x3000) == (1u << 4 | 1u << 5));
        resets.Reset.SetBits(ResetsBlock.ResetValue.Pio1Bit);
        Check("SetBits: PIO1 (bit 12), at +0x2000", Word(0x2000) == 1u << 12);
        resets.Reset.ToggleBits(ResetsBlock.ResetValue.Timer0Bit);
        Check("ToggleBits: TIMER0 (bit 23), at +0x1000", Word(0x1000) == 1u << 23);
        Check("the register itself untouched by the aliases", Word(0) == (1u << 0 | 1u << 26));

        // IO_BANK0: GPIO0_CTRL ... GPIO47_CTRL, every 8 bytes from 0x4, are one
        // set; FUNCSEL is bits 4:0 with the functions as an enumeration.
        Array.Clear(s_memory);
        var bank = new IoBank0Block(at);
        var led = bank.GpioCtrl(25);
        Check("GpioCtrl(25) at 0x4 + 25 * 8", led.Address - at == 0xcc);
        led.Write(IoBank0Block.GpioCtrlValue.AfterReset.WithFuncsel(IoBank0Block.GpioCtrlValue.FuncselValues.Sio));
        Check("FUNCSEL = SIO (5), the rest as after a reset", Word(0xcc) == ((0x1fu & ~0x1fu) | 5));
        Check("Funcsel reads back", led.Read().Funcsel == IoBank0Block.GpioCtrlValue.FuncselValues.Sio);
        led.WriteMasked(new IoBank0Block.GpioCtrlValue(0).WithOutover(IoBank0Block.GpioCtrlValue.OutoverValues.High),
            IoBank0Block.GpioCtrlValue.OutoverMask);
        Check("WriteMasked: OUTOVER (13:12) through the XOR alias", Word(0x1000 + 0xcc) == (3u << 12));

        // UART0 and UART1 are one block type at two addresses.
        Check("UART0 and UART1: one type, two addresses",
            Chip.Uart0.Address == 0x40070000 && Chip.Uart1.Address == 0x40078000);
        Check("UARTIBRD at 0x24", new UartBlock(at).Uartibrd.Address - at == 0x24);

        // SIO has no aliases (no AtomicRegister): it has GPIO_OUT_SET, _CLR
        // and _XOR registers of its own. GPIO_OUT is one 32-bit number.
        WordRegister outputs = new SioBlock(at).GpioOut;
        Check("SIO GPIO_OUT at 0x10", outputs.Address - at == 0x10);
        new SioBlock(at).GpioOutSet.Write(1u << 25);
        Check("SIO GPIO_OUT_SET at 0x18", Word(0x18) == 1u << 25);

        Console.WriteLine(s_failures == 0 ? "PASS" : "FAILED");
        return s_failures;
    }
}
