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
// ZeroNativeBuild) instead.
//
// ILC's interpreter stops at ^, >> and ~, after 100,000 IL instructions, at an
// array of more than 8,192 elements, and at what it can't follow: pointers,
// native calls, statics of a type it didn't work out. Within that, loops,
// calls, arrays, structs and strings are fine.
//
// Checked in optimized SDK builds (Release; ILC runs nothing while
// compiling unoptimized code, so Debug isn't checked) of C# programs, on the
// targets bflat compiles itself: not the C64 and the microcontrollers, which
// NativeAOT-LLVM compiles. F# gets a warning that it isn't checked: fsc runs
// a file's static values in one static constructor of its own, not the
// type's. Elsewhere, and on .NET, the attribute does nothing.
[System.AttributeUsage(System.AttributeTargets.Class | System.AttributeTargets.Struct,
    Inherited = false)]
public sealed class ComptimeAttribute : System.Attribute
{
}
