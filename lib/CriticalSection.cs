// Code that no interrupt handler and no other core may run in the middle of,
// on a microcontroller: interrupts held off on this core, and a lock the
// other core waits for. Only for programs built with ./build.sh --pico2 or
// --r4 (arm/runtime.c).
//
//   static readonly CriticalSection s_lock = new();   // in a static field
//   using (s_lock.EnterScope())
//   {
//       s_head = ...; s_count++;                       // both, or neither
//   }
//
// EnterScope is .NET's word (System.Threading.Lock.EnterScope). Keep the
// inside short: every interrupt on this core waits for it, and the other
// core spins. Entering the same section again inside it, on the same core,
// stops the program: it would wait for itself forever. A handler may enter
// it too (it can't come while this core holds it).
//
// The lock between the cores is a word changed with exclusive loads and
// stores (Interlocked.CompareExchange), not one of the RP2350's hardware
// spinlocks: erratum RP2350-E2 lets some SIO writes release those.

using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace Hardware;

/// <summary>A lock against interrupt handlers on this core and code on the other.</summary>
public sealed class CriticalSection
{
    [DllImport("libc")] static safe extern uint zero_irq_save();
    [DllImport("libc")] static safe extern void zero_irq_restore(uint primask);
    [DllImport("libc")] static safe extern int zero_core_number();

    // 0: free; otherwise the holding core's number + 1.
    int _owner;

    /// <summary>
    /// Holds interrupts off on this core and waits for the other core to
    /// leave; the returned scope's Dispose (the end of the using) lets go.
    /// </summary>
    public Scope EnterScope()
    {
        uint saved = zero_irq_save();
        int me = zero_core_number() + 1;
        if (Volatile.Read(ref _owner) == me)
        {
            zero_irq_restore(saved);
            throw new InvalidOperationException("This core is already inside the critical section: it would wait for itself.");
        }
        while (Interlocked.CompareExchange(ref _owner, me, 0) != 0) { }
        return new Scope(this, saved);
    }

    /// <summary>Whether this core is inside the section now.</summary>
    public bool IsHeldByCurrentCore => Volatile.Read(ref _owner) == zero_core_number() + 1;

    /// <summary>A held critical section: Dispose lets it go.</summary>
    public ref struct Scope
    {
        readonly CriticalSection _section;
        readonly uint _saved;
        bool _done;

        internal Scope(CriticalSection section, uint saved)
        {
            _section = section;
            _saved = saved;
            _done = false;
        }

        /// <summary>Lets the other core in, and interrupts back as they were.</summary>
        public void Dispose()
        {
            if (_done)
                return;
            _done = true;
            // A release: what was written inside is there before the next
            // holder's acquire sees the lock free.
            Volatile.Write(ref _section._owner, 0);
            zero_irq_restore(_saved);
        }
    }
}
