// Test: the PIO assembler (lib/PioAssembler.cs) against pioasm's encodings:
// the pico-examples' ws2812 and uart_tx programs as the pico-sdk's pioasm
// assembles them, and each instruction form against the RP2350 datasheet's
// encoding tables. Plain C#; run in QEMU: ./build.sh --pico2 PioAsm,
// ./run.sh --pico2 PioAsm. Exit code = number of failed checks.

using System;
using Rp2350;

namespace PioAsmSample;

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

    static bool Same(PioProgram program, ReadOnlySpan<ushort> expected)
    {
        if (program.Instructions.Length != expected.Length)
            return false;
        for (int i = 0; i < expected.Length; i++)
            if (program.Instructions[i] != expected[i])
            {
                Console.Write("    instruction ");
                Console.Write(i);
                Console.Write(": ");
                Console.Write(program.Instructions[i].ToString("x4"));
                Console.Write(", not ");
                Console.WriteLine(expected[i].ToString("x4"));
                return false;
            }
        return true;
    }

    // One instruction, alone in a program.
    static ushort One(string instruction) => PioProgram.Assemble(instruction).Instructions[0];

    static bool Refused(string source, string line)
    {
        Exception? e = Catch.Run(() => PioProgram.Assemble(source));
        return e is FormatException && e.Message.Contains(line);
    }

    public static int Main()
    {
        // pico-examples ws2812.pio, with its .define's and a c-sdk block.
        PioProgram ws2812 = PioProgram.Assemble("""
            ;
            ; Copyright (c) 2020 Raspberry Pi (Trading) Ltd.
            ;
            .program ws2812
            .side_set 1

            .define public T1 3
            .define public T2 3
            .define public T3 4

            .lang_opt python sideset_init = pico.PIO.OUT_HIGH

            .wrap_target
            bitloop:
                out x, 1       side 0 [T3 - 1] ; Side-set still takes place when instruction stalls
                jmp !x do_zero side 1 [T1 - 1] ; Branch on the bit we shifted out. Positive pulse
            do_one:
                jmp  bitloop   side 1 [T2 - 1] ; Continue driving high, for a long pulse
            do_zero:
                nop            side 0 [T2 - 1] ; Or drive low, for a short pulse
            .wrap

            % c-sdk {
            #include "hardware/clocks.h"
            static inline void ws2812_program_init(PIO pio, uint sm, uint offset, uint pin) {
            }
            %}
            """);
        Check("ws2812: 6321 1223 1200 a242", Same(ws2812, [0x6321, 0x1223, 0x1200, 0xa242]));
        Check("ws2812: wraps 3 to 0, one side-set bit, not optional",
            ws2812.WrapTarget == 0 && ws2812.Wrap == 3 && ws2812.SideSetBits == 1 && !ws2812.SideSetOptional && ws2812.Origin == -1);

        // pico-examples uart_tx.pio: optional side-set, a loop label.
        PioProgram uartTx = PioProgram.Assemble("""
            .program uart_tx
            .side_set 1 opt
                pull       side 1 [7]  ; Assert stop bit, or stall with line in idle state
                set x, 7   side 0 [7]  ; Preload bit counter, assert start bit for 8 clocks
            bitloop:                   ; This loop will run 8 times (8n1 UART)
                out pins, 1            ; Shift 1 bit from OSR to the first OUT pin
                jmp x-- bitloop   [6]  ; Each loop iteration is 8 cycles.
            """);
        Check("uart_tx: 9fa0 f727 6001 0642", Same(uartTx, [0x9fa0, 0xf727, 0x6001, 0x0642]));
        Check("uart_tx: two side-set bits with the enable, wrap at the end",
            uartTx.SideSetBits == 2 && uartTx.SideSetOptional && uartTx.WrapTarget == 0 && uartTx.Wrap == 3);

        // Each form, from the datasheet's tables.
        Check("jmp forms", One("jmp y-- 0") == 0x0080 && One("jmp x!=y, 1") == 0x00a1
            && One("jmp pin 2") == 0x00c2 && One("jmp !osre 3") == 0x00e3 && One("jmp !y 4") == 0x0064);
        Check("wait forms", One("wait 1 gpio 5") == 0x2085 && One("wait 0 pin 3") == 0x2023 && One("wait 0 irq 2 rel") == 0x2052);
        Check("in and out", One("in pins, 32") == 0x4000 && One("in osr, 8") == 0x40e8
            && One("out exec, 16") == 0x60f0 && One("out pindirs, 2") == 0x6082);
        Check("push and pull", One("push") == 0x8020 && One("push iffull noblock") == 0x8040
            && One("pull ifempty") == 0x80e0 && One("pull noblock") == 0x8080);
        Check("mov with ~, !, ::", One("mov pins, ~x") == 0xa009 && One("mov x, !null") == 0xa02b
            && One("mov isr, ::osr") == 0xa0d7 && One("mov pc, status") == 0xa0a5);
        Check("irq forms", One("irq 1") == 0xc001 && One("irq wait 3 rel") == 0xc033 && One("irq clear 7") == 0xc047);
        Check("set forms", One("set pindirs, 31") == 0xe09f && One("set y, 0x1f") == 0xe05f && One("set pins, 0b101") == 0xe005);
        Check("nop with delays and expressions", One("nop [31]") == 0xbf42
            && PioProgram.Assemble(".define T 3\nnop [(T * 2) - 1]").Instructions[0] == 0xa542);
        Check(".word, .origin, .wrap_target in the middle",
            PioProgram.Assemble(".origin 4\nset x, 1\n.wrap_target\n.word 0x1234\njmp 1") is var p
                && Same(p, [0xe021, 0x1234, 0x0001]) && p.Origin == 4 && p.WrapTarget == 1 && p.Wrap == 2);
        Check("only the first .program", PioProgram.Assemble(".program a\nnop\n.program b\nnop\nnop").Instructions.Length == 1);

        // Mistakes, by line.
        Check("an unknown instruction", Refused("nop\nbogus x", "line 2"));
        Check("side missing when it isn't optional", Refused(".side_set 1\nnop", "line 2"));
        Check("a delay too long beside side-set", Refused(".side_set 2\nnop side 0 [8]", "line 2"));
        Check("an undefined name", Refused("jmp nowhere", "isn't defined"));
        Check("33 instructions", Refused(Repeat("nop\n", 33), "at most 32"));
        Check("no instructions", Refused("; nothing\n", "at least one"));

        Console.WriteLine(s_failures == 0 ? "PASS" : "FAILED");
        return s_failures;
    }

    static string Repeat(string text, int count)
    {
        string result = "";
        for (int i = 0; i < count; i++)
            result += text;
        return result;
    }
}
