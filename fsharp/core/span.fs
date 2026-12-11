#nowarn "9"

namespace Microsoft.FSharp.Core

open System
open System.Runtime.InteropServices
open Microsoft.FSharp.NativeInterop

[<AutoOpen>]
module ZeroSpanHelpers =

    [<RequireQualifiedAccess>]
    module Span =

        /// Allocate a span on the caller's stack. Do not return it or let it
        /// outlive the caller; use only for small, bounded allocations.
        /// Bind it with a let of its own, not inside another call's
        /// arguments: F# 10 leaves the earlier arguments on the stack under
        /// the localloc, which is invalid IL (F# 11 does not).
        [<NoDynamicInvocation>]
        let inline stackalloc<'T when 'T : unmanaged> (count: int) : Span<'T> =
            if count < 0 then raise (ArgumentOutOfRangeException("count"))
            if count > Int32.MaxValue / sizeof<'T> then raise (OverflowException())
            let bytes = count * sizeof<'T>
            if int (unativeint bytes) <> bytes then raise (OverflowException())
            Span<'T>(NativePtr.toVoidPtr (NativePtr.stackalloc<'T> count), count)

        /// A read-only view over the same elements.
        let inline asReadOnly<'T> (span: Span<'T>) : ReadOnlySpan<'T> =
            Span<'T>.op_Implicit span

        /// Reinterpret a span as whole elements of another value type.
        /// The memory must be aligned for the destination type on platforms
        /// that require alignment. Types containing references are rejected.
        let inline cast<'T, 'U when 'T : struct and 'T : (new : unit -> 'T) and 'T :> ValueType
                                    and 'U : struct and 'U : (new : unit -> 'U) and 'U :> ValueType>
            (span: Span<'T>) : Span<'U> =
            MemoryMarshal.Cast<'T, 'U>(span)

        /// Reinterpret a read-only span without making it writable.
        let inline castReadOnly<'T, 'U when 'T : struct and 'T : (new : unit -> 'T) and 'T :> ValueType
                                            and 'U : struct and 'U : (new : unit -> 'U) and 'U :> ValueType>
            (span: ReadOnlySpan<'T>) : ReadOnlySpan<'U> =
            MemoryMarshal.Cast<'T, 'U>(span)

[<assembly: AutoOpen("Microsoft.FSharp.Core.ZeroSpanHelpers")>]
do ()
