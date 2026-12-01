// The F# twin of SmallConsoleError.cs, for the docs' F# tab: standard
// output and standard error, through printfn and eprintfn and through
// Console.Error. The SDK tests compare its standard output with
// tests/expected/SmallConsoleError.fs.txt.
open System

let skipped = 2

// docs:error
// The program's output goes to standard output; messages about
// how it went, to standard error, which a pipe or a > leaves on
// the terminal.
printfn "out 0: the results"
eprintfn "err 0: lines skipped: %d" skipped
// docs:end

Console.Error.Write("err 1: Console.Error, ")
Console.Error.WriteLine(skipped)
Console.Out.WriteLine("out 1: Console.Out")
