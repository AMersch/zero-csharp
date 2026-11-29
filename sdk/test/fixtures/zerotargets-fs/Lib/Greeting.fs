module Greeting

let hello (name: string) =
#if ZERO_DOTNET
    "hello " + name + " on .NET"
#else
    "hello " + name + " on zero"
#endif
