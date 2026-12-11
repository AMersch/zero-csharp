
// NativePtr, from dotnet/fsharp's nativeptr.fs (MIT): pointers, for interop
// and native libraries.
#nowarn "42" "3370"

namespace Microsoft.FSharp.NativeInterop

open Microsoft.FSharp.Core
open Microsoft.FSharp.Core.Operators

[<RequireQualifiedAccess>]
[<CompilationRepresentation(CompilationRepresentationFlags.ModuleSuffix)>]
module NativePtr =

    [<NoDynamicInvocation>]
    [<CompiledName("OfNativeIntInlined")>]
    let inline ofNativeInt<'T when 'T: unmanaged> (address: nativeint) = (# "" address : nativeptr<'T> #)

    [<NoDynamicInvocation>]
    [<CompiledName("ToNativeIntInlined")>]
    let inline toNativeInt<'T when 'T: unmanaged> (address: nativeptr<'T>) = (# "" address : nativeint #)

    [<NoDynamicInvocation>]
    [<CompiledName("OfVoidPtrInlined")>]
    let inline ofVoidPtr<'T when 'T: unmanaged> (address: voidptr) = (# "" address : nativeptr<'T> #)

    [<NoDynamicInvocation>]
    [<CompiledName("ToVoidPtrInlined")>]
    let inline toVoidPtr<'T when 'T: unmanaged> (address: nativeptr<'T>) = (# "" address : voidptr #)

    [<NoDynamicInvocation>]
    [<CompiledName("OfILSigPtrInlined")>]
    let inline ofILSigPtr<'T when 'T: unmanaged> (address: ilsigptr<'T>) = (# "" address : nativeptr<'T> #)

    [<NoDynamicInvocation>]
    [<CompiledName("ToILSigPtrInlined")>]
    let inline toILSigPtr<'T when 'T: unmanaged> (address: nativeptr<'T>) = (# "" address : ilsigptr<'T> #)

    [<NoDynamicInvocation>]
    [<CompiledName("ToByRefInlined")>]
    let inline toByRef<'T when 'T: unmanaged> (address: nativeptr<'T>) : byref<'T> = (# "" address : 'T byref  #)

    [<NoDynamicInvocation>]
    [<CompiledName("AddPointerInlined")>]
    let inline add<'T when 'T: unmanaged> (address: nativeptr<'T>) (index: int) : nativeptr<'T> = toNativeInt address + nativeint index * (# "sizeof !0" type('T) : nativeint #) |> ofNativeInt

    [<NoDynamicInvocation>]
    [<CompiledName("GetPointerInlined")>]
    let inline get<'T when 'T: unmanaged> (address: nativeptr<'T>) index = (# "ldobj !0" type('T) (add address index) : 'T #)

    [<NoDynamicInvocation>]
    [<CompiledName("SetPointerInlined")>]
    let inline set<'T when 'T: unmanaged> (address: nativeptr<'T>) index (value: 'T) = (# "stobj !0" type('T) (add address index) value #)

    [<NoDynamicInvocation>]
    [<CompiledName("ReadPointerInlined")>]
    let inline read<'T when 'T: unmanaged> (address: nativeptr<'T>) = (# "ldobj !0" type('T) address : 'T #)

    [<NoDynamicInvocation>]
    [<CompiledName("WritePointerInlined")>]
    let inline write<'T when 'T: unmanaged> (address: nativeptr<'T>) (value : 'T) = (# "stobj !0" type('T) address value #)

    [<NoDynamicInvocation>]
    [<CompiledName("StackAllocate")>]
    let inline stackalloc<'T when 'T: unmanaged> (count: int) : nativeptr<'T> = (# "localloc" (count * sizeof<'T>) : nativeptr<'T> #)

    [<NoDynamicInvocation>]
    [<CompiledName("NullPointer")>]
    let inline nullPtr<'T when 'T : unmanaged> : nativeptr<'T> = (# "" 0n : nativeptr<'T> #)

    [<NoDynamicInvocation>]
    [<CompiledName("IsNullPointer")>]
    let inline isNullPtr<'T when 'T: unmanaged> (address: nativeptr<'T>) = (# "ceq" nullPtr<'T> address : bool #)

    [<NoDynamicInvocation>]
    [<CompiledName("ClearPointerInlined")>]
    let inline clear<'T when 'T: unmanaged> (address: nativeptr<'T>) = (# "initobj !0" type('T) address #)

    [<NoDynamicInvocation>]
    [<CompiledName("InitializeBlockInlined")>]
    let inline initBlock<'T when 'T: unmanaged> (address: nativeptr<'T>) (value: byte) (count: uint32) = (# "initblk" address value count #)

    [<NoDynamicInvocation>]
    [<CompiledName("CopyPointerInlined")>]
    let inline copy<'T when 'T: unmanaged> (destination: nativeptr<'T>) (source: nativeptr<'T>) = (# "cpobj !0" type('T) destination source #)

    [<NoDynamicInvocation>]
    [<CompiledName("CopyBlockInlined")>]
    let inline copyBlock<'T when 'T: unmanaged> (destination: nativeptr<'T>) (source: nativeptr<'T>) (count: int) = (# "cpblk" destination source (count * sizeof<'T>) #)
