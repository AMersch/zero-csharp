// [ScopeSafe]: lib/'s copy of zerocore's ScopeSafeAttribute (which is
// internal there), for scripts/static-stores, which matches it by name.
//
//   [ScopeSafe("a JsonReadState lives for one Deserialize call", nameof(Add))]
//   List<string> _names;
//
// A field that the methods named may fill after construction (a static:
// outside the static constructor) without ObjectAllocator.Lasting() or the
// owner's home allocator, because what they store can't outlive the scope it
// was made in: why says why. The check still reports a store from any other
// method, and a method named that no longer stores to the field.

using System;

[AttributeUsage(AttributeTargets.Field)]
internal sealed class ScopeSafeAttribute : Attribute
{
    public ScopeSafeAttribute(string why, params string[] methods) { }
}
