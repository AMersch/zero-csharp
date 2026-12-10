// ZERO025 in F#: a module's `let mutable` or a class's `static let mutable`
// filled outside module initialization. Each line that must warn says so.
module Caches

let mutable units: string[] = null
let mutable kept: string[] = null
[<ScopeSafe("the program's own names, passed in", "setNames")>]
let mutable names: string[] = null
let fromInitialization = [| "a" |]

let unitOf (power: int) =
    if isNull units then
        units <- [| "B"; "KB" |] // warns
    units[power]

let keptOf (i: int) =
    if isNull kept then
        use _ = System.Runtime.ObjectAllocator.Lasting()
        kept <- [| "x" |]
    kept[i] + fromInitialization[0]

let setNames (given: string[]) = names <- given

let clear () = units <- null

// In closures: the store is the function's around them.
let mutable trail = ""
[<ScopeSafe("a log of this program, which opens no object scope", "noteAll")>]
let mutable notes = ""

let addAll (items: string list) =
    items |> List.iter (fun x -> trail <- trail + x) // warns

let noteAll (items: string list) =
    items |> List.iter (fun x -> notes <- notes + x)

type Table() =
    static let mutable rows: string[] = null
    static member Rows() =
        if isNull rows then
            rows <- [| "r" |] // warns
        rows
