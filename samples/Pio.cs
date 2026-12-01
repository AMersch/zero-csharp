// Test: the RP2350's PIO state machines (lib/Pio.cs) and DMA (lib/Dma.cs)
// on the chip itself: a real Pico 2 (./build.sh --pico2 Pio, then
// ./run.sh --pico2 --board Pio). QEMU has no PIO; samples/PioAsm.cs tests
// the assembler there. Exit code = number of failed checks. No wiring.
//
//   - an echo program gives back each word it's given, inverted;
//   - a second program in the same block, loaded after the first, so its
//     jump only works if Start moved it to where it landed;
//   - a program drives GP15, read back through SIO;
//   - DMA copies memory to memory, then feeds the echo program 64 words
//     while a second channel takes the answers.

using System;
using System.Threading;
using Rp2350;

namespace PioSample;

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
        // The echo: pull a word, push its inverse.
        PioProgram echo = PioProgram.Assemble("""
            .program echo
            .wrap_target
                pull
                mov isr, ~osr
                push
            .wrap
            """);
        PioStateMachine inverter = PioStateMachine.Start(echo, new PioConfig(), block: 0);
        bool echoed = true;
        foreach (uint value in (ReadOnlySpan<uint>)[0, 1, 0x12345678, 0xffffffff])
        {
            inverter.Put(value);
            echoed &= inverter.Get() == ~value;
        }
        Check("PIO0: words given back inverted", echoed);

        // Loaded after echo (offset 3 or more): "jmp x-- next" names an
        // address in this program, which only works moved by the offset.
        PioProgram decrement = PioProgram.Assemble("""
            .program decrement
            .wrap_target
                pull
                mov x, osr
                jmp x-- next
            next:
                mov isr, x
                push
            .wrap
            """);
        PioStateMachine minus = PioStateMachine.Start(decrement, new PioConfig(), block: 0);
        minus.Put(100);
        uint got = minus.Get();
        Check("a second program in PIO0, at offset 3, its jump moved there: 100 - 1",
            minus.Offset >= 3 && minus.Index != inverter.Index && got == 99);

        // A pin: out pins, 1 drives GP15 from each word's lowest bit.
        PioProgram pin = PioProgram.Assemble("""
            .program pin
            .wrap_target
                pull
                out pins, 1
            .wrap
            """);
        PioStateMachine driver = PioStateMachine.Start(pin, new PioConfig { OutPinBase = 15, OutPinCount = 1 }, block: 1);
        driver.Put(1);
        for (int i = 0; i < 100; i++) { }
        bool high = ((Chip.Sio.GpioIn.Read() >> 15) & 1) != 0;
        driver.Put(0);
        for (int i = 0; i < 100; i++) { }
        bool low = ((Chip.Sio.GpioIn.Read() >> 15) & 1) == 0;
        Check("PIO1 drives GP15 high, then low", high && low);

        // DMA, memory to memory.
        DmaChannel copier = DmaChannel.Claim();
        uint[] from = new uint[1000], to = new uint[1000];
        for (int i = 0; i < from.Length; i++)
            from[i] = (uint)i * 2654435761u;
        copier.Copy<uint>(from, to);
        Check("DMA copies 1000 words", ((ReadOnlySpan<uint>)to).SequenceEqual(from));

        // DMA through the echo: one channel fills its FIFO as it has room
        // (paced by its request line), the other empties the answers. The
        // reader goes first and runs in the background: the writer would
        // stall once the answers' 4-word FIFO filled.
        DmaChannel reader = DmaChannel.Claim();
        uint[] words = new uint[64], answers = new uint[64];
        for (int i = 0; i < words.Length; i++)
            words[i] = (uint)(i * 0x01010101);
        unsafe
        {
            // SAFETY: answers is a static-lifetime array here (no garbage
            // collector moves it), and reader.Wait() below comes before it is read.
            fixed (uint* into = answers)
                reader.Start((void*)inverter.RxFifoAddress, into, answers.Length,
                    DmaBlock.ChCtrlTrigValue.DataSizeValues.SizeWord, incrementRead: false, incrementWrite: true, inverter.RxRequest);
        }
        copier.Write<uint>(words, inverter.TxFifoAddress, inverter.TxRequest);
        reader.Wait();
        bool all = true;
        for (int i = 0; i < words.Length; i++)
            all &= answers[i] == ~words[i];
        Check("DMA: 64 words into the echo, 64 inverted answers out", all);

        Console.WriteLine(s_failures == 0 ? "PASS" : "FAILED");
        return s_failures;
    }
}
