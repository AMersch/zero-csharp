// PIO programs from pioasm text: the language of the RP2350's datasheet
// (chapter 11) and of the pico-sdk's .pio files, assembled at run time into
// the 16-bit instructions a state machine runs (lib/Pio.cs). Plain C#, over
// spans of the text: it allocates only the program it returns, runs
// anywhere, and is tested in QEMU against pioasm's encodings.
//
//   PioProgram ws2812 = PioProgram.Assemble("""
//       .program ws2812
//       .side_set 1
//       .wrap_target
//       bitloop:
//           out x, 1       side 0 [3]
//           jmp !x do_zero side 1 [2]
//           jmp bitloop    side 1 [2]
//       do_zero:
//           nop            side 0 [2]
//       .wrap
//       """);
//
// What it reads: labels (public or not); .program, .side_set n [opt]
// [pindirs], .wrap_target, .wrap, .origin, .define [public] name value,
// .word; numbers (decimal, 0x, 0b) and defines in + - * expressions with
// parentheses; ; and // comments. Instructions: jmp, wait, in, out, push,
// pull, mov, irq, set, nop, with side-set and [delay]. A .pio file's
// % c-sdk { ... %} blocks and .lang_opt lines are skipped, so a whole file
// can be pasted in. A mistake throws FormatException naming the line.
//
// Not read: the RP2350's newer forms (mov to and from the RX FIFO, wait
// jmppin, irq prev and next), .pio_version, .clock_div, .fifo, .mov_status,
// .in, .out, .set: configure those with PioConfig.

using System;

namespace Rp2350
{
    /// <summary>An assembled PIO program: its instructions and what a state machine needs to run it.</summary>
    public sealed class PioProgram
    {
        /// <summary>The instructions, at most 32.</summary>
        public ushort[] Instructions { get; }

        /// <summary>The address it must be loaded at (.origin), or -1 for anywhere.</summary>
        public int Origin { get; }

        /// <summary>Where .wrap_target is, relative to the program's start.</summary>
        public int WrapTarget { get; }

        /// <summary>Where .wrap is: the last instruction before going back to WrapTarget.</summary>
        public int Wrap { get; }

        /// <summary>Side-set bits (.side_set), with the enable bit if optional.</summary>
        public int SideSetBits { get; }

        /// <summary>Whether side-set is optional (.side_set n opt).</summary>
        public bool SideSetOptional { get; }

        /// <summary>Whether side-set drives pin directions, not values (.side_set n pindirs).</summary>
        public bool SideSetPinDirections { get; }

        internal PioProgram(ushort[] instructions, int origin, int wrapTarget, int wrap, int sideSetBits, bool optional, bool pindirs)
        {
            Instructions = instructions;
            Origin = origin;
            WrapTarget = wrapTarget;
            Wrap = wrap;
            SideSetBits = sideSetBits;
            SideSetOptional = optional;
            SideSetPinDirections = pindirs;
        }

        /// <summary>Assembles one program (the first, if the text has several).</summary>
        public static PioProgram Assemble(string source)
        {
            ArgumentNullException.ThrowIfNull(source);
            return new PioAssembler(source).Run();
        }
    }

    // Two passes over the lines: the first finds labels and defines, the
    // second encodes. A line is cut into tokens, kept as places in the text.
    sealed class PioAssembler
    {
        const int MaxSymbols = 64, MaxTokens = 48;

        readonly string _source;
        readonly int[] _nameStart = new int[MaxSymbols], _nameLength = new int[MaxSymbols], _value = new int[MaxSymbols];
        int _symbols;
        readonly int[] _tokenStart = new int[MaxTokens], _tokenLength = new int[MaxTokens];
        int _tokens;
        int _lineNumber;

        int _sideSetCount, _origin = -1, _wrapTarget = -1, _wrap = -1;
        bool _sideSetOptional, _sideSetPindirs;
        [ScopeSafe("the assembler is made for one Assemble call and Run belongs to that call; the code goes into the PioProgram it returns", nameof(Run))]
        ushort[]? _code;

        internal PioAssembler(string source) => _source = source;

