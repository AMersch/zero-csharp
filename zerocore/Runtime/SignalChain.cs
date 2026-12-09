// Passing a signal on to the handler that was set before this program's own,
// as the system would have called it: for zerocore/Runtime/Faults.cs (a
// Catch.Run's null references) and lib/ArenaGuard.cs (guard pages).
//
// The system calls a handler with its sa_mask's signals blocked, and puts
// SIG_DFL back first if its flags have SA_RESETHAND. A handler called from
// another gets neither unless the caller does them, so this does: it blocks
// the saved action's mask for the call (and puts the thread's mask back
// after), and with SA_RESETHAND makes the saved action SIG_DFL first, so the
// next signal goes to the system instead of to that handler again.
//
// Before, the system's own action (SIG_DFL): put back, and the signal sent
// again, to this thread. It arrives once the handler returns and ends the
// program, whether the processor made it (the instruction would fault again
// too) or kill sent it (which nothing would repeat). None (SIG_IGN): a fault
// gets it back and happens again; a signal sent is dropped, and this
// program's handler stays. (macOS gives a signal sent with kill or raise the
// same si_code as a fault, SEGV_ACCERR, with address 0: there it's taken
// for a fault.)
//
// Only Linux, Android and macOS call this; the other targets' runtimes have
// stubs of the two C functions it imports. dotnet/ZeroLib compiles it too,
// for lib/ArenaGuard.cs on .NET.

using System.Runtime.InteropServices;

namespace System.Runtime
{
    // Written for both of the compiler's memory safety rules: zerocore's
    // older ones and lib/'s (dotnet/ZeroLib compiles this file with lib/).
    internal static class SignalChain
    {
        // The three layouts of struct sigaction and siginfo_t.
        internal const int Glibc = 0, MacOS = 1, Bionic = 2;

        [DllImport("libc"), SuppressGCTransition]
        private static unsafe extern int sigaction(int signal, void* action, void* previous);

        [DllImport("libc"), SuppressGCTransition]
        private static unsafe extern int pthread_sigmask(int how, void* set, void* previous);

        [DllImport("libc"), SuppressGCTransition]
        private static unsafe extern int raise(int signal);

        // Whether the signal was sent (kill, raise, sigqueue) rather than made
        // by the processor: si_code, 8 bytes into siginfo_t, is 0 or below.
        // Linux and Android only: macOS reports a fault's code for both.
        internal static unsafe bool Sent(byte* information, int layout)
        {
            // SAFETY: information is the siginfo_t the system passed.
            unsafe { return layout != MacOS && *(int*)(information + 8) <= 0; }
        }

        // previous: the struct sigaction saved when this program's handler
        // was set, in the layout given.
        internal static unsafe void PassOn(int signal, byte* information, void* context, byte* previous, int layout)
        {
            bool mac = layout == MacOS;
            // { handler; mask; flags } on macOS (a 4-byte mask), glibc (128
            // bytes); bionic, 64-bit: { flags; handler; mask (8 bytes) }.
            int handlerAt = layout == Bionic ? 8 : 0;
            int maskAt = layout == Bionic ? 16 : 8;
            int flagsAt = mac ? 12 : layout == Bionic ? 0 : 136;
            int infoFlag = mac ? 0x40 : 4;                        // SA_SIGINFO
            int resetFlag = mac ? 4 : unchecked((int)0x80000000); // SA_RESETHAND
            int block = mac ? 1 : 0, setMask = mac ? 3 : 2;       // SIG_BLOCK, SIG_SETMASK
            // SAFETY: previous holds a whole struct sigaction of this layout,
            // and mask more than any system's sigset_t (glibc's, 128 bytes).
            unsafe
            {
                void* handler = *(void**)(previous + handlerAt);
                int flags = *(int*)(previous + flagsAt);
                if (handler == null)
                {
                    sigaction(signal, previous, null);
                    raise(signal);
                    return;
                }
                if ((nuint)handler == 1)
                {
                    if (!Sent(information, layout))
                        sigaction(signal, previous, null);
                    return;
                }
                if ((flags & resetFlag) != 0)
                {
                    // As the system resets it: from now on, SIG_DFL.
                    *(void**)(previous + handlerAt) = null;
                    *(int*)(previous + flagsAt) = 0;
                }
                byte* mask = stackalloc byte[128];
                int blocked = pthread_sigmask(block, previous + maskAt, mask);
                if ((flags & infoFlag) != 0)
                    ((delegate* unmanaged<int, byte*, void*, void>)handler)(signal, information, context);
                else
                    ((delegate* unmanaged<int, void>)handler)(signal);
                if (blocked == 0)
                    pthread_sigmask(setMask, mask, null);
            }
        }
    }
}
