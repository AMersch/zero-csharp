// Example: a language model on the Commodore 64, in F#. Type the start of a
// story and the model goes on with it, a token at a time; an empty line lets
// it begin one of its own. Or, with the other model, ask it a question.
//
// The models have about 260,000 parameters each: stories260K, trained on
// children's stories, and answers260K, trained on questions (answers/). One
// is in an REU: Model.fs says how it runs in integers only, and tool/ makes
// the REU image and checks the C64's arithmetic on the host. The image also
// holds what differs between the two for this program: the greeting, what
// to add to a typed line ("\n" ends a question), the temperature.
// Build and run: samples/C64Llm/README.md.
//
// A line like /20 sets how many tokens a story has at most, the prompt's
// included (default: 128, all the model can hold). Each story starts afresh.
//
// The story model doesn't always take the likeliest token: it draws one by
// its probability (Machine.classify), so the same start tells other stories.
// After a story the program says the seed its random numbers started from;
// /s42 makes the next story start from 42, which tells that story again
// (and the host tool's run with that seed tells it too). The answer model
// takes the likeliest token, always.
//
// The unions here are structs: a value of one lives in registers and on the
// stack, never on the heap, which on a C64 has a few KB to spare. The
// functions that make one are inline, so the compiler sees each value made
// and matched in the same place and keeps only the branch it takes. (Not
// inline, the "/20" pattern alone was 900 bytes of 6502 code.)
module Llm64.Program

open System
open FSharp.NativeInterop
open Llm64.Machine
open Llm64.Model

#nowarn "9" // native pointers (Machine.fs says why)

[<Literal>]
let LineLength = 40

/// The token that starts a story, and ends one when the model says it.
[<Literal>]
let Bos = 1

// The program's buffers, after the model's in the RAM under the KERNAL ROM:
// a typed line, its bytes (and the image's suffix), its tokens, and a
// token's text.
[<Literal>]
let private Line = Layout.End

[<Literal>]
let private Text = Line + LineLength * 2

[<Literal>]
let private Ids = Text + LineLength + Image.SuffixMost

[<Literal>]
let private Piece = Ids + (LineLength + Image.SuffixMost + 2) * 4

/// The next story's seed, which /s sets (-1: one from the clock). In memory,
/// not passed from function to function: arguments the 6502 has to keep
/// across the model's calls cost code.
[<Literal>]
let private Seed = Piece + 32

/// A byte on its way out.
[<Literal>]
let private One = Seed + 4

/// The greeting, from the image.
[<Literal>]
let private Greeting = One + 1

let line: nativeptr<char> = high Line
let text: nativeptr<byte> = high Text
let ids: nativeptr<int> = high Ids
let piece: nativeptr<byte> = high Piece
let nextSeed: nativeptr<int> = high Seed
let one: nativeptr<byte> = high One
let greeting: nativeptr<byte> = high Greeting

// The program prints only ASCII, so it writes bytes as they are: Console.Write,
// of a string or of a char, converts UTF-16 to UTF-8 on the way, which takes
// 1 KB of 6502 code. Out keeps what is written until the next Out.Flush, a
// full buffer, a read from the keyboard or the end of the program.

/// The length bytes at p.
let inline write (p: nativeptr<byte>) (length: int) =
    Out.WriteUtf8(ReadOnlySpan<byte>(NativePtr.toVoidPtr p, length))

let put (b: byte) =
    set one 0 b
    write one 1

/// Copies the text in field i of the image (a length byte, then the bytes)
/// to p; returns its length. Not inlined: the two REU copies would be
/// copied into each caller.
[<System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)>]
let textOf i (p: nativeptr<byte>) =
    let at = Llm.address i
    fetch at p 1
    let n = int (get p 0)
    // (The REU copies 64 KB when asked for 0 bytes.)
    if n > 0 then fetch (at +. 1) p n
    n

let print (s: string) =
    for c in s do
        put (byte c)

/// n (0 or more) in decimal. Console.Write(n) would bring in .NET's number
/// formatting, 1.7 KB of 6502 code for the three numbers this prints.
let rec printNumber (n: int) =
    if n >= 10 then printNumber (n / 10)
    put (byte (int '0'B + n % 10))

// ---- what a typed line asks for ---------------------------------------------

/// A line typed at the prompt.
[<Struct>]
type Command =
    /// The input is over.
    | Quit
    | TooLong
    /// "/20": stories of 20 tokens at most (key 0); "/s42": the next
    /// story's seed. (value -1: no number, which just shows the limit.)
    | Setting of key: byte * value: int
    /// A story's start (length bytes in text; none: the model's own start).
    | Story of length: int