        internal PioProgram Run()
        {
            int length = Pass(encode: false);
            if (length == 0)
                throw new FormatException("A PIO program needs at least one instruction.");
            if (length > 32)
                throw new FormatException($"A PIO program has at most 32 instructions; this has {length}.");
            _code = new ushort[length];
            Pass(encode: true);
            return new PioProgram(_code, _origin, _wrapTarget < 0 ? 0 : _wrapTarget, _wrap < 0 ? length - 1 : _wrap,
                _sideSetCount + (_sideSetOptional ? 1 : 0), _sideSetOptional, _sideSetPindirs);
        }

        // One pass over the program's lines; returns how many instructions.
        int Pass(bool encode)
        {
            int address = 0, at = 0;
            bool started = false, inCode = false;
            _lineNumber = 0;
            while (at <= _source.Length)
            {
                int end = at == _source.Length ? -1 : _source.AsSpan(at).IndexOf('\n');
                end = end < 0 ? _source.Length : at + end;
                _lineNumber++;
                ReadOnlySpan<char> raw = _source.AsSpan(at, end - at).Trim();
                int lineStart = at;
                at = end + 1;

                // A .pio file's blocks of C or Python: % c-sdk { ... %}.
                if (inCode)
                {
                    if (raw.StartsWith("%}"))
                        inCode = false;
                    continue;
                }
                if (raw.Length > 0 && raw[0] == '%')
                {
                    inCode = !raw.StartsWith("%}");
                    continue;
                }

                Tokenize(lineStart, end);
                if (_tokens == 0)
                    continue;
                int i = 0;
                if (Is(0, ".program"))
                {
                    if (started)
                        break;
                    started = true;
                    continue;
                }
                // Labels: [public] name:
                while (true)
                {
                    int name = Is(i, "public") ? i + 1 : i;
                    if (name + 1 < _tokens && Is(name + 1, ":") && IsName(name))
                    {
                        if (!encode)
                            Define(name, address);
                        i = name + 2;
                    }
                    else
                        break;
                }
                if (i >= _tokens)
                    continue;
                if (Token(i)[0] == '.')
                {
                    if (Directive(i, address, encode))
                        address++;
                    continue;
                }
                if (encode)
                    _code![address] = Instruction(i);
                address++;
            }
            return address;
        }

        // Returns whether the directive takes an instruction's place (.word).
        bool Directive(int i, int address, bool encode)
        {
            if (Is(i, ".define"))
            {
                int name = Is(i + 1, "public") ? i + 2 : i + 1;
                if (name + 1 >= _tokens || !IsName(name))
                    Fail(".define needs a name and a value");
                if (!encode)
                    Define(name, Evaluate(name + 1, _tokens));
                return false;
            }
            if (Is(i, ".word"))
            {
                if (encode)
                    _code![address] = (ushort)Evaluate(i + 1, _tokens);
                return true;
            }
            if (Is(i, ".lang_opt"))
                return false;
            if (!encode)
            {
                // Read in the first pass: the second needs side-set's width.
                if (Is(i, ".side_set"))
                {
                    int options = i + 2;
                    _sideSetCount = Evaluate(i + 1, Math.Min(i + 2, _tokens));
                    for (int o = options; o < _tokens; o++)
                    {
                        if (Is(o, "opt"))
                            _sideSetOptional = true;
                        else if (Is(o, "pindirs"))
                            _sideSetPindirs = true;
                        else
                            Fail("unknown .side_set option");
                    }
                    if (_sideSetCount < 0 || _sideSetCount + (_sideSetOptional ? 1 : 0) > 5)
                        Fail("side-set takes at most 5 bits, with opt's");
                }
                else if (Is(i, ".wrap_target"))
                    _wrapTarget = address;
                else if (Is(i, ".wrap"))
                    _wrap = address - 1;
                else if (Is(i, ".origin"))
                    _origin = Evaluate(i + 1, _tokens);
                else
                    Fail("a directive this assembler doesn't read");
            }
            return false;
        }

