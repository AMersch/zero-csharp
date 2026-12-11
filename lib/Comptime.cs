// [Comptime] on a class or struct: its static fields are worked out while
// the program is compiled, and the build fails if they can't be.
//
//   [Comptime]
//   static class Squares
//   {
//       public static readonly int[] Table = Make();
//       static int[] Make()
//       {
//           var t = new int[256];
//           for (int i = 0; i < t.Length; i++) t[i] = i * i;
//           return t;
//       }
//   }
//
// The native compiler (ILC) runs a type's static constructor while it
// compiles, when it can, and stores the statics it filled in as data: the
// program starts with them in place, runs no code for them, and the table
// above takes no heap. When it can't, it compiles the static constructor and
// says nothing, and the code runs the first time the type is used. With
// [Comptime], the SDK reports that as ZERO017 (in Sdk.targets'
// ZeroNativeBuild, ZeroC64Build and ZeroArmBuild) instead.
//
// ILC's interpreter stops at ^, >>, >>> and ~, arrays of references
// (string[]), formatting, native calls, pointers, an array element's address
// (ref t[i], &t[i], fixed; a Span<T> over the array works), an array another
// type's static constructor made (Other.Table[i], its Length, a span over
// it; a ReadOnlySpan<T> property of that type works), try/finally,
// recursion, more than 100,000 IL instructions, and arrays of more than
// 8,192 elements. The instruction count is per type and includes the static
// constructors of the types it reads, which ILC runs again inside this one
// (TypePreinit's TryGetNestedPreinitResult doesn't reset the counter). Each
// element read from a span is a call it counts, about 35 instructions in a
// simple loop, so a few thousand reads run out; an array a method returns
// new costs a few per read, up to its 8,192 elements. For
// another type's array's Length, ILC says only "Invalid IL or CLR metadata"
// (its ldlen handles no such array). ZERO017 says what each reason means and
// quotes ILC's own words (bflat --verbose). Within that, loops, calls, arrays
// of numbers and structs, lambdas and string literals are fine.
//
// Checked in SDK builds on every native target: where bflat compiles, from
// its map and verbose output, in optimized builds (Release; ILC runs nothing
// while compiling unoptimized code, so Debug isn't checked there); on the
// C64 and the microcontrollers, which NativeAOT-LLVM compiles always
// optimized, in Debug too, from the linked program's symbols and
// NativeAOT-LLVM's verbose output (zero-bitcode's ilc.log). build.sh doesn't check it. In F# ([<Comptime>]) a type with
// static values always fails: fsc sets them from its file's startup class,
// which stores into other types' statics, and ILC won't run that. On .NET
// the attribute does nothing.
[System.AttributeUsage(System.AttributeTargets.Class | System.AttributeTargets.Struct,
    Inherited = false)]
public sealed class ComptimeAttribute : System.Attribute
{
}
