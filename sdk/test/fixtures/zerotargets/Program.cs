// One source for every target; ZERO_DOTNET marks the build for .NET, a
// framework of its own. The native targets share one compile.
#if ZERO_DOTNET
System.Console.WriteLine("on .NET");
#else
System.Console.WriteLine("on zero");
#endif