        // One instruction, with its side-set and delay.
        ushort Instruction(int i)
        {
            // The operands run to "side" or "[".
            int end = i + 1;
            while (end < _tokens && !Is(end, "side") && !Is(end, "sideset") && !Is(end, "["))
                end++;
            int side = -1, delay = 0;
            for (int t = end; t < _tokens;)
            {
                if (Is(t, "["))
                {
                    int close = t + 1;
                    while (close < _tokens && !Is(close, "]"))
                        close++;
                    if (close == _tokens)
                        Fail("a [delay] without its ]");
                    delay = Evaluate(t + 1, close);
                    t = close + 1;
                }
                else
                {
                    int stop = t + 1;
                    while (stop < _tokens && !Is(stop, "["))
                        stop++;
                    side = Evaluate(t + 1, stop);
                    t = stop;
                }
            }

            int encoded;
            if (Is(i, "jmp"))
                encoded = Jmp(i + 1, end);
            else if (Is(i, "wait"))
                encoded = Wait(i + 1, end);
            else if (Is(i, "in"))
                encoded = 0x4000 | Operand(i + 1, end, InSources, "an in source") << 5 | BitCount(i + 3, end);
            else if (Is(i, "out"))
                encoded = 0x6000 | Operand(i + 1, end, OutDestinations, "an out destination") << 5 | BitCount(i + 3, end);
            else if (Is(i, "push"))
                encoded = 0x8000 | PushPull(i + 1, end, "iffull");
            else if (Is(i, "pull"))
                encoded = 0x8080 | PushPull(i + 1, end, "ifempty");
            else if (Is(i, "mov"))
                encoded = Mov(i + 1, end);
            else if (Is(i, "irq"))
                encoded = Irq(i + 1, end);
            else if (Is(i, "set"))
                encoded = 0xe000 | Operand(i + 1, end, SetDestinations, "a set destination") << 5 | Small(i + 3, end);
            else if (Is(i, "nop"))
                encoded = 0xa042; // mov y, y
            else
                encoded = Fail("not a PIO instruction");

            // Bits 12:8: side-set at the top (its enable bit first, if
            // optional), the delay below.
            int sideBits = _sideSetCount + (_sideSetOptional ? 1 : 0);
            int delayBits = 5 - sideBits;
            if (delay < 0 || delay >= 1 << delayBits)
                Fail(delayBits == 0 ? "no room for a delay beside 5 side-set bits" : "the delay is too long for the bits side-set leaves");
            int field = delay;
            if (side >= 0)
            {
                if (_sideSetCount == 0)
                    Fail("side without .side_set");
                if (side >= 1 << _sideSetCount)
                    Fail("side's value doesn't fit .side_set's bits");
                field |= side << delayBits;
                if (_sideSetOptional)
                    field |= 1 << 4;
            }
            else if (_sideSetCount > 0 && !_sideSetOptional)
                Fail("every instruction needs side (the .side_set isn't opt)");
            return (ushort)(encoded | field << 8);
        }

        int Jmp(int i, int end)
        {
            // jmp [condition[,]] target
            int condition = 0;
            if (i + 1 < end && Is(i, "!"))
            {
                condition = Is(i + 1, "x") ? 1 : Is(i + 1, "y") ? 3 : Is(i + 1, "osre") ? 7 : Fail("not a jmp condition");
                i += 2;
            }
            else if (i + 1 < end && (Is(i, "x--") || Is(i, "y--") || Is(i, "x!=y") || Is(i, "pin")))
            {
                condition = Is(i, "x--") ? 2 : Is(i, "y--") ? 4 : Is(i, "x!=y") ? 5 : 6;
                i++;
            }
            if (i < end && Is(i, ","))
                i++;
            if (i >= end)
                Fail("jmp needs a target");
            int target = Evaluate(i, end);
            if ((uint)target > 31)
                Fail("a jmp target is 0 to 31");
            return condition << 5 | target;
        }

        int Wait(int i, int end)
        {
            // wait polarity gpio|pin|irq [,] index [rel]
            if (i + 2 >= end)
                Fail("wait needs a polarity, a source and an index");
            int polarity = Evaluate(i, i + 1);
            if ((uint)polarity > 1)
                Fail("wait's polarity is 0 or 1");
            int source = Is(i + 1, "gpio") ? 0 : Is(i + 1, "pin") ? 1 : Is(i + 1, "irq") ? 2 : Fail("not a wait source");
            int first = Is(i + 2, ",") ? i + 3 : i + 2;
            bool relative = Is(end - 1, "rel");
            int index = Evaluate(first, relative ? end - 1 : end);
            if ((uint)index > 31 || (source == 2 && index > 7))
                Fail("wait's index is out of range");
            if (relative)
            {
                if (source != 2)
                    Fail("rel is for wait irq");
                index |= 0x10;
            }
            return 0x2000 | polarity << 7 | source << 5 | index;
        }

