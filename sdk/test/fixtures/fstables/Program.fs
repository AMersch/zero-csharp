module Program

open System.Runtime.CompilerServices

#if TABLE_SPAN
[<MethodImpl(MethodImplOptions.NoInlining)>]
let at i = Tables.Data.[i]
#else
#if TABLE_FILE
[<MethodImpl(MethodImplOptions.NoInlining)>]
let at i = Data.table.[i]
#else
let table = [|
      0uy;   1uy;   2uy;   3uy;   4uy;   5uy;   6uy;   7uy;   8uy;   9uy;  10uy;  11uy;  12uy;  13uy;  14uy;  15uy;
     16uy;  17uy;  18uy;  19uy;  20uy;  21uy;  22uy;  23uy;  24uy;  25uy;  26uy;  27uy;  28uy;  29uy;  30uy;  31uy;
     32uy;  33uy;  34uy;  35uy;  36uy;  37uy;  38uy;  39uy;  40uy;  41uy;  42uy;  43uy;  44uy;  45uy;  46uy;  47uy;
     48uy;  49uy;  50uy;  51uy;  52uy;  53uy;  54uy;  55uy;  56uy;  57uy;  58uy;  59uy;  60uy;  61uy;  62uy;  63uy;
     64uy;  65uy;  66uy;  67uy;  68uy;  69uy;  70uy;  71uy;  72uy;  73uy;  74uy;  75uy;  76uy;  77uy;  78uy;  79uy;
     80uy;  81uy;  82uy;  83uy;  84uy;  85uy;  86uy;  87uy;  88uy;  89uy;  90uy;  91uy;  92uy;  93uy;  94uy;  95uy;
     96uy;  97uy;  98uy;  99uy; 100uy; 101uy; 102uy; 103uy; 104uy; 105uy; 106uy; 107uy; 108uy; 109uy; 110uy; 111uy;
    112uy; 113uy; 114uy; 115uy; 116uy; 117uy; 118uy; 119uy; 120uy; 121uy; 122uy; 123uy; 124uy; 125uy; 126uy; 127uy;
    128uy; 129uy; 130uy; 131uy; 132uy; 133uy; 134uy; 135uy; 136uy; 137uy; 138uy; 139uy; 140uy; 141uy; 142uy; 143uy;
    144uy; 145uy; 146uy; 147uy; 148uy; 149uy; 150uy; 151uy; 152uy; 153uy; 154uy; 155uy; 156uy; 157uy; 158uy; 159uy;
    160uy; 161uy; 162uy; 163uy; 164uy; 165uy; 166uy; 167uy; 168uy; 169uy; 170uy; 171uy; 172uy; 173uy; 174uy; 175uy;
    176uy; 177uy; 178uy; 179uy; 180uy; 181uy; 182uy; 183uy; 184uy; 185uy; 186uy; 187uy; 188uy; 189uy; 190uy; 191uy;
    192uy; 193uy; 194uy; 195uy; 196uy; 197uy; 198uy; 199uy; 200uy; 201uy; 202uy; 203uy; 204uy; 205uy; 206uy; 207uy;
    208uy; 209uy; 210uy; 211uy; 212uy; 213uy; 214uy; 215uy; 216uy; 217uy; 218uy; 219uy; 220uy; 221uy; 222uy; 223uy;
    224uy; 225uy; 226uy; 227uy; 228uy; 229uy; 230uy; 231uy; 232uy; 233uy; 234uy; 235uy; 236uy; 237uy; 238uy; 239uy;
    240uy; 241uy; 242uy; 243uy; 244uy; 245uy; 246uy; 247uy; 248uy; 249uy; 250uy; 251uy; 252uy; 253uy; 254uy; 255uy
|]

[<MethodImpl(MethodImplOptions.NoInlining)>]
let at i = table.[i]
#endif
#endif

#if TABLE_EFFECT
do Out.Write "table: "
#endif

[<EntryPoint>]
let main _ =
#if TABLE_CASES
    if Cases.small.Length <> 63 || Cases.cutoff.[63] <> 63 ||
       Cases.strings.[63] <> "63" || Cases.computed.[63] <> 63 ||
       Cases.dynamic.[63] <> 64 || Cases.Holder.Held.[63] <> 63 then
        failwith "table cases"
#endif
    let mutable sum = 0
    for i in 0 .. 255 do
        sum <- sum + int (at i)
    Out.Write(int64 sum)
    Out.Line()
    0
