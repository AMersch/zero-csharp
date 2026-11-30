// Compares zerocore's Guid (namespace ZeroTest here) with .NET's: the
// constructors, bytes, hash, order, every format, and every Parse method on
// valid, mutated and junk strings, as UTF-16 and as UTF-8. Each check
// compares the result's text, or the exception's type and message.
// NewGuid and CreateVersion7 are random, so they're checked for their
// version, variant and timestamp bits. Usage: check-guid.sh [iterations] [seed]
using System;
using System.Text;
using S = System;
using Z = ZeroTest;

static class Program
{
    static Random R = new Random(12345);
    static int failures;
    static long checks;
    static int shown;
    static readonly System.Collections.Generic.Dictionary<string, int> perLabel = new();
    // How often .NET gave each result to Parse, ParseExact and the string
    // constructor: shows that the inputs reach every way parsing can fail.
    static readonly System.Collections.Generic.SortedDictionary<string, int> outcomes = new();

    static string Run(Func<string> f)
    {
        try { return f(); }
        catch (Exception e) { return "!" + e.GetType().Name + ": " + e.Message; }
    }

    static void Same(string label, string input, Func<string> zero, Func<string> net)
    {
        checks++;
        string a = Run(zero), b = Run(net);
        if (label.StartsWith("Parse") || label.StartsWith("ctor(string"))
        {
            string kind = b.StartsWith("!") ? label.Split(' ', '(')[0] + " " + b : label.Split(' ', '(')[0] + " ok";
            outcomes.TryGetValue(kind, out int seen);
            outcomes[kind] = seen + 1;
        }
        if (a == b)
            return;
        failures++;
        perLabel.TryGetValue(label, out int n);
        perLabel[label] = n + 1;
        if (n < 4 && shown < 200)
        {
            shown++;
            Console.WriteLine($"FAIL {label} [{Escape(input)}]\n  zero: {Escape(a)}\n  .NET: {Escape(b)}");
        }
    }

    static string Escape(string s)
    {
        var sb = new StringBuilder();
        foreach (char c in s)
            sb.Append(c < 0x20 || c > 0x7E ? $"\\u{(int)c:X4}" : c.ToString());
        return sb.ToString();
    }

    static byte[] Bytes()
    {
        byte[] b = new byte[16];
        switch (R.Next(5))
        {
            case 0: break;
            case 1: Array.Fill(b, (byte)0xFF); break;
            case 2: b[R.Next(16)] = (byte)R.Next(256); break;
            default: R.NextBytes(b); break;
        }
        return b;
    }

    static string Show(S.Guid g) => Convert.ToHexString(g.ToByteArray());
    static string Show(Z.Guid g) => Convert.ToHexString(g.ToByteArray());

    static readonly string[] Formats = { null, "", "D", "d", "N", "n", "B", "b", "P", "p", "X", "x", "G", "DD", " ", "Z" };

    // Unicode whitespace and near misses, for trimming and X's skipping.
    static readonly string[] Spaces = { " ", "\t", "\n", "\r", "\v", "\f", "\u0085", "\u00A0", "\u1680", "\u2000", "\u200A", "\u200B", "\u2028", "\u2029", "\u202F", "\u205F", "\u3000", "\uFEFF", "\u180E" };

    const string Alphabet = "0123456789abcdefABCDEFxX+-,{}()g ";

