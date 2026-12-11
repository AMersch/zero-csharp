// [ScopeSafe]: a static or instance field whose stores outside a constructor
// are fine without ObjectAllocator.Lasting(), and why. The SDK's warning
// ZERO025 (a static filled outside a static constructor) reads it in
// programs and libraries; scripts/static-stores reads it, and zerocore's
// internal copy, in zerocore and lib/ (matched by name).
//
//   [ScopeSafe("a JsonReadState lives for one Deserialize call", nameof(Grow))]
//   private string[] _names = new string[8];

using System;

/// <summary>
/// Says that the methods named may fill this field outside a (static)
/// constructor without <c>ObjectAllocator.Lasting()</c>, because what they
/// store can't come from an object scope that ends before the field does:
/// <paramref name="why"/> says why. The SDK then doesn't warn about those
/// stores (ZERO025). A store from any other method is still reported, and so
/// is a method named that no longer stores to the field.
/// </summary>
/// <example><code>
/// [ScopeSafe("the program's own writer, passed in", nameof(SetLog))]
/// static TextWriter s_log;
/// </code></example>
[AttributeUsage(AttributeTargets.Field)]
public sealed class ScopeSafeAttribute : Attribute
{
    /// <summary>The reason, and the methods (by <c>nameof</c>) whose stores it covers.</summary>
    public ScopeSafeAttribute(string why, params string[] methods) { }
}
