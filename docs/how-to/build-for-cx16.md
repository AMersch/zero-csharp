---
title: Build for the Commander X16
index: 26
---

# Build for the Commander X16

`./build.sh --cx16` compiles a sample, `lib/` and zerocore to a `.prg` file for a
[Commander X16](https://www.commanderx16.com/): a 65C02 at 8 MHz with 512 KB of ROM, 2 MB of banked
RAM and the VERA video chip. It is the Commodore 64 pipeline with another memory map: the same C#,
compiled to LLVM bitcode, rewritten for 16-bit addresses and compiled by llvm-mos, which has a `cx16`
platform. [Build for the Commodore 64](build-for-c64.html) explains the pipeline and its limits.

**This target is community-maintained,** by [AMersch](https://github.com/AMersch). CI doesn't wait for it
(its tests need x16emu and the X16's ROM), and changes to the C64's runtime aren't carried over by themselves.

There so far: C# and `lib/`, the screen and the keyboard as the console, files and folders on the SD card, the
clock, `Math`, fibers, and the banked RAM, for data and for code. Graphics, sprites, sound and the mouse are
not there yet.

The X16 has far more memory than a C64 (512 KB of banked RAM as the emulator starts, up to 2 MB), but a
program's pointers are 16 bits, so what it can address directly is the fixed RAM from $0801 to $9EFF:
38 KB, against about 50 KB on the C64. The rest is banked through an 8 KB window at $A000. Code that
doesn't fit goes there (see "Code in banks"), but the heap and the program's data can't span banks.
`lib/Banks.cs` is for explicit use of the rest, below.

## Get the tools

```bash
./setup.sh --cx16
```

The tools are the C64's (NativeAOT-LLVM and llvm-mos 23.4.0 or newer, which has `mos-cx16-clang`),
and the emulator, [x16emu](https://github.com/X16Community/x16-emulator) (release 49 was used).
`setup.sh`
doesn't download it, but says whether it and its ROM are found. Put it on the `PATH`, or set `X16_EMULATOR` (`X16_HOME`, `/Applications/X16` and
`~/X16` are tried too), and `X16_ROM` if its `rom.bin` isn't next to it.

## From a project (`dotnet build`)

The SDK builds for the X16 as for the C64: `dotnet build -p:ZeroTarget=cx16` makes
`bin/Debug/<framework>/cx16/NAME.prg`, and, for a program whose code doesn't fit the fixed RAM, a `.BNK` file
next to it, which belongs with it on the disk. The target is in the SDK packages from the first release
after it was added (0.17.0 doesn't have it):

```bash
dotnet new zero -o Hello && cd Hello
dotnet build -p:ZeroTarget=cx16
x16emu -prg bin/Debug/zero03/cx16/Hello.prg -run -fsroot bin/Debug/zero03/cx16
```

`dotnet run` doesn't start an emulator. The first build downloads NativeAOT-LLVM and llvm-mos into the user's
cache. On a Mac, NativeAOT-LLVM runs in a container: the `docker` command must be there (Docker Desktop, Colima,
or a `docker` link to Podman), and the project and the package cache must be in folders it can mount. Calling
`lib/Banks.cs` or `lib/Disk.cs` in a program built for another target fails at the link. Linux arm64 can't
build for the X16 (llvm-mos has no build for it).

## Files on the disk

`File` (`lib/File.cs`) reads and writes the SD card, or a drive on the serial bus. `cx16/runtime.c` uses the
KERNAL's file calls for it, not llvm-mos's stdio, which is made for the old Commodore drives: it can't open a
file on the SD card for reading, and allows only 16 characters of a name.

```csharp no-sample
File.WriteAllText("notes.txt", "hello\n");
File.AppendAllText("notes.txt", "more\n");
File.WriteAllBytes("#9:data.bin", bytes);       // on device 9
// in a folder
File.TryReadAllText(arena, "//levels/:one.txt", out string text);
```

- **Names:** long names and spaces are fine, up to about 70 characters with the folder; a comma isn't (the drive
  takes what follows for the file's type). Upper and lower case find the same file.
- **Folders:** `"folder/name"` from the current folder, which `Directory.SetCurrentDirectory` (or
  `Disk.Command("cd:folder")`) changes, and `"/folder/name"` from the root. CBM DOS's own forms work too, where
  `//folder/:name` is from the root and `/folder/:name` from the current folder.
- **Device:** a path starting with `#` and a number and a colon is on that device (8 to 30):
  `"#9:data.bin"`. Without it, a file is on the device the program was loaded from, 8 for the SD
  card. A device that isn't there closes all the program's open files, because the KERNAL can't open
  anything else until it has.
- **Binary:** every file is read and written byte for byte.
- **Moving about:** a file opened for reading can be moved anywhere with `Seek`, and `Length` and
  `Position` work, but only by reading (forward) or opening it again (backward): `Length` reads a file
  through twice. A file opened for writing, or for appending, can only go on from where it is.
  `File.OpenAppend` adds to a file (it reads the folder's listing to find the end); `File.Create` replaces one. A `FileStream` opened to read and write moves
  anywhere at no cost (below).
- **Limits:** four files open at once. `File.Delete` says false for a file that isn't there.

### The other file APIs

The rest of `File`, `Directory`, `Path` and `FileStream` work as on the other systems, through
`cx16/runtime.c`, except the asynchronous forms (`ReadAllTextAsync` and the like), which need threads: a program
that calls them doesn't build.

```csharp no-sample
File.GetInfo("a.txt", out FileInfo info);  // length, date, folder or not
File.Move("a.txt", "levels/a.txt", overwrite: true);
Directory.Create("levels/deep");
foreach (DirectoryEntry entry in Directory.Enumerate("levels")) { }
using var save = new FileStream("save.bin", FileMode.OpenOrCreate,
    FileAccess.ReadWrite, FileShare.None, 64);
```

- **What it costs:** the drive has no "stat", so `File.Exists`, `GetInfo` and what builds on them read the
  folder's listing. These APIs are much code: expect banks, and leave out what isn't needed.
- **Read and write at once** is CMDR-DOS's `,M` mode with its position command; a drive on the serial bus
  hasn't got it.
- **Memory:** `FileStream` takes a 4 KB buffer from the heap unless given a smaller size, and
  `Directory.Enumerate` holds the folder's entries on the heap until the loop ends.
- **No `catch`:** on the 6502 an exception ends the program. Use the forms that return a `FileError`
  (`FileStream.TryOpen`).
- **Names** don't tell capitals apart (FAT32), and can't hold a comma, `*` or `?`. A path is at most 127 bytes:
  the buffers for it are on the stack.
- **Appending** finds the file's end in the folder's listing. A drive on the serial bus counts in blocks, so
  there an appended file's `Position` and `Length` are only about right.

### Folders

`Disk` (`lib/Disk.cs`) lists a folder and sends commands to the drive:

```csharp no-sample
char[] name = new char[80];
if (Disk.OpenDirectory())  // the current folder; or OpenDirectory("levels")
{
    while (Disk.Next())
    {
        int length = Disk.CopyName(name);       // and Disk.Size, Disk.IsFolder
        Out.Line(new ReadOnlySpan<char>(name, 0, length));
    }
}
Disk.Command("md:levels");  // make a folder; "cd:..", "rd:levels", "r:new=old"
```

- `OpenDirectory` reads the whole folder at once into the topmost bank of the banked RAM (a program that uses it
  has one bank less for `Banks`), because CMDR-DOS can't have a listing open while files are used: it then ends
  early, gives nonsense or hangs. So the loop may open, write and delete files, and goes through the folder as
  it was. The bank holds some 250 entries; `Disk.IsComplete` says false if there were more.
- It says false for a folder or a device that isn't there.
- A drive on the serial bus gives sizes in blocks of 254 bytes, not bytes. Nothing here was tried with one.
- `samples/DiskList.cs` and `DiskFolders.cs` test it. `samples/DiskFiles.cs`, `DiskInfo.cs` and `DiskChange.cs`
  test the files; `samples/Files.cs` is for the other targets (it wants 64 KB arenas and writes into the middle
  of files).

### On the emulator and on a card

Without a card image the emulator serves a folder of the computer as the disk (`-fsroot`, which `run.sh` points
at `bin/cx16/`). That is more forgiving than the SD card's own DOS, and different with folders: a listing of a
named folder shows the root, so `Directory.Enumerate` and `Disk` can't list one there, and
`Directory.Delete(path, recursive: true)` fails with `NotFound`. It also takes no folder in
CBM DOS's `folder/:name` form: the library sends plain paths, and so should `Disk.Command`
(`"s:folder/name"`), or a file of the same name in the root is removed, which is a file on your computer. `X16_SDCARD=sdcard.img.zip ./run.sh --cx16 Name` runs a program with a copy of a card
image instead (the emulator's release has an empty one), and where there is one, `./test.sh --cx16` runs the
samples that use the disk both ways.

## Time and random numbers

- **`Clock.UtcNow`, `Clock.UnixMilliseconds`:** the X16's real-time clock, read once when a program first
  asks, and from then on advanced by the jiffy clock (sixtieths of a second), so it has fractions of a
  second and costs no more reads. The clock keeps what was set, usually the local time: the X16 knows no
  time zone, so the "UTC" of `Clock.UtcNow` is whatever the clock says. A real X16 has to have the
  time set (BASIC's `SETTIME`); `run.sh --cx16` starts the emulator with `-rtc`, which gives it the
  computer's time.
- **`Clock.Monotonic`:** the jiffies since power-on, plus a start somewhere in the first second, taken
  from the hardware's random bits (a monotonic clock's origin is up to the machine). That is what makes
  `Random.FromClock()` give different numbers on every run, even on a machine whose clock isn't set.

## Math

llvm-mos's C library has no `sin`, `cos`, `tan`, `exp`, `log`, `log2`, `log10`, `pow` or `atan2`, which
`Math` (and `MathF`) need; `cx16/math.c` has them, from FreeBSD's msun (fdlibm). A program that uses
one gets all of them, and nothing is in a program that doesn't.

- **Accuracy:** double precision, a unit in the last place or two (`tan` three), checked against a computer's
  math library by `cx16/test-math.c` (`cc -O1 -o /tmp/test-math cx16/test-math.c -lm`) and in the
  emulator by `samples/SmallMathFunctions.cs`. Two exceptions, to keep `pow` from being 12 KB: `pow` with a
  whole-number exponent is exact where the result is, and for the others it is good to about
  `|y * log(x)|` units in the last place (1e-14 up to results near e^100). `sin`, `cos` and `tan` reduce
  their argument exactly up to 1.6 million radians; beyond that they lose a digit for every factor of ten.
- **Size and speed:** the functions are some 28 KB of code, on top of the 18 KB of the soft-float
  routines every `double` program has, so the build compiles them to IR like the program's own and moves
  the big ones into banks (see "Code in banks", below). A call takes 0.4 to 0.9 million cycles: 50 to 110 milliseconds at 8 MHz
  (measured: `sin` 400,000, `exp` 380,000, `log` 450,000, `atan2` 620,000, `pow` 870,000, a `double`
  multiplication 37,000, `sqrt` 80,000). A game that needs many sines a frame wants `MathF`.
- **`MathF`:** `Sin`, `Cos`, `Exp`, `Log`, `Pow` and `Tanh` of a `float` are computed in `float`: a
  polynomial for sine and cosine, FreeBSD's `expf` and `logf` for the others. They are 10 to 16 times
  faster (`sin` 24,000 cycles, `exp` 24,000, `log` 27,000, `tanh` 31,000, `pow` 53,000, or 9,000 for a
  whole exponent), good to a few units in the last place of a float (1e-7 relative: `Sin`, `Cos` an absolute
  1e-7, `Tanh` 3e-7), and they use no `double` at all, so a program that only has floats doesn't carry the soft-double
  routines (18 KB). `Pow` with another exponent than a whole one up to 64 loses `|y * log(x)|` units. Beyond 8192
  radians `Sin` and `Cos` lose a digit for every factor of ten.
- **No table:** one with linear interpolation reaches 1e-7 only with 2,048 entries of 4 bytes (8 KB), and
  then it is not much faster than the polynomial, so `MathF` has none.

## Banked RAM

`lib/Banks.cs` copies bytes to and from the banked RAM, which is 63 banks of 8 KB in the emulator
(512 KB; the KERNAL keeps bank 0) and up to 255 on a machine with 2 MB:

```csharp no-sample
Banks.Write(100000, tile);  // an address in all the banks, one after another
Banks.Read(100000, tile);
Banks.Fill(0, Banks.Size, 0);
int b = Banks.Peek(5);          // -1 outside the banks
```

A program's pointers are 16 bits, so nothing it uses, not an object or an array, can be in a bank; the
processor sees one bank at a time in a window at $A000, and `Banks` switches the bank (the register at
$00), copies, and switches back, with interrupts off. Addresses run over the banks without a gap, so a
copy can cross from one into the next. A copy that doesn't fit in the banks returns false and does
nothing. The banks hold whatever was in them at startup. `samples/BanksDemo.cs` checks all of it.

### Loading a file into the banks

`Banks.Load` reads a whole file from the card straight into the banks and returns how many bytes it was,
or -1:

```csharp no-sample
int length = Banks.Load(0, "level1.bin");     // or "data/level1.bin"
```

It is one KERNAL `LOAD`, without the code behind `File`: a program that only loads a file came out at
6 KB, where one that reads it with `File` and writes it to the banks was 24 KB. The name is ASCII, in the
current folder of the drive the program came from. Leave room: the length isn't known before the file is
read, and a file longer than the banks from that address on overwrites what is there.
`samples/BankLoad.cs` checks it.

### Arrays in the banks

`BankedArray<T>` (`lib/BankedArray.cs`) is an array whose elements are in the banks, for data that
doesn't fit in the 38 KB: `Banks.Alloc` reserves the room (a pointer that moves forward;
`Banks.Reset` or `Banks.Release(mark)` takes it back), and the array copies each element in and out.

```csharp no-sample
BankedArray<int> counts = BankedArray<int>.Create(100000);   // 400 KB, zeroed
counts[5]++;
counts.Read(0, span);                                  // many at once is faster
```

`T` is any unmanaged type, including structs that lie across the border between two banks. Every
access is a bank switch and a copy, a few hundred cycles, so loop over ranges with `Read` and `Write`
when there are many elements. An index out of range stops the program, as for `List<T>`; `Create`
returns a not-created array when the banks are full. `samples/BankedDemo.cs` has a 240 KB array of
structs and a sieve over flags in the banks.

`BankedList<T>` (`lib/BankedList.cs`) is the growable kind, with `Add`, `AddRange`, the indexer,
`Read`, `RemoveAt` and `Clear`. Like `List<T>` it is a handle, so copies share the elements; its count
and capacity are kept in the banks too. It doubles when full, in place while it is the last thing
`Banks.Alloc` handed out, and otherwise into a new region (the old one stays reserved until
`Banks.Reset` or `Banks.Release`). `samples/BankedListDemo.cs` grows one to 5,000 structs.

## Fibers and timers

`Fiber`, channels and the timers work as on the C64 (`samples/SmallFibers.cs`, `SmallChannels.cs`): a switch also
keeps the RAM bank, so fibers may run code that is in banks. A fiber takes 2 KB of the heap for its stack unless
`Spawn` is given another size (512 bytes at least, which little code gets by with), so a program with fibers
usually has to ask for more heap (below). In the headless emulator, where the clock stands still, what a program
sleeps is added to the clock. Sockets aren't there: the X16 has no network.

## Large methods

Only a whole method moves into a bank, and one over 7 KB (7168 bytes) doesn't: it takes fixed RAM for good,
however many banks are free. `Main` gets there easily. 6502 code is long (50 lines can come to 13 KB), and
the compiler builds the methods a method calls into it, above all those called once.

A build that needs banks, or doesn't fit, names such methods:

```text
[cx16]   Game: Game_Program__Main is 13168 bytes, too large for a bank (7168 at most): it stays in fixed
RAM. Split it, with [MethodImpl(MethodImplOptions.NoInlining)] on the parts, and they can move.
```

The name is the program's, the type's and the method's; the size is what was measured before anything moved.
A program that fits as it is gets no such line.

Split the method, and **mark each part** so that it stays a method of its own:

```csharp no-sample
using System.Runtime.CompilerServices;

[MethodImpl(MethodImplOptions.NoInlining)]
static void LoadLevel() { /* ... */ }

[MethodImpl(MethodImplOptions.NoInlining)]
static void DrawLevel() { /* ... */ }

public static int Main()
{
    LoadLevel();
    DrawLevel();
    return 0;
}
```

**Without the attribute, splitting doesn't help:** the parts are put together again. Tried on
`samples/BankedListDemo.cs`, whose `Main` is 13 KB:

| `Main` | Largest method | Heap left |
|---|---|---|
| as it is | 13,168 bytes | 4,876 bytes |
| in three parts, not marked | 12,994 bytes | 548 bytes |
| in three parts, marked | 6,940 bytes, in a bank | 6,828 bytes |

- **Where to cut:** by what runs when (setting up, one level, the end), not through a loop that runs often: a
  call into a bank costs about 33 cycles more (see Code in banks, below), which a part called once a frame doesn't notice
  and one called for every pixel does.
- **Data between the parts** goes in parameters and return values, or in `static` fields.
- **A part that is still too large** is named again: split it further.
- Marking the library's own methods wouldn't do this for you: it made one sample smaller and another larger.

## More heap

A program with code in banks is given 4 KB of heap if there is enough code to move. One that allocates more asks
for it, in bytes: `ZERO_CX16_HEAP=9000 ./build.sh --cx16 Name`, or in a project
`<ZeroCx16Heap>9000</ZeroCx16Heap>`. More functions then go into banks, as far as there are any to move; the
build says how little it got if that is less than 3 KB or than asked for. `samples/SmallArena.cs` needs it
(`build.sh` sets it).

## Build and run

```bash
./build.sh --cx16                 # the samples that fit, into bin/cx16/*.prg
./run.sh --cx16 Refs              # prints the output, exits with the program's code
./run.sh --cx16 --window Minimal  # shows the X16's screen, at its real speed
./run.sh --cx16 QuizStep2 < answers.txt
./test.sh --cx16                  # every X16 sample, compared with tests/expected
```

## Code in banks

A program with more code than the 38 KB of fixed RAM (`SmallBuilders`, `SmallDoubles`, `SmallFloats`,
`SmallFormats` and `SmallDoubleFormats` are) keeps its largest functions in RAM banks. The build does
it by itself when the first link is too big:

1. It links once with room to spare, to see how big each function is. The program's own functions
   count, `cx16/math.c`'s, and the floating point of the compiler's library (`libcrt.a`, whose
   members are LLVM IR): about 25 KB for a program that computes with doubles.
2. It moves the largest functions (150 bytes or more, up to 7 KB) into banks, about as much as is
   over plus 4 KB, and links again, moving more if it was not enough. Once the program links, it
   goes on moving while less than 4 KB are left for the heap, and keeps the link that left the
   most; so a banked program can take a few links more.
3. A moved function `f` becomes `f__bank`, placed at $A000 in a bank of its own. A small function `f`
   stays in fixed RAM: it saves the bank register (the byte at $00), selects the bank, calls
   `f__bank`, and puts the old bank back. Calls, function pointers and virtual calls all go
   through it, so nothing else in the program changes. Each costs about 20 cycles and 40 bytes of
   fixed RAM.

The banks are written to a second file next to the program, `bin/cx16/NAME.BNK` (the program's name in
capitals, at most 12 characters). At startup the program loads it from the disk it came from, in one
KERNAL `LOAD` into $A000, which carries on into the next bank when one is full. So the two files have to
be together: on an SD card, and for `x16emu` in the folder `run.sh` points it at (`-fsroot`). `./run.sh
--cx16` and `./test.sh --cx16` do that.

A call through a thunk costs about 33 cycles more (measured in `x16emu`: 60,000 calls of a small
function took 183 jiffies in fixed RAM and 198 banked, 407 and 440 cycles a call, so a call that does
little gets 8% slower). The build moves the largest functions, which are rarely the ones that loop;
`ZERO_CX16_BANK=Name ./build.sh --cx16 Sample` moves the functions whose names contain `Name`, whether
the program needs it or not, for trying that.

Only code moves: the data, the heap and the stack stay in fixed RAM. The data banks of `lib/Banks.cs`
start after the code banks, so such a program has that many fewer. A program that fits has no `.BNK`
file, and nothing is different. The work is in `sdk/ZeroCSharp.Bitcode/X16.cs`.

An X16 has no standard output and no exit code, so `run.sh --cx16` uses the emulator's debug
registers, which `cx16/runtime.c` finds by reading $9FBE and $9FBF ("1" and "6" in the emulator):

- **Output:** every character a program prints is also written to $9FBB, which the emulator prints on its
  standard output as it is.
- **Exit code:** written to $9FB9, which the emulator reports as `User debug 1: $xx`. `cx16/watch.py`
  ends the emulator when it sees it, with the code as its own exit code. A run that hasn't finished
  after `X16_TIMEOUT` seconds (default 600) is stopped and exits with 124.
- **Input:** the emulator can't type into the keyboard, so the text goes into a cartridge image
  (`-cartbin`, ROM bank 32) that `cx16/runtime.c` reads instead of the keyboard, in the emulator only.

On a real X16 these registers aren't there: the runtime leaves them alone, and a program ends at BASIC's
`READY.`.
