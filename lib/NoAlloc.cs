// [NoAlloc] and [NoLock]: lib/'s copies of zerocore's (internal there), for
// scripts/no-alloc, which matches them by name. A method marked must not
// allocate (malloc, new, box) or wait for a lock, through anything it calls:
// one an interrupt or a signal can run in the middle of malloc or of a
// lock's holder. Interrupt handlers (Interrupts.Attach, Board.StartTicks)
// are checked as if marked with both.

using System;

[AttributeUsage(AttributeTargets.Method)]
internal sealed class NoAllocAttribute : Attribute { }

[AttributeUsage(AttributeTargets.Method)]
internal sealed class NoLockAttribute : Attribute { }