[<return: Struct>]
let inline (|Digit|_|) (c: byte) =
    if c >= '0'B && c <= '9'B then ValueSome(int (c - '0'B)) else ValueNone

/// A line of length bytes in text that starts with "/": the letter after
/// it if there is one (or 0), and the number after that, or -1 if what
/// follows isn't one.
[<return: Struct>]
let inline (|Slash|_|) (length: int) =
    if length > 0 && get text 0 = '/'B then
        let key = if length > 1 && get text 1 >= 'a'B then get text 1 else 0uy
        let from = if key = 0uy then 1 else 2
        let mutable n = if length > from then 0 else -1
        for i in from .. length - 1 do
            match get text i with
            | Digit d when n >= 0 -> n <- n * 10 + d
            | _ -> n <- -1
        ValueSome(struct (key, n))
    else ValueNone

let inline read () =
    match In.ReadLine(Span<char>(NativePtr.toVoidPtr line, LineLength)) with
    | length when length < 0 -> Quit
    | length when length > LineLength -> TooLong
    | length ->
        for i in 0 .. length - 1 do
            set text i (byte (get line i))
        match length with
        | Slash(struct (key, n)) -> Setting(key, n)
        | _ -> Story length

// ---- telling a story ---------------------------------------------------------

/// What follows the token at a position.
[<Struct>]
type Next =
    /// The prompt's next token: the model reads it, and says nothing.
    | FromPrompt of prompt: int
    /// The model's own choice.
    | Said of said: int
    | TheEnd

/// The prompt is count ids long; what follows token at position: the
/// prompt's next token while it lasts (the model reads token, with no
/// random numbers spent on a choice it won't make), then the model's.
let inline next count token position =
    let reading = position + 1 < count
    let chosen = Llm.next token position (not reading && Llm.field Image.Temperature > 0)
    if reading then FromPrompt(get ids (position + 1))
    else
        match chosen with
        | Bos -> TheEnd
        | token -> Said token

/// Prints token, which follows previous.
let say previous token =
    write piece (Tokenizer.decode previous token piece)
    // Each word as it comes, not when 256 bytes are waiting.
    Out.Flush()

/// Goes on from token at position until the model ends the story or it has
/// limit tokens; returns how many tokens the model said.
let rec tell count limit token position said =
    if position + 1 >= limit then said
    else
        match next count token position with
        | TheEnd -> said
        | FromPrompt prompt -> tell count limit prompt (position + 1) said
        | Said token' ->
            say token token'
            tell count limit token' (position + 1) (said + 1)

/// Tells a story from the length bytes in text, up to limit tokens.
let story length limit =
    // The image's suffix after the typed line.
    let added = textOf Image.Suffix (NativePtr.add text length)
    let seed =
        match get nextSeed 0 with
        | -1 -> entropy () &&& 0xFFFF
        | s -> s
    set nextSeed 0 -1
    Machine.seed seed
    let started = clock ()
    let said = tell (Tokenizer.encode text (length + added) ids) limit Bos 0 0
    let tenths = clock () - started
    print "\n("
    printNumber said
    print " tokens, "
    printNumber (tenths / 10)
    print " s"
    if Llm.field Image.Temperature > 0 then
        print ", seed "
        printNumber seed
    print ")\n"

// ---- the session -------------------------------------------------------------

let rec session limit =
    print "\n> "
    match read () with
    | Quit -> 0
    | TooLong ->
        print "(40 characters at most)\n"
        session limit
    | Setting(key, n) ->
        let limit = if key = 0uy && n > 1 then min n Shape.SeqLen else limit
        if key = 's'B && n >= 0 && n < 65536 then set nextSeed 0 n
        print "tokens: "
        printNumber limit
        print "\n"
        session limit
    | Story length ->
        story length limit
        session limit

[<EntryPoint>]
let main _ =
    // The buffers, put's byte too, are in the RAM under the KERNAL ROM,
    // which reads as the ROM until it is switched out.
    init ()
    // With no REU, or another image in it, load says false.
    if Llm.load () then
        Tokenizer.load ()
        write greeting (textOf Image.Greeting greeting)
        set nextSeed 0 -1
        session Shape.SeqLen
    else
        print "This needs an REU (512 KB or more) holding\na model packed by this version of tool/.\n"
        1
