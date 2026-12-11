// The C64 language model's host tool.
//
//   pack    <model.bin> <tokenizer.bin> <out.reu> [--temperature N]
//           [--greeting TEXT] [--suffix TEXT]
//           the REU image; the options (\n in TEXT is a new line) are
//           stories260K's unless given
//   run     <image.reu> <prompt> [steps [seed]]
//           runs the integer model as the C64 will (Model.fs, with
//           Machine.fs's F# kernels), printing its story and token ids;
//           with a seed (as the C64 printed it) the tokens are drawn as
//           the C64 draws them, without one the likeliest each time
//   compare <model.bin> <tokenizer.bin> <image.reu> [steps]
//           measures the integer model against the float one
//   ask     <image.reu> <questions.tsv>
//           answers each question (a line: set, tab, question, tab, the
//           answer expected) as the C64 will, and counts the right ones
module Llm64.Tool

#nowarn "9" // native pointers

open System
open System.IO
open System.Text
open Llm64.Machine
open Llm64.Model
open Llm64.Pack
open Llm64.Float

let prompts =
    [ "Once upon a time"
      "Lily and Ben went to the park"
      "The cat sat on the mat"
      "Tom had a red ball"
      "One day, a little bird"
      "Sara was sad because" ]

let loadImage (path: string) =
    let bytes = File.ReadAllBytes path
    let size = BitConverter.ToInt32(bytes, Image.End * 4)
    Machine.image <- Array.zeroCreate (max size bytes.Length)
    bytes.CopyTo(Machine.image, 0)
    if not (Llm.load ()) then failwith "not an image of stories260K packed by this version of the tool"
    Tokenizer.load ()

/// The prompt's ids: BOS first.
let encode (prompt: string) =
    let bytes = Encoding.UTF8.GetBytes prompt
    let text = alloc<byte> (bytes.Length + 1)
    bytes |> Array.iteri (fun i b -> set text i b)
    let ids = alloc<int> (bytes.Length + 2)
    let count = Tokenizer.encode text bytes.Length ids
    Array.init count (fun i -> get ids i)

/// Generation with the integer model, as the C64 program does it: ids after
/// BOS, prompt included. A token is drawn (and a random number used) only
/// once the prompt is read.
let generateWith (prompt: string) (steps: int) (draw: bool) (seed: int) =
    Machine.seed seed
    // The image's suffix, as the C64 program adds it.
    let suffix = Llm.field Image.Suffix
    let ids = encode (prompt + Text.Encoding.ASCII.GetString(Machine.image, suffix + 1, int Machine.image.[suffix]))
    let draw = draw && Llm.field Image.Temperature > 0
    let out = ResizeArray<int>()
    let mutable token = 1
    let mutable pos = 0
    let mutable stop = false
    while not stop && pos + 1 < steps do
        let reading = pos + 1 < ids.Length
        let chosen = Llm.next token pos (draw && not reading)
        let next = if reading then ids.[pos + 1] else chosen
        if next = 1 then stop <- true
        else
            out.Add next
            token <- next
            pos <- pos + 1
    out

/// Greedy generation: the likeliest token each time.
let generate (prompt: string) (steps: int) = generateWith prompt steps false 1

let decode (ids: seq<int>) =
    let bytes = ResizeArray<byte>()
    let piece = alloc<byte> 32
    let mutable previous = 1
    for id in ids do
        let n = Tokenizer.decode previous id piece
        for i in 0 .. n - 1 do
            bytes.Add(get piece i)
        previous <- id
    Encoding.UTF8.GetString(bytes.ToArray())

let floatArgmax (logits: float32[]) =
    let mutable best = 0
    for i in 1 .. logits.Length - 1 do
        if logits.[i] > logits.[best] then best <- i
    best

[<EntryPoint>]
let main argv =
    match List.ofArray argv with
    | "pack" :: model :: tokenizer :: out :: rest ->
        let m = readModel model
        let t = readTokenizer tokenizer m.Vocab
        let rec options o args =
            match args with
            | "--temperature" :: n :: more -> options { o with Temperature = int n } more
            | "--greeting" :: s :: more -> options { o with Greeting = s.Replace("\\n", "\n") } more
            | "--suffix" :: s :: more -> options { o with Suffix = s.Replace("\\n", "\n") } more
            | [] -> o
            | other :: _ -> failwithf "pack: what is %s?" other
        let bytes = image m t Shape.SeqLen (options stories rest)
        File.WriteAllBytes(out, bytes)
        let field i = BitConverter.ToInt32(bytes, i * 4)
        printfn "%s: for a %d KB REU (the model %d KB, then the key/value cache at $%06X)"
            out (bytes.Length / 1024) ((field Image.TokenizerLength + field Image.Tokenizer + 1023) / 1024) (field Image.KvCache)
        0
    | "run" :: path :: prompt :: rest ->
        let steps = match rest with s :: _ -> int s | [] -> 64
        loadImage path
        let ids =
            match List.tryItem 1 rest with
            | Some seed -> generateWith prompt steps true (int seed)
            | None -> generate prompt steps
        printfn "%s" (decode ids)
        printfn "%s" (String.Join(" ", ids))
        0
    | "compare" :: model :: _ :: path :: rest ->
        let steps = match rest with s :: _ -> int s | [] -> 64
        let m = readModel model
        loadImage path
        let mutable agree = 0
        let mutable total = 0
        for prompt in prompts do
            // Both models read the float model's greedy story; how often
            // does the integer one pick the same next token?
            let fl = FloatLlm(m)
            let ids = encode prompt
            let story = ResizeArray<int>()
            let mutable token = 1
            let mutable firstDiff = -1
            let mutable pos = 0
            while pos + 1 < steps do
                let f = floatArgmax (fl.Forward(token, pos))
                let i = Llm.next token pos false
                let next = if pos + 1 < ids.Length then ids.[pos + 1] else f
                if pos + 1 >= ids.Length then
                    total <- total + 1
                    if f = i then agree <- agree + 1
                    elif firstDiff < 0 then firstDiff <- pos + 1
                story.Add next
                token <- next
                pos <- pos + 1
            let intStory = generate prompt steps
            printfn "%-32s first different pick at %s" prompt (if firstDiff < 0 then "none" else string firstDiff)
            printfn "  float:   %s" (decode (Seq.takeWhile (fun t -> t <> 1) story))
            printfn "  integer: %s" (decode intStory)
        printfn "same next token: %d of %d (%.1f%%)" agree total (100.0 * float agree / float total)
        0
    | "ask" :: path :: questions :: _ ->
        loadImage path
        let counts = Collections.Generic.Dictionary<string, int * int>()
        for line in File.ReadAllLines questions do
            match line.Split '\t' with
            | [| set; question; expected |] ->
                let answer = (decode (generate question Shape.SeqLen)).Substring(question.Length).Trim()
                let right, total = match counts.TryGetValue set with | true, c -> c | _ -> (0, 0)
                counts.[set] <- ((if answer = expected then right + 1 else right), total + 1)
                if answer <> expected then printfn "%s\t%s\t%s\t(expected %s)" set question answer expected
            | _ -> failwithf "ask: not set, question, answer: %s" line
        for KeyValue(set, (right, total)) in counts do
            printfn "%s: %d of %d (%.1f%%)" set right total (100.0 * float right / float total)
        0
    | _ ->
        eprintfn "usage: pack <model> <tokenizer> <out.reu> | run <image> <prompt> [steps [seed]] | ask <image> <questions.tsv> | compare <model> <tokenizer> <image> [steps]"
        2
