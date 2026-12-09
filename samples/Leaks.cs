// Test: the leak report (built with --feature Zero.LeakReport=true; in a
// project, <ZeroLeakReport>true</ZeroLeakReport>, on in Debug builds). When
// Main returns, the program lists on stderr what it left behind more than
// once from the same place: arenas never destroyed, object scopes never
// disposed, NativeMemory blocks never freed, each with where it was made.
// What it kept once on purpose (an arena for the whole program, a buffer)
// isn't listed.
// Build: ./build.sh Leaks

using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace LeaksSample;

public static class Program
{
    // Kept until the program ends, on purpose: not reported.
    static Arena s_forever;
    static nint s_buffer;

    // A request handler that forgets to destroy its arena: one lost per call.
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void HandleRequest(int number)
    {
        Arena arena = Arena.Create(name: "request");
        arena.Alloc(64);
    }

    // One that does it right.
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void HandleRequestRight(int number)
    {
        Arena arena = Arena.Create(name: "request");
        arena.Alloc(64);
        unsafe { arena.Destroy(); } // SAFETY: nothing points into it
    }

    // Native blocks: one lost per call (grown by Realloc first, which keeps
    // it listed at its new address and size).
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Parse()
    {
        unsafe
        {
            // SAFETY: 40 bytes, the first written.
            byte* block = (byte*)NativeMemory.Alloc(16);
            block = (byte*)NativeMemory.Realloc(block, 40);
            block[0] = 1;
        }
    }

    // Freed: not listed, aligned or not.
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void ParseRight()
    {
        unsafe
        {
            // SAFETY: each block freed once, by its own kind of free.
            void* block = NativeMemory.AllocZeroed(16);
            NativeMemory.Free(block);
            void* aligned = NativeMemory.AlignedAlloc(100, 64);
            aligned = NativeMemory.AlignedRealloc(aligned, 200, 64);
            NativeMemory.AlignedFree(aligned);
        }
    }

    // Blocks from Marshal, lost too: listed where the program called it.
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Interop()
    {
        nint block = Marshal.AllocHGlobal(24);
    }

    // A string each, kept by two different functions: once per place, so
    // not reported. (Not the same code: the linker would fold them.)
    [MethodImpl(MethodImplOptions.NoInlining)]
    static nint KeepName() => Marshal.StringToCoTaskMemUTF8("name");

    [MethodImpl(MethodImplOptions.NoInlining)]
    static nint KeepTitle() => Marshal.StringToCoTaskMemUTF8("a title");

    // One scope each, left open by two different functions: once per place,
    // so not reported.
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void OpenHere(Arena arena)
    {
        // SAFETY: the arena lives until the program ends.
        unsafe { arena.OpenObjectScope(); }
    }

    // Not the same code as OpenHere: the linker would fold the two into
    // one function, at one address, and the report would see one place.
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void OpenThere(Arena arena)
    {
        arena.Alloc(1);
        // SAFETY: as above.
        unsafe { arena.OpenObjectScope(); }
    }

    // An object scope left open: the objects made after it go on into its
    // arena, and nothing puts the previous allocator back.
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void OpenAndForget(Arena arena)
    {
        // SAFETY: the arena lives until the program ends.
        unsafe { arena.AllocateObjectsHere(); }
    }

    public static int Main()
    {
        s_forever = Arena.Create(name: "forever");
        unsafe { s_buffer = (nint)NativeMemory.Alloc(256); } // SAFETY: kept until the end
        Arena kept = Arena.Create(name: "kept by Main");
        kept.Alloc(8);

        for (int i = 0; i < 3; i++)
            HandleRequest(i);
        for (int i = 0; i < 5; i++)
            HandleRequestRight(i);
        for (int i = 0; i < 4; i++)
            Parse();
        for (int i = 0; i < 4; i++)
            ParseRight();
        for (int i = 0; i < 2; i++)
            Interop();
        nint name = KeepName(), title = KeepTitle();

        // A scope disposed, then four left open: two from one place
        // (OpenAndForget), reported, and one each from OpenHere and
        // OpenThere, not reported.
        unsafe { using (s_forever.OpenObjectScope()) { } } // SAFETY: nothing made inside
        Console.WriteLine("Done: the report follows on stderr.");
        OpenAndForget(s_forever);
        OpenAndForget(s_forever);
        OpenHere(s_forever);
        OpenThere(s_forever);
        return 0;
    }
}