        int PushPull(int i, int end, string conditional)
        {
            int bits = 0x20; // blocking, unless noblock
            for (; i < end; i++)
            {
                if (Is(i, conditional))
                    bits |= 0x40;
                else if (Is(i, "noblock"))
                    bits &= ~0x20;
                else if (!Is(i, "block"))
                    Fail("not an option of push or pull");
            }
            return bits;
        }

        int Mov(int i, int end)
        {
            // mov destination, [!|~|::]source
            int destination = Operand(i, end, MovDestinations, "a mov destination");
            int s = i + 2, operation = 0;
            if (s < end && (Is(s, "!") || Is(s, "~")))
            {
                operation = 1;
                s++;
            }
            else if (s < end && Is(s, "::"))
            {
                operation = 2;
                s++;
            }
            if (s != end - 1)
                Fail("mov needs one source");
            int source = Lookup(s, MovSources, "a mov source");
            return 0xa000 | destination << 5 | operation << 3 | source;
        }

        int Irq(int i, int end)
        {
            // irq [set|nowait|wait|clear] index [rel]
            int bits = 0;
            if (i < end && (Is(i, "set") || Is(i, "nowait")))
                i++;
            else if (i < end && Is(i, "wait"))
            {
                bits = 0x20;
                i++;
            }
            else if (i < end && Is(i, "clear"))
            {
                bits = 0x40;
                i++;
            }
            bool relative = end > i && Is(end - 1, "rel");
            if (i >= (relative ? end - 1 : end))
                Fail("irq needs an index");
            int index = Evaluate(i, relative ? end - 1 : end);
            if ((uint)index > 7)
                Fail("an irq index is 0 to 7");
            return 0xc000 | bits | index | (relative ? 0x10 : 0);
        }

        // The operand at i, then a comma (i + 1): its number in the table.
        int Operand(int i, int end, string[] table, string what)
        {
            if (i + 2 >= end || !Is(i + 1, ","))
                Fail($"needs {what}, a comma and a value");
            return Lookup(i, table, what);
        }

        // A table's entries are its encodings; null for one that doesn't exist.
        int Lookup(int i, string[] table, string what)
        {
            for (int n = 0; n < table.Length; n++)
                if (table[n] != null && Is(i, table[n]))
                    return n;
            return Fail($"not {what}");
        }

        static readonly string[] InSources = ["pins", "x", "y", "null", null!, null!, "isr", "osr"];
        static readonly string[] OutDestinations = ["pins", "x", "y", "null", "pindirs", "pc", "isr", "exec"];
        static readonly string[] SetDestinations = ["pins", "x", "y", null!, "pindirs"];
        static readonly string[] MovDestinations = ["pins", "x", "y", "pindirs", "exec", "pc", "isr", "osr"];
        static readonly string[] MovSources = ["pins", "x", "y", "null", null!, "status", "isr", "osr"];

        // 1 to 32, 32 encoded as 0.
        int BitCount(int i, int end)
        {
            int count = Evaluate(i, end);
            if (count < 1 || count > 32)
                Fail("a bit count is 1 to 32");
            return count & 31;
        }

        int Small(int i, int end)
        {
            int value = Evaluate(i, end);
            if ((uint)value > 31)
                Fail("set's value is 0 to 31");
            return value;
        }

        // ---- tokens ------------------------------------------------------------