    static string Mutate(string s)
    {
        int count = R.Next(1, 4);
        var sb = new StringBuilder(s);
        for (int n = 0; n < count; n++)
        {
            int at = sb.Length == 0 ? 0 : R.Next(sb.Length + 1);
            switch (R.Next(12))
            {
                case 0: if (at < sb.Length) sb.Remove(at, 1); break;
                case 1: sb.Insert(at, Alphabet[R.Next(Alphabet.Length)]); break;
                case 2: if (at < sb.Length) sb[at] = Alphabet[R.Next(Alphabet.Length)]; break;
                case 3: sb.Insert(at, Spaces[R.Next(Spaces.Length)]); break;
                case 4: sb.Insert(0, Spaces[R.Next(Spaces.Length)]); sb.Append(Spaces[R.Next(Spaces.Length)]); break;
                case 5: if (at < sb.Length) sb[at] = (char)R.Next(0x80, 0x3100); break;
                case 6: sb.Insert(at, "0x"); break;
                case 7: sb.Insert(at, "+"); break;
                case 8: sb.Insert(at, new string('0', R.Next(1, 12))); break;
                case 9: if (at < sb.Length) sb[at] = char.ToUpperInvariant(sb[at]); break;
                case 10: sb.Insert(at, "\u00E9"); break;
                default: if (sb.Length > 0) sb.Length = R.Next(sb.Length); break;
            }
        }
        return sb.ToString();
    }

    // D with .NET's compatibility forms: "+" and/or "0x" eating into a group's length.
    static string Compat(S.Guid g)
    {
        string d = g.ToString("D");
        char[] c = d.ToCharArray();
        int[] starts = { 0, 9, 14, 19, 24 };
        int group = starts[R.Next(starts.Length)];
        string[] prefixes = { "0x", "0X", "+", "+0x", "+0X" };
        string p = prefixes[R.Next(prefixes.Length)];
        for (int i = 0; i < p.Length; i++)
            c[group + i] = p[i];
        return new string(c);
    }

    static string Text(S.Guid g)
    {
        switch (R.Next(11))
        {
            case 0: return Compat(g);
            case 1: return Mutate(Compat(g));
            case 2: return Mutate(g.ToString(Formats[R.Next(2, 12)]));
            case 3:
            {
                // X with whitespace, case changes, leading zeros, short groups or overflow.
                string x = g.ToString("X");
                var sb = new StringBuilder();
                foreach (char ch in x)
                {
                    if (R.Next(8) == 0) sb.Append(Spaces[R.Next(Spaces.Length)]);
                    sb.Append(R.Next(6) == 0 ? char.ToUpperInvariant(ch) : ch);
                    if (ch == 'x' && R.Next(6) == 0) sb.Append(new string('0', R.Next(1, 10)));
                    if (ch == 'x' && R.Next(10) == 0) sb.Append("+");
                    if (ch == 'x' && R.Next(10) == 0) sb.Append("0x");
                }
                if (R.Next(10) == 0) sb.Append('}');
                return R.Next(3) == 0 ? Mutate(sb.ToString()) : sb.ToString();
            }
            case 4:
            {
                var sb = new StringBuilder();
                int n = R.Next(0, 80);
                for (int i = 0; i < n; i++)
                    sb.Append("0123456789abcdefx-{}(), "[R.Next(24)]);
                return sb.ToString();
            }
            case 5: return Spaces[R.Next(Spaces.Length)] + g.ToString(Formats[R.Next(2, 12)]) + Spaces[R.Next(Spaces.Length)];
            case 6:
            {
                // Long text: X padded with runs of whitespace or zeros (the
                // parser reads it in place), or any format with long padding.
                string x = R.Next(4) == 0 ? g.ToString(Formats[R.Next(2, 12)]) : g.ToString("X");
                var sb = new StringBuilder();
                foreach (char ch in x)
                {
                    sb.Append(ch);
                    if (R.Next(12) == 0)
                        for (int n = R.Next(1, 60); n > 0; n--)
                            sb.Append(Spaces[R.Next(Spaces.Length)]);
                    if (ch == 'x' && R.Next(8) == 0)
                        sb.Append(new string('0', R.Next(1, 200)));
                }
                if (R.Next(4) == 0)
                    sb.Insert(0, new string(' ', R.Next(1, 300)));
                return R.Next(4) == 0 ? Mutate(sb.ToString()) : sb.ToString();
            }
            default: return g.ToString(Formats[R.Next(2, 12)]);
        }
    }

