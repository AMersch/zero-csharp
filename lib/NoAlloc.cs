// [NoAlloc] and [NoLock], for programs and for lib/ itself (zerocore has
// internal copies of its own): scripts/no-alloc, which checks lib/, and the
// SDK's warning ZERO027, which checks programs, match them by name.

using System;

/// <summary>
/// The method must not allocate (new, a boxed value, an array, malloc), in
/// its own code or anything it calls: an interrupt or a signal can run it in
/// the middle of malloc, which the allocation would corrupt. Checked at
/// build time on every target but .NET (warning ZERO027), against the
/// target's own zerocore; a library's against every target's.
/// Interrupt handlers (Interrupts.Attach, Board.StartTicks, Pin.OnChange)
/// are checked as if marked with this and [NoLock].
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class NoAllocAttribute : Attribute { }

/// <summary>
/// The method must not wait for a lock (lock, Monitor, SemaphoreSlim, a
/// spin lock, a sleep), in its own code or anything it calls: if the code
/// an interrupt or a signal stopped holds that lock, it waits forever.
/// Checked at build time as [NoAlloc] is (warning ZERO027).
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class NoLockAttribute : Attribute { }