        // The line [start, end) cut into tokens: names (with . and _), x--,
        // y--, x!=y, numbers, ::, and single characters. Comments dropped.
        void Tokenize(int start, int end)
        {
            _tokens = 0;
            ReadOnlySpan<char> s = _source;
            int at = start;
            while (at < end)
            {
                char c = s[at];
                if (c == ';' || (c == '/' && at + 1 < end && s[at + 1] == '/'))
                    break;
                if (c == ' ' || c == '\t' || c == '\r')
                {
                    at++;
                    continue;
                }
                int from = at;
                if (char.IsLetterOrDigit(c) || c == '_' || c == '.')
                {
                    while (at < end && (char.IsLetterOrDigit(s[at]) || s[at] == '_' || s[at] == '.'))
                        at++;
                    // x--, y--, x!=y
                    if (at - from == 1 && (s[from] == 'x' || s[from] == 'y') && at + 1 < end && s[at] == '-' && s[at + 1] == '-')
                        at += 2;
                    else if (at - from == 1 && s[from] == 'x' && at + 2 < end && s[at] == '!' && s[at + 1] == '=' && s[at + 2] == 'y')
                        at += 3;
                }
                else if (c == ':' && at + 1 < end && s[at + 1] == ':')
                    at += 2;
                else
                    at++;
                if (_tokens == MaxTokens)
                    Fail("too many words on the line");
                _tokenStart[_tokens] = from;
                _tokenLength[_tokens++] = at - from;
            }
        }

        ReadOnlySpan<char> Token(int i) => _source.AsSpan(_tokenStart[i], _tokenLength[i]);

        bool Is(int i, string text) => i >= 0 && i < _tokens && Token(i).SequenceEqual(text);

        bool IsName(int i)
        {
            ReadOnlySpan<char> t = Token(i);
            if (!(char.IsLetter(t[0]) || t[0] == '_'))
                return false;
            foreach (char c in t)
                if (!(char.IsLetterOrDigit(c) || c == '_'))
                    return false;
            return true;
        }

        void Define(int token, int value)
        {
            ReadOnlySpan<char> name = Token(token);
            for (int n = 0; n < _symbols; n++)
                if (_source.AsSpan(_nameStart[n], _nameLength[n]).SequenceEqual(name))
                {
                    _value[n] = value;
                    return;
                }
            if (_symbols == MaxSymbols)
                Fail("too many labels and defines (64)");
            _nameStart[_symbols] = _tokenStart[token];
            _nameLength[_symbols] = _tokenLength[token];
            _value[_symbols++] = value;
        }

        // ---- expressions: + - * on numbers and names, with parentheses ---------

        int _at, _end;

        int Evaluate(int start, int end)
        {
            if (start >= end)
                Fail("a value is missing");
            _at = start;
            _end = end;
            int value = Sum();
            if (_at != _end)
                Fail("can't read the value");
            return value;
        }

        int Sum()
        {
            int value = Product();
            while (_at < _end)
            {
                if (Is(_at, "+")) { _at++; value += Product(); }
                else if (Is(_at, "-")) { _at++; value -= Product(); }
                else break;
            }
            return value;
        }

        int Product()
        {
            int value = Unary();
            while (_at < _end && Is(_at, "*"))
            {
                _at++;
                value *= Unary();
            }
            return value;
        }

        int Unary()
        {
            if (_at >= _end)
                Fail("a value is missing");
            if (Is(_at, "-"))
            {
                _at++;
                return -Unary();
            }
            if (Is(_at, "("))
            {
                _at++;
                int value = Sum();
                if (!Is(_at, ")"))
                    Fail("a ( without its )");
                _at++;
                return value;
            }
            ReadOnlySpan<char> t = Token(_at++);
            if (char.IsDigit(t[0]))
            {
                int radix = 10, i = 0;
                if (t.Length > 2 && t[0] == '0' && (t[1] == 'x' || t[1] == 'X')) { radix = 16; i = 2; }
                else if (t.Length > 2 && t[0] == '0' && (t[1] == 'b' || t[1] == 'B')) { radix = 2; i = 2; }
                int value = 0;
                for (; i < t.Length; i++)
                {
                    char c = t[i];
                    int digit = c >= '0' && c <= '9' ? c - '0' : c >= 'a' && c <= 'f' ? c - 'a' + 10 : c >= 'A' && c <= 'F' ? c - 'A' + 10 : 99;
                    if (digit >= radix)
                        Fail("not a number");
                    value = value * radix + digit;
                }
                return value;
            }
            for (int n = 0; n < _symbols; n++)
                if (_source.AsSpan(_nameStart[n], _nameLength[n]).SequenceEqual(t))
                    return _value[n];
            return Fail($"{new string(t)} isn't defined");
        }

        int Fail(string message) => throw new FormatException($"PIO program, line {_lineNumber}: {message}.");
    }
}