    // UTF-8 bytes of s, sometimes with an invalid byte or sequence put in.
    static byte[] Utf8(string s)
    {
        byte[] b = Encoding.UTF8.GetBytes(s);
        if (R.Next(10) != 0 || b.Length == 0)
            return b;
        var list = new System.Collections.Generic.List<byte>(b);
        byte[][] bad = { new byte[] { 0x80 }, new byte[] { 0xC0, 0xA0 }, new byte[] { 0xE2, 0x80 }, new byte[] { 0xED, 0xA0, 0x80 }, new byte[] { 0xFF }, new byte[] { 0xF4, 0x90, 0x80, 0x80 } };
        list.InsertRange(R.Next(list.Count + 1), bad[R.Next(bad.Length)]);
        return list.ToArray();
    }

    static string Result(bool ok, S.Guid g) => ok + " " + Show(g);
    static string Result(bool ok, Z.Guid g) => ok + " " + Show(g);

    static int Main(string[] args)
    {
        int iterations = args.Length > 0 ? int.Parse(args[0]) : 200000;
        R = new Random(args.Length > 1 ? int.Parse(args[1]) : 12345);

        Same("Empty", "", () => Show(Z.Guid.Empty), () => Show(S.Guid.Empty));
        Same("AllBitsSet", "", () => Show(Z.Guid.AllBitsSet), () => Show(S.Guid.AllBitsSet));
        Same("ctor(null byte[])", "", () => Show(new Z.Guid((byte[])null)), () => Show(new S.Guid((byte[])null)));
        Same("ctor(null string)", "", () => Show(new Z.Guid((string)null)), () => Show(new S.Guid((string)null)));
        Same("ctor(int,short,short,null)", "", () => Show(new Z.Guid(1, 2, 3, null)), () => Show(new S.Guid(1, 2, 3, null)));
        Same("Parse(null)", "", () => Show(Z.Guid.Parse((string)null)), () => Show(S.Guid.Parse((string)null)));
        Same("ParseExact(null, D)", "", () => Show(Z.Guid.ParseExact(null, "D")), () => Show(S.Guid.ParseExact(null, "D")));
        Same("ParseExact(s, null)", "", () => Show(Z.Guid.ParseExact("x", null)), () => Show(S.Guid.ParseExact("x", null)));
        Same("TryParse(null)", "", () => Result(Z.Guid.TryParse((string)null, out var z), z), () => Result(S.Guid.TryParse((string)null, out var s), s));
        Same("CompareTo(null)", "", () => Z.Guid.Empty.CompareTo(null).ToString(), () => S.Guid.Empty.CompareTo(null).ToString());
        Same("CompareTo(1)", "", () => Z.Guid.Empty.CompareTo(1).ToString(), () => S.Guid.Empty.CompareTo(1).ToString());
        Same("Equals(1)", "", () => Z.Guid.Empty.Equals(1).ToString(), () => S.Guid.Empty.Equals(1).ToString());
        foreach (long ms in new[] { -1L, 0L, 1L, 1_700_000_000_123L, 253402300799999L })
        {
            var zt = ms < 0 ? DateTimeOffset.UnixEpoch.AddMilliseconds(ms) : DateTimeOffset.FromUnixTimeMilliseconds(ms);
            // The random bits differ; compare the timestamp, version and variant.
            static string V7(Func<string> hex, int version, int variant) => hex().Substring(0, 12) + "/" + version + "/" + (variant >> 2);
            Same("CreateVersion7", ms.ToString(), () => { var g = Z.Guid.CreateVersion7(zt); return V7(() => g.ToString("N"), g.Version, g.Variant); },
                                                () => { var g = S.Guid.CreateVersion7(zt); return V7(() => g.ToString("N"), g.Version, g.Variant); });
        }
        for (int n = 0; n < 1000; n++)
        {
            var z = Z.Guid.NewGuid();
            Same("NewGuid version", "", () => z.Version + "/" + (z.Variant >> 2), () => "4/2");
            Same("NewGuid differs", "", () => (z != Z.Guid.NewGuid()).ToString(), () => "True");
            var v = Z.Guid.CreateVersion7();
            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            long stamp = Convert.ToInt64(v.ToString("N").Substring(0, 12), 16);
            Same("CreateVersion7()", "", () => (v.Version + "/" + (v.Variant >> 2) + "/" + (now - stamp < 1000 && stamp <= now)), () => "7/2/True");
        }

        for (int iteration = 0; iteration < iterations; iteration++)
        {
            byte[] bytes = Bytes();
            string hex = Convert.ToHexString(bytes);
            var sg = new S.Guid(bytes);
            var zg = new Z.Guid(bytes);
            bool big = R.Next(2) == 0;

            Same("ctor(span, bigEndian)", hex, () => Show(new Z.Guid(bytes, big)), () => Show(new S.Guid(bytes, big)));
            Same("ToByteArray(bigEndian)", hex, () => Convert.ToHexString(zg.ToByteArray(big)), () => Convert.ToHexString(sg.ToByteArray(big)));
            int size = R.Next(14, 18);
            Same("TryWriteBytes", hex, () => { var d = new byte[size]; bool ok = zg.TryWriteBytes(d); return ok + Convert.ToHexString(d); },
                                       () => { var d = new byte[size]; bool ok = sg.TryWriteBytes(d); return ok + Convert.ToHexString(d); });
            Same("TryWriteBytes(big)", hex, () => { var d = new byte[size]; bool ok = zg.TryWriteBytes(d, big, out int w); return ok + " " + w + Convert.ToHexString(d); },
                                            () => { var d = new byte[size]; bool ok = sg.TryWriteBytes(d, big, out int w); return ok + " " + w + Convert.ToHexString(d); });
            Same("GetHashCode", hex, () => zg.GetHashCode().ToString(), () => sg.GetHashCode().ToString());
            Same("Version/Variant", hex, () => zg.Version + "/" + zg.Variant, () => sg.Version + "/" + sg.Variant);
            int a = BitConverter.ToInt32(bytes, 0);
            short b = BitConverter.ToInt16(bytes, 4), c = BitConverter.ToInt16(bytes, 6);
            Same("ctor(int, short, short, ...)", hex,
                () => Show(new Z.Guid(a, b, c, bytes[8], bytes[9], bytes[10], bytes[11], bytes[12], bytes[13], bytes[14], bytes[15])),
                () => Show(new S.Guid(a, b, c, bytes[8], bytes[9], bytes[10], bytes[11], bytes[12], bytes[13], bytes[14], bytes[15])));
            Same("ctor(uint, ushort, ushort, ...)", hex,
                () => Show(new Z.Guid((uint)a, (ushort)b, (ushort)c, bytes[8], bytes[9], bytes[10], bytes[11], bytes[12], bytes[13], bytes[14], bytes[15])),
                () => Show(new S.Guid((uint)a, (ushort)b, (ushort)c, bytes[8], bytes[9], bytes[10], bytes[11], bytes[12], bytes[13], bytes[14], bytes[15])));
            byte[] tail = bytes.AsSpan(8, R.Next(10) == 0 ? R.Next(9) : 8).ToArray();
            Same("ctor(int, short, short, byte[])", hex, () => Show(new Z.Guid(a, b, c, tail)), () => Show(new S.Guid(a, b, c, tail)));
            byte[] odd = bytes.AsSpan(0, R.Next(10) == 0 ? R.Next(17) : 16).ToArray();
            Same("ctor(byte[])", hex, () => Show(new Z.Guid(odd)), () => Show(new S.Guid(odd)));

            // Order and equality against a near or random other.
            byte[] other = (byte[])bytes.Clone();
            if (R.Next(4) == 0) other = Bytes();
            else if (R.Next(3) != 0) other[R.Next(16)] = (byte)R.Next(256);
            var so = new S.Guid(other);
            var zo = new Z.Guid(other);
            string pair = hex + " " + Convert.ToHexString(other);
            Same("CompareTo", pair, () => zg.CompareTo(zo).ToString(), () => sg.CompareTo(so).ToString());
            Same("CompareTo(object)", pair, () => zg.CompareTo((object)zo).ToString(), () => sg.CompareTo((object)so).ToString());
            Same("operators", pair, () => $"{zg == zo}{zg != zo}{zg < zo}{zg <= zo}{zg > zo}{zg >= zo}{zg.Equals(zo)}{zg.Equals((object)zo)}",
                                    () => $"{sg == so}{sg != so}{sg < so}{sg <= so}{sg > so}{sg >= so}{sg.Equals(so)}{sg.Equals((object)so)}");

            // Formatting.
            string format = Formats[R.Next(Formats.Length)];
            Same("ToString(" + format + ")", hex, () => zg.ToString(format), () => sg.ToString(format));
            Same("ToString(" + format + ", null)", hex, () => zg.ToString(format, null), () => sg.ToString(format, null));
            int room = R.Next(30, 70);
            Same("TryFormat(" + format + ")", hex + " " + room,
                () => { var d = new char[room]; bool ok = zg.TryFormat(d, out int w, format); return ok + " " + w + " " + new string(d, 0, w); },
                () => { var d = new char[room]; bool ok = sg.TryFormat(d, out int w, format); return ok + " " + w + " " + new string(d, 0, w); });
            Same("TryFormat utf8(" + format + ")", hex + " " + room,
                () => { var d = new byte[room]; bool ok = zg.TryFormat(d, out int w, format); return ok + " " + w + " " + Encoding.ASCII.GetString(d, 0, w); },
                () => { var d = new byte[room]; bool ok = sg.TryFormat(d, out int w, format); return ok + " " + w + " " + Encoding.ASCII.GetString(d, 0, w); });
            if (iteration % 50 == 0)
                Same("ToString()", hex, () => zg.ToString() + ((IFormattable)zg).ToString("B", null), () => sg.ToString() + ((IFormattable)sg).ToString("B", null));

            // Parsing.
            string text = Text(sg);
            Same("Parse", text, () => Show(Z.Guid.Parse(text)), () => Show(S.Guid.Parse(text)));
            Same("ctor(string)", text, () => Show(new Z.Guid(text)), () => Show(new S.Guid(text)));
            Same("TryParse", text, () => Result(Z.Guid.TryParse(text, out var r), r), () => Result(S.Guid.TryParse(text, out var r), r));
            string exact = Formats[R.Next(Formats.Length)] ?? "D";
            Same("ParseExact(" + exact + ")", text, () => Show(Z.Guid.ParseExact(text, exact)), () => Show(S.Guid.ParseExact(text, exact)));
            Same("TryParseExact(" + exact + ")", text, () => Result(Z.Guid.TryParseExact(text, exact, out var r), r), () => Result(S.Guid.TryParseExact(text, exact, out var r), r));
            byte[] utf8 = Utf8(text);
            string shown = Convert.ToHexString(utf8);
            Same("Parse utf8", shown, () => Show(Z.Guid.Parse(utf8)), () => Show(S.Guid.Parse(utf8)));
            Same("TryParse utf8", shown, () => Result(Z.Guid.TryParse(utf8, out var r), r), () => Result(S.Guid.TryParse(utf8, out var r), r));
        }

        foreach (var (kind, n) in outcomes)
            Console.WriteLine($"  {n,8}  {kind}");
        foreach (var (label, n) in perLabel)
            Console.WriteLine($"  {label}: {n} failures");
        Console.WriteLine(failures == 0 ? $"OK: {checks} checks" : $"FAILED: {failures} of {checks} checks");
        return failures == 0 ? 0 : 1;
    }
}

namespace ZeroTest
{
    using System;

    static class Number
    {
        internal static ReadOnlySpan<char> AsSpan(string text) => text;
    }
}
