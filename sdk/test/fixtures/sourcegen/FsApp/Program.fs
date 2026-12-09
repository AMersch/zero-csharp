// The F# twin of App: the same generator, through the C# library the SDK
// builds for the project's generators.
module Program

open System

// docs:use-fs
Console.WriteLine(Day1Input.Sum)
let mutable squares = 0
for n in Day1Input.Numbers do
    squares <- squares + n * n
Console.WriteLine(squares)
// docs:end
