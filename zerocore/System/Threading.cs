using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace System.Threading
{
    // Atomic operations on a variable shared between threads.
    //
    // On Linux the compiler replaces each call with the processor's atomic
    // instruction (lock cmpxchg / lock xadd on x64, an exclusive load/store loop
    // on arm64), so the bodies, which call themselves, never run. The
    // WebAssembly build is single-threaded and also serves DOS on a 386, which
    // has no such instruction (cmpxchg and xadd arrived with the 486). So there
    // the methods are ordinary code, and aren't marked [Intrinsic], which would
    // make the compiler replace them anyway.
    //
    // With INTERRUPTS (the microcontrollers: that build, but with interrupt
    // handlers written in C#, and a second core to come) the 32-bit operations
    // are calls to the target's functions (arm/runtime.c), which the build
    // replaces with the processor's atomic instructions (zero-bitcode's
    // arm-ir): ordinary code would lose an update when a handler changed the
    // variable between its read and its write. Each is a full fence (seq_cst),
    // as in .NET. A 32-bit Cortex-M has no 64-bit atomic instruction, so the
    // 64-bit ones stay calls, to functions that hold interrupts off around
    // the operation.
    public static unsafe class Interlocked
    {
#if INTERRUPTS
        // Each returns what the variable held before.
        [DllImport("*"), SuppressGCTransition] private static extern uint ZeroAtomicCompareExchange32(void* location, uint value, uint comparand);
        [DllImport("*"), SuppressGCTransition] private static extern uint ZeroAtomicExchange32(void* location, uint value);
        [DllImport("*"), SuppressGCTransition] private static extern uint ZeroAtomicAdd32(void* location, uint value);
        [DllImport("*"), SuppressGCTransition] private static extern ulong ZeroAtomicCompareExchange64(void* location, ulong value, ulong comparand);
        [DllImport("*"), SuppressGCTransition] private static extern ulong ZeroAtomicExchange64(void* location, ulong value);
        [DllImport("*"), SuppressGCTransition] private static extern ulong ZeroAtomicAdd64(void* location, ulong value);
#endif

        /// <summary>Stores <paramref name="value"/> if the variable equals <paramref name="comparand"/>. Returns what the variable held.</summary>
#if !WASM
        [Intrinsic]
#endif
        public static int CompareExchange(ref int location, int value, int comparand)
        {
#if INTERRUPTS
            return (int)ZeroAtomicCompareExchange32(Unsafe.AsPointer(ref location), (uint)value, (uint)comparand);
#elif WASM
            int original = location;
            if (original == comparand)
                location = value;
            return original;
#else
            return CompareExchange(ref location, value, comparand);
#endif
        }

#if !WASM
        [Intrinsic]
#endif
        public static long CompareExchange(ref long location, long value, long comparand)
        {
#if INTERRUPTS
            return (long)ZeroAtomicCompareExchange64(Unsafe.AsPointer(ref location), (ulong)value, (ulong)comparand);
#elif WASM
            long original = location;
            if (original == comparand)
                location = value;
            return original;
#else
            return CompareExchange(ref location, value, comparand);
#endif
        }

        /// <summary>Stores <paramref name="value"/> and returns what the variable held.</summary>
#if !WASM
        [Intrinsic]
#endif
        public static int Exchange(ref int location, int value)
        {
#if INTERRUPTS
            return (int)ZeroAtomicExchange32(Unsafe.AsPointer(ref location), (uint)value);
#elif WASM
            int original = location;
            location = value;
            return original;
#else
            return Exchange(ref location, value);
#endif
        }

#if !WASM
        [Intrinsic]
#endif
        public static long Exchange(ref long location, long value)
        {
#if INTERRUPTS
            return (long)ZeroAtomicExchange64(Unsafe.AsPointer(ref location), (ulong)value);
#elif WASM
            long original = location;
            location = value;
            return original;
#else
            return Exchange(ref location, value);
#endif
        }

        // Adds and returns the value from before the addition; Add, Increment
        // and Decrement are built on it.
#if !WASM
        [Intrinsic]
#endif
        private static int ExchangeAdd(ref int location, int value)
        {
#if INTERRUPTS
            return (int)ZeroAtomicAdd32(Unsafe.AsPointer(ref location), (uint)value);
#elif WASM
            int original = location;
            location = original + value;
            return original;
#else
            return ExchangeAdd(ref location, value);
#endif
        }

#if !WASM
        [Intrinsic]
#endif
        private static long ExchangeAdd(ref long location, long value)
        {
#if INTERRUPTS
            return (long)ZeroAtomicAdd64(Unsafe.AsPointer(ref location), (ulong)value);
#elif WASM
            long original = location;
            location = original + value;
            return original;
#else
            return ExchangeAdd(ref location, value);
#endif
        }

        /// <summary>Adds and returns the new value.</summary>
        public static int Add(ref int location, int value) => ExchangeAdd(ref location, value) + value;
        public static long Add(ref long location, long value) => ExchangeAdd(ref location, value) + value;

        public static int Increment(ref int location) => Add(ref location, 1);
        public static long Increment(ref long location) => Add(ref location, 1);
        public static int Decrement(ref int location) => Add(ref location, -1);
        public static long Decrement(ref long location) => Add(ref location, -1);

        // Pointer-sized variables: the 32- or 64-bit operation, whichever fits.
        public static nint CompareExchange(ref nint location, nint value, nint comparand)
            => sizeof(nint) == 8
                ? (nint)CompareExchange(ref Unsafe.As<nint, long>(ref location), value, comparand)
                : CompareExchange(ref Unsafe.As<nint, int>(ref location), (int)value, (int)comparand);

        public static nint Exchange(ref nint location, nint value)
            => sizeof(nint) == 8
                ? (nint)Exchange(ref Unsafe.As<nint, long>(ref location), value)
                : Exchange(ref Unsafe.As<nint, int>(ref location), (int)value);

        /// <summary>
        /// A full barrier: no read or write moves across it, in the compiler
        /// or the processor. Also what a driver puts between filling a buffer
        /// and the register write that starts DMA or PIO on it: Board.Write
        /// keeps register writes in order, but orders no other memory.
        /// </summary>
#if !WASM
        [Intrinsic]
#endif
        public static void MemoryBarrier()
        {
#if INTERRUPTS
            // fence seq_cst (dmb) in place of the call: zero-bitcode's arm-ir.
            ZeroMemoryBarrier();
#elif !WASM
            MemoryBarrier();
#endif
        }

#if INTERRUPTS
        [DllImport("*"), SuppressGCTransition] private static extern void ZeroMemoryBarrier();
#endif
    }

    // Reading and writing a variable another thread may change, without the
    // compiler caching the value or reordering the access. Each goes through a
    // struct with a `volatile` field, which is what makes the compiler emit the
    // right instructions. C# doesn't allow volatile 64-bit fields, so those go
    // through the pointer-sized struct on 64-bit targets.
    //
    // With INTERRUPTS (the microcontrollers, where an interrupt handler
    // written in C# shares variables with the program it interrupts) each is
    // a call instead. NativeAOT-LLVM's code generator drops `volatile`: a loop
    // waiting for a handler to set a flag read the flag once and then spun for
    // ever. The build puts an atomic load with acquire ordering, or an atomic
    // store with release ordering, in place of each call (zero-bitcode's
    // arm-ir; lda and stl on the Pico 2's Cortex-M33), as .NET defines
    // Volatile: no read or write written after a Volatile.Read moves before
    // it, none written before a Volatile.Write moves after it. So data written
    // before a flag is there when a handler sees the flag. The 64-bit ones are
    // calls to functions that hold interrupts off, so they're never torn.
    // (Hardware registers are Board.Read and Write: volatile, unordered.)
    public static unsafe class Volatile
    {
#if INTERRUPTS
        [DllImport("*"), SuppressGCTransition] private static extern ulong ZeroVolatileRead64(void* location);
        [DllImport("*"), SuppressGCTransition] private static extern void ZeroVolatileWrite64(void* location, ulong value);
        [DllImport("*"), SuppressGCTransition] private static extern uint ZeroVolatileRead8(void* location);
        [DllImport("*"), SuppressGCTransition] private static extern uint ZeroVolatileRead16(void* location);
        [DllImport("*"), SuppressGCTransition] private static extern uint ZeroVolatileRead32(void* location);
        [DllImport("*"), SuppressGCTransition] private static extern void ZeroVolatileWrite8(void* location, uint value);
        [DllImport("*"), SuppressGCTransition] private static extern void ZeroVolatileWrite16(void* location, uint value);
        [DllImport("*"), SuppressGCTransition] private static extern void ZeroVolatileWrite32(void* location, uint value);

        public static bool Read(ref bool location) => ZeroVolatileRead8(Unsafe.AsPointer(ref location)) != 0;
        public static void Write(ref bool location, bool value) => ZeroVolatileWrite8(Unsafe.AsPointer(ref location), value ? 1u : 0u);

        public static byte Read(ref byte location) => (byte)ZeroVolatileRead8(Unsafe.AsPointer(ref location));
        public static void Write(ref byte location, byte value) => ZeroVolatileWrite8(Unsafe.AsPointer(ref location), value);

        public static sbyte Read(ref sbyte location) => (sbyte)ZeroVolatileRead8(Unsafe.AsPointer(ref location));
        public static void Write(ref sbyte location, sbyte value) => ZeroVolatileWrite8(Unsafe.AsPointer(ref location), (byte)value);

        public static short Read(ref short location) => (short)ZeroVolatileRead16(Unsafe.AsPointer(ref location));
        public static void Write(ref short location, short value) => ZeroVolatileWrite16(Unsafe.AsPointer(ref location), (ushort)value);

        public static ushort Read(ref ushort location) => (ushort)ZeroVolatileRead16(Unsafe.AsPointer(ref location));
        public static void Write(ref ushort location, ushort value) => ZeroVolatileWrite16(Unsafe.AsPointer(ref location), value);

        public static int Read(ref int location) => (int)ZeroVolatileRead32(Unsafe.AsPointer(ref location));
        public static void Write(ref int location, int value) => ZeroVolatileWrite32(Unsafe.AsPointer(ref location), (uint)value);

        public static uint Read(ref uint location) => ZeroVolatileRead32(Unsafe.AsPointer(ref location));
        public static void Write(ref uint location, uint value) => ZeroVolatileWrite32(Unsafe.AsPointer(ref location), value);

        // Pointers are 32 bits in the bitcode (the C64's are cut to 16 later).
        public static nint Read(ref nint location) => (nint)ZeroVolatileRead32(Unsafe.AsPointer(ref location));
        public static void Write(ref nint location, nint value) => ZeroVolatileWrite32(Unsafe.AsPointer(ref location), (uint)value);

        public static nuint Read(ref nuint location) => ZeroVolatileRead32(Unsafe.AsPointer(ref location));
        public static void Write(ref nuint location, nuint value) => ZeroVolatileWrite32(Unsafe.AsPointer(ref location), (uint)value);

        public static long Read(ref long location) => (long)ZeroVolatileRead64(Unsafe.AsPointer(ref location));
        public static void Write(ref long location, long value) => ZeroVolatileWrite64(Unsafe.AsPointer(ref location), (ulong)value);
#else
        private struct VolatileBoolean { public volatile bool Value; }
        private struct VolatileByte { public volatile byte Value; }
        private struct VolatileSByte { public volatile sbyte Value; }
        private struct VolatileInt16 { public volatile short Value; }
        private struct VolatileUInt16 { public volatile ushort Value; }
        private struct VolatileInt32 { public volatile int Value; }
        private struct VolatileUInt32 { public volatile uint Value; }

        public static bool Read(ref bool location) => Unsafe.As<bool, VolatileBoolean>(ref location).Value;
        public static void Write(ref bool location, bool value) => Unsafe.As<bool, VolatileBoolean>(ref location).Value = value;

        public static byte Read(ref byte location) => Unsafe.As<byte, VolatileByte>(ref location).Value;
        public static void Write(ref byte location, byte value) => Unsafe.As<byte, VolatileByte>(ref location).Value = value;

        public static sbyte Read(ref sbyte location) => Unsafe.As<sbyte, VolatileSByte>(ref location).Value;
        public static void Write(ref sbyte location, sbyte value) => Unsafe.As<sbyte, VolatileSByte>(ref location).Value = value;

        public static short Read(ref short location) => Unsafe.As<short, VolatileInt16>(ref location).Value;
        public static void Write(ref short location, short value) => Unsafe.As<short, VolatileInt16>(ref location).Value = value;

        public static ushort Read(ref ushort location) => Unsafe.As<ushort, VolatileUInt16>(ref location).Value;
        public static void Write(ref ushort location, ushort value) => Unsafe.As<ushort, VolatileUInt16>(ref location).Value = value;

        public static int Read(ref int location) => Unsafe.As<int, VolatileInt32>(ref location).Value;
        public static void Write(ref int location, int value) => Unsafe.As<int, VolatileInt32>(ref location).Value = value;

        public static uint Read(ref uint location) => Unsafe.As<uint, VolatileUInt32>(ref location).Value;
        public static void Write(ref uint location, uint value) => Unsafe.As<uint, VolatileUInt32>(ref location).Value = value;

        public static nint Read(ref nint location) => Unsafe.As<nint, VolatileIntPtr>(ref location).Value;
        public static void Write(ref nint location, nint value) => Unsafe.As<nint, VolatileIntPtr>(ref location).Value = value;

        public static nuint Read(ref nuint location) => Unsafe.As<nuint, VolatileUIntPtr>(ref location).Value;
        public static void Write(ref nuint location, nuint value) => Unsafe.As<nuint, VolatileUIntPtr>(ref location).Value = value;

        private struct VolatileIntPtr { public volatile nint Value; }
        private struct VolatileUIntPtr { public volatile nuint Value; }

        public static long Read(ref long location)
        {
            if (sizeof(nint) == 8)
                return Unsafe.As<long, VolatileIntPtr>(ref location).Value;
            long value = location; // 32-bit targets here are single-threaded
            return value;
        }

        public static void Write(ref long location, long value)
        {
            if (sizeof(nint) == 8)
                Unsafe.As<long, VolatileIntPtr>(ref location).Value = (nint)value;
            else
                location = value;
        }
#endif

        public static ulong Read(ref ulong location) => (ulong)Read(ref Unsafe.As<ulong, long>(ref location));
        public static void Write(ref ulong location, ulong value) => Write(ref Unsafe.As<ulong, long>(ref location), (long)value);
    }
}
