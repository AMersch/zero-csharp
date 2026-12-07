using System;
using System.Collections.Generic;
using System.Runtime;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

public static class Program
{
    static int s_never;
    static int s_checksum;
    static byte[] s_lasting;
    static byte[] s_first;
    static byte[] s_second;

    [MethodImpl(MethodImplOptions.NoInlining)]
    static int Consume(byte[] bytes) => bytes.Length + bytes[0];

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void FirstSite()
    {
        byte[] bytes = new byte[101 + s_never];
        s_first = bytes;
        bytes[0] = 1;
        Interlocked.Add(ref s_checksum, bytes.Length + bytes[0]);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void SecondSite()
    {
        byte[] bytes = new byte[257 + s_never];
        s_second = bytes;
        bytes[0] = 2;
        Interlocked.Add(ref s_checksum, bytes.Length + bytes[0]);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void LastingSite()
    {
        using (ObjectAllocator.Lasting())
            s_lasting = new byte[503 + s_never];
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void FreedArrays()
    {
        var list = new List<int>();
        for (int i = 0; i < 8192; i++)
            list.Add(i);
        s_checksum += list[8191];
        list.Clear();
        list.TrimExcess();
    }

    [DllImport("libc")]
    static unsafe extern int pthread_create(nint* thread, void* attributes,
        delegate* unmanaged<void*, void*> start, void* argument);

    [DllImport("libc")]
    static unsafe extern int pthread_join(nint thread, void** result);

    [UnmanagedCallersOnly]
    static unsafe void* OnThread(void* unused)
    {
        for (int i = 0; i < 64 + s_never; i++)
        {
            FirstSite();
            SecondSite();
        }
        return null;
    }

    static bool Threads()
    {
        // SAFETY: both callbacks finish before this method returns.
        unsafe
        {
            nint first, second;
            if (pthread_create(&first, null, &OnThread, null) != 0)
                return false;
            if (pthread_create(&second, null, &OnThread, null) != 0)
            {
                pthread_join(first, null);
                return false;
            }
            return pthread_join(first, null) == 0 &&
                pthread_join(second, null) == 0;
        }
    }

    public static int Main(string[] args)
    {
        char mode = args.Length == 0 ? '1' : args[0][0];
        FreedArrays();
        long added = 0;
        Arena arena = Arena.Create(32768);
        Arena.ObjectScope objects;
        // SAFETY: scoped objects stay inside the block; Lasting escapes it.
        unsafe { objects = arena.OpenObjectScope(); }
        using (objects)
        {
            byte[] scoped = new byte[8192 + s_never];
            scoped[0] = 3;
            s_checksum += Consume(scoped);
            if (mode != '0')
            {
                long before = GC.GetTotalAllocatedBytes();
                LastingSite();
                added = GC.GetTotalAllocatedBytes() - before;
            }
        }
        unsafe { arena.Destroy(); }
        if (mode != '0')
        {
            long before = GC.GetTotalAllocatedBytes();
            for (int i = 0; i < 3 + s_never; i++)
                FirstSite();
            SecondSite();
            if (mode == '3' && !Threads())
                return 1;
            added += GC.GetTotalAllocatedBytes() - before;
        }
        Out.Write("added bytes: ");
        Out.Write(added);
        Out.Line();
        if (mode != '0' && (s_first[0] != 1 || s_second[0] != 2))
            return 1;
        if (mode == '2')
            Environment.Exit(23);
        return s_checksum == 0 ? 1 : 0;
    }
}
