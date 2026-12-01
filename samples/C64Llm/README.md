# A language model on a Commodore 64, in F#

`C64Llm` runs [stories260K](../../models/README.md), Karpathy's smallest TinyStories model (about
260,000 parameters, trained on children's stories), on a Commodore 64 with a RAM Expansion Unit. Type
the start of a story and it goes on, a word at a time. The same program also runs answers290K, a model
of the same shape trained here to answer questions ([below](#questions-instead-of-stories)).

```
STORIES260K ON A C64
Type the start of a story.

> /12
tokens: 12

> Once upon a time
, there was a little gir
(7 tokens, 641 s, seed 14435)
```

A video of it, sped up: [`docs/img/c64-llm.mp4`](../../docs/img/c64-llm.mp4) (51 s).

It needs an REU of 512 KB or more (a 1750, or the C64 Ultimate's), which holds the model. It is all
F#: the hardware it needs is in the SDK's library, as `C64.Reu` (the REU), `C64.KernalRom` (8 KB more
RAM) and `Kernels.DotI8` (an int8 dot product, in 6502 assembly).

## Build and run

1. **The REU image**, with the host tool (an ordinary .NET program):

   ```bash
   dotnet run --project samples/C64Llm/tool -c Release -- \
       pack models/stories260K.bin models/tok512.bin bin/stories260K.reu
   ```

   It writes 512 KB: the model, int8, about 275 KB, then room for the key/value cache.

2. **The program**, with the Zero C# SDK (on a Mac, with Docker running). It needs `C64.Reu`,
   `C64.KernalRom`, the 6502 `Kernels.DotI8`, `ZeroC64ShadowStack` and `ZeroC64FastMultiply`, which
   came in SDK 0.16.0.

   ```bash
   cd samples/C64Llm && dotnet build -p:ZeroTarget=c64
   ```

   The repository's `Directory.Build.props` puts the program in
   `samples/C64Llm/obj/C64Llm/bin/Debug/zero03/c64/C64Llm.prg`.

3. **In VICE**, with the image in an REU:

   ```bash
   x64sc -reu -reusize 512 -reuimage bin/stories260K.reu \
       samples/C64Llm/obj/C64Llm/bin/Debug/zero03/c64/C64Llm.prg
   ```

   Or `c64/run.sh`, which types standard input into the C64 and prints what it prints (copy the `.prg`
   and `.prg.elf` to `bin/c64/` first):

   ```bash
   printf '/24\nOnce upon a time\n' | \
       C64_VICE_OPTIONS="-reu -reusize 512 -reuimage $PWD/bin/stories260K.reu" c64/run.sh C64Llm
   ```

4. **On a C64 Ultimate**: switch the REU on (512 KB or more), load `stories260K.reu` into it from the
   file browser, then run `C64Llm.prg`, with the turbo on. (Not tried on real hardware yet.)

A line like `/24` limits a story to 24 tokens (prompt included; the most is 128, all the model can
hold). An empty line lets the model start a story of its own.

Each story is a new one: the model draws each token by its probability instead of always taking the
likeliest, with random numbers from a seed the clock picks when you press RETURN. The program prints
the seed after the story; `/s14435` makes the next story start from 14435, which tells that story
again, and the host tool's `run` with the seed tells it too (below). Stories still start alike: this
model is nearly sure of "Once upon a time, there was a little girl named Lily", and they usually go
their own ways after 10 to 25 tokens.

## Questions instead of stories

`answers290K` is stories260K's shape trained on questions and answers (`answers/`): 1,261 facts
(capitals, continents, currencies, US state capitals, chemical elements, animals, authors and
inventors, sums and products up to 10, the C64 itself), each asked many ways, and questions it can't
answer, to which it says "I don't know.":

```
ANSWERS290K ON A C64
Ask me a question.

> What is the capital of Australia?
Canberra.
(4 tokens, 866 s)

> how many potatoes are in my kitchen
I don't know.
(6 tokens, 1150 s)
```

Its image comes from the model and tokenizer in `models/`:

```bash
dotnet run --project samples/C64Llm/tool -c Release -- \
    pack models/answers290K.bin models/tok1024answers.bin bin/answers290K.reu \
    --temperature 0 --greeting 'ANSWERS290K ON A C64\nAsk me a question.\n' --suffix '\n'
```

The program is the same: the image tells it what to say first, to end each typed line with "\n"
(how the model learned where a question ends), and to take the likeliest answer every time
(temperature 0). The vocabulary is 1,024 tokens, not 512: with 512, the 256 bytes and the single
characters left fewer than 200 for words, and every token of a question is a pass through the whole
model. A question takes 11 tokens on average instead of 14; each is about 12% slower (the classifier
has twice the rows), and "Canberra." came 25% sooner.

**What it gets right**, measured with `tool/`'s `ask` (the C64's own arithmetic) on questions it never
saw in training:

| Questions | Right |
|---|---|
| Its facts, asked as in training | 100% (1,261) |
| Its facts, asked in ways kept out of training | 81% (1,261) |
| Unanswerable, in ways kept out of training: "I don't know." | 88% (500) |
| Its facts, asked by someone who never saw the training questions | 85% (118) |
| Unanswerable, asked by that someone: "I don't know." | 68% (120) |

The last two are the honest ones: the held-out questions above them were used to choose what to add
to the training data, so they flatter it. (Three trainings that differed only a little scored 85%, 88%
and 89% on the facts: a few points either way is chance.) The facts themselves were checked against
reference lists; where the true answer is longer than a name (South Africa's three capitals, Russia on
two continents) the model learned the longer one, and what is disputed (Yemen's capital) it wasn't
asked. "I don't know." is learned, not knowledge of what it knows:
the model says it to questions that look like the ones it was taught to say it to. A question shaped
like a taught one about something it wasn't taught ("who wrote moby dick", "how many legs does a
centipede have", "what is 12 plus 15") gets a confident wrong answer, and an odd wording of a fact it
knows ("who invented the phone") sometimes gets "I don't know.".

**Training it again** needs Python 3 with PyTorch and SentencePiece; on an M2 Max, 10,000 steps take
16 minutes:

```bash
cd samples/C64Llm/answers
python train.py --out out          # out/answers.bin, out/tok1024answers.bin
python data.py --tsv tests.tsv     # the held-out questions, for tool/'s ask
```

`train.py` builds the tokenizer as `Machine.fs` runs it, so the model learns from the same tokens the
C64 makes of a question.

## How fast

On a stock C64 (1 MHz) a token takes about 60 seconds early in a story, and more as the story grows:
attention reads everything so far for each token. At the Ultimate's 64 MHz that is about a second a
token (the REU's copying doesn't speed up with the turbo). Most of the time goes on multiplying int8
weights, about 260,000 multiplications a token at about 100 cycles each. In VICE, the 12-token story
above takes 626 s of C64 time; an earlier version, with its inner loops in C, took 663.

Three things made the F# that fast:

- **Power-of-two row scales.** Each row's sum is scaled with a shift: a scale m / 2^k would need a
  multiplication of 32-bit numbers per row, about 2,500 cycles, for 3,500 rows a token. The weights
  lose nothing measurable (the same next token as the float model 98% of the time either way).
- **`DotI8` in assembly from end to end**, about 480 cycles a call and 100 a product.
- **`ZeroC64FastMultiply`** for the multiplications that are left (attention's, the feed-forward
  gate's): a table of quarter squares, about 700 cycles instead of 1,100, for 1 KB of RAM.

## How it is checked

`tool/` runs the same F# on the PC, the model and its arithmetic, over the image in memory, and
checks it:

```bash
dotnet run --project samples/C64Llm/tool -c Release -- run bin/stories260K.reu "Once upon a time" 24
dotnet run --project samples/C64Llm/tool -c Release -- \
    run bin/stories260K.reu "Once upon a time" 12 14435
dotnet run --project samples/C64Llm/tool -c Release -- \
    compare models/stories260K.bin models/tok512.bin bin/stories260K.reu 100
```

- `run` prints what the C64 prints, token for token: the two compute the same bits. Without a seed
  it takes the likeliest token each time; with the seed the C64 printed, it draws the same tokens.
- `compare` measures the integer model against the float one (llama2.c's arithmetic): reading the
  float model's stories for six prompts, the integer model picks the same next token 98% of the time.

## How it works

| File | What it is |
|---|---|
| `Model.fs` | The model: its shape, its memory, the steps of a layer, the key/value cache |
| `Program.fs` | The C64 program: reads a line, tells the story |
| `Machine.fs` | The arithmetic over vectors and the tokenizer; at the top, what differs between the C64 and the PC (the REU, the dot product, the clock) |
| `tool/` | The host tool: packs the image (`Pack.fs`), the float reference (`Float.fs`) |
| `answers/` | The question-answering model's facts (`facts.py`), questions (`data.py`) and training (`train.py`) |

**Integers only.** The 6502 has no floating point, and llvm-mos's software floats would take 20 of the
50 KB a program gets. Activations are Q16.16 fixed point; weights are int8 with a power-of-two scale
per row; a row times a vector rounds the vector to int8 too, with one power-of-two scale. RMS norm uses an integer
square root, softmax and SiLU tables of exp and sigmoid, and RoPE a table of cosines.

**Drawing a token.** The usual way needs every token's score, their exponentials and their sum: 2 KB
of RAM and as much 6502 code again. `Machine.classify` instead adds noise to each score as it comes,
the temperature times -ln(-ln u) for a random u, and keeps the largest: that token is drawn with
exactly the probability softmax(score / temperature) gives it (the "Gumbel-max" trick). The noise is
a table of 1,024 entries in the REU image; the random numbers come from a linear congruential
generator (a multiplication and an addition: xorshift's shifts are a bit at a time on a 6502). The
temperature is 0.6: at 0.8 and above this model now and then picks a word that derails the story, and
stories don't part any sooner.

**The REU.** The C64 can't address the REU, only copy between it and its own 64 KB, a byte per cycle.
Each row of weights is copied in as it is needed, and the key/value cache lives there too.

**The multiplications.** The 6502 can't multiply. `Kernels.DotI8` takes each product from a table of
quarter squares, `a * b = (a + b)^2 / 4 - (a - b)^2 / 4`, about 100 cycles for a multiplication and
the sum, and `ZeroC64FastMultiply` does the same for every multiplication of 32-bit numbers. Elsewhere
the F# keeps to 32 bits: a 64-bit product is made from two 32-bit ones (`mulShift`), since llvm-mos's
64-bit multiplication takes about 20,000 cycles.

**Memory.** A C64 program gets 50 KB for code, data, heap and stacks together, and this one is 45 KB,
with 2 KB of tables in RAM (`DotI8`'s and the multiplication's).
Every buffer (the model's vectors, the kernels' rows, the typed line) lives in the 8 KB of RAM under
the KERNAL ROM, which the program switches out at the start (`C64.KernalRom = false`), at a constant
address: Machine.fs's `Map` and Model.fs's `Layout` lay them out. Constant addresses matter on the
6502: buffers allocated at the start would be module values, which a static constructor sets up and
every use checks, 1.6 KB of code. It also fits because the buffers are native pointers, not arrays
(each array access costs a null check, a bounds check and work for the garbage collector's
bookkeeping, which made the code three times as big), and because the project shrinks the runtime's
two stack reserves after measuring what it uses (`ZeroC64ShadowStack`, `ZeroC64StackReserve` in
`C64Llm.fsproj`). That leaves about 3 KB of heap, which is enough: the program allocates almost
nothing as it runs. (It had 800 bytes while the tokenizer kept where it was in module values: the
static constructor's checks at each use were 2.3 KB.) It also prints with a few lines of its own: `Console.Write(n)` brings in .NET's
number formatting, 700 bytes, and `Console.Write` of a string or a char converts UTF-16 to UTF-8,
1 KB; the program prints only ASCII, so it hands lib's `Out.WriteUtf8` bytes as they are.

## Limits

- The temperature is the image's: `pack --temperature` (stories 0.6, answers 0).
- answers290K knows only its 1,261 facts, and its "I don't know." is a habit, not knowledge (above).
- 128 tokens of context: the prompt and the story together.
- A line is at most 40 characters, ASCII.
