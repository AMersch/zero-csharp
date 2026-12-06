// One source for every target; ZERO_DOTNET marks the build for .NET, a
// framework of its own. The native targets share one compile. ZERO is set
// in both: what a file shared with a plain .NET project checks.
#if !ZERO
#error ZERO isn't defined in a ZeroCSharp.Sdk build
#endif
#if ZERO_DOTNET
System.Console.WriteLine("on .NET");
#else
System.Console.WriteLine("on zero");
#endif
