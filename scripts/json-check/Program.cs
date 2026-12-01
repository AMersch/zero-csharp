// Compares lib/'s Utf8JsonWriter, Utf8JsonReader and JsonDocument (built here in namespace
// ZeroJson) with .NET's System.Text.Json: random sequences of writer calls,
// right and wrong, with random options; and random documents, right and
// broken, read token by token, and read into JsonDocuments and looked at in every way. Everything observable must match: the bytes
// written, each token's type, position, depth and text, the values got from
// it, and each exception's type and message.
//
// Usage: dotnet run -- [iterations] [seed]

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Net = System.Text.Json;
using Zero = ZeroJson;

static class Program
{
    static Random s_random = new Random(1);
    static int s_failures;
    static int s_checks;

    static int Main(string[] args)
    {
        int iterations = args.Length > 0 ? int.Parse(args[0]) : 20000;
        int seed = args.Length > 1 ? int.Parse(args[1]) : 12345;
        s_random = new Random(seed);
        for (int i = 0; i < iterations && s_failures < 30; i++)
        {
            CheckWriter(i);
            CheckReader(i);
            CheckDocument(i);
        }
        Console.WriteLine($"{s_checks} checks, {s_failures} failures");
        return s_failures == 0 ? 0 : 1;
    }

    static void Fail(string what)
    {
        s_failures++;
        Console.WriteLine("FAIL " + what);
    }

    static string Outcome(Action action)
    {
        try
        {
            action();
            return "ok";
        }
        catch (Exception e)
        {
            string name = e.GetType().Name == "JsonReaderException" ? "JsonException" : e.GetType().Name;
            return name + ": " + e.Message;
        }
    }

    // f's value, or its exception as Outcome shows it.
    static string Value(Func<string> f)
    {
        string value = null;
        string outcome = Outcome(() => value = f());
        return outcome == "ok" ? value : outcome;
    }

    static string Show(string s)
    {
        var b = new StringBuilder();
        foreach (char c in s)
            b.Append(c >= 0x20 && c < 0x7F ? c.ToString() : $"\\u{(int)c:X4}");
        return b.ToString();
    }

    static string Show(ReadOnlySpan<byte> bytes)
    {
        var b = new StringBuilder();
        foreach (byte c in bytes)
            b.Append(c >= 0x20 && c < 0x7F ? ((char)c).ToString() : $"\\x{c:X2}");
        return b.ToString();
    }

    // ---- random text ----

    static string RandomString()
    {
        int length = s_random.Next(4) == 0 ? 0 : s_random.Next(12);
        var b = new StringBuilder();
        for (int i = 0; i < length; i++)
        {
            switch (s_random.Next(10))
            {
                case 0: b.Append((char)s_random.Next(0x20)); break;
                case 1: b.Append("\"\\/<>&'+`\u007F"[s_random.Next(10)]); break;
                case 2: b.Append((char)s_random.Next(0x80, 0x800)); break;
                case 3: b.Append((char)s_random.Next(0x800, 0x10000)); break; // lone surrogates too
                case 4: b.Append(char.ConvertFromUtf32(s_random.Next(0x10000, 0x110000) is int cp && (cp < 0xD800 || cp > 0xDFFF) ? cp : 0x1F600)); break;
                case 5: b.Append("\u2028\u2029\u00A0\uFEFF\uFFFE\uFFFF\u00AD\u0378\uE000\u3000"[s_random.Next(10)]); break;
                default: b.Append((char)s_random.Next(0x20, 0x7F)); break;
            }
        }
        return b.ToString();
    }

    static double RandomDouble()
    {
        switch (s_random.Next(6))
        {
            case 0: return BitConverter.Int64BitsToDouble((long)(s_random.NextDouble() * long.MaxValue) * (s_random.Next(2) * 2 - 1));
            case 1: return s_random.Next(-1000, 1000) / 8.0;
            case 2: return new[] { 0.0, -0.0, 1e20, 1e21, 1e-5, 1e-7, 5e-324, double.MaxValue, double.Epsilon, 0.1, 1.0 / 3, double.NaN, double.PositiveInfinity }[s_random.Next(13)];
            default: return (s_random.NextDouble() - 0.5) * Math.Pow(10, s_random.Next(-30, 30));
        }
    }

    static decimal RandomDecimal()
    {
        return new decimal(s_random.Next(), s_random.Next(4) == 0 ? s_random.Next() : 0, 0, s_random.Next(2) == 0, (byte)s_random.Next(29));
    }

    // ---- the writer ----

    static void CheckWriter(int iteration)
    {
        var netOptions = new Net.JsonWriterOptions();
        var zeroOptions = new Zero.JsonWriterOptions();
        if (s_random.Next(2) == 0) { netOptions.Indented = true; zeroOptions.Indented = true; }
        if (s_random.Next(3) == 0) { netOptions.Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping; zeroOptions.Encoder = Zero.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping; }
        if (s_random.Next(8) == 0) { netOptions.SkipValidation = true; zeroOptions.SkipValidation = true; }
        if (s_random.Next(8) == 0) { int d = s_random.Next(1, 5); netOptions.MaxDepth = d; zeroOptions.MaxDepth = d; }
        if (s_random.Next(6) == 0) { netOptions.IndentCharacter = '\t'; zeroOptions.IndentCharacter = '\t'; }
        if (s_random.Next(6) == 0) { int n = s_random.Next(0, 5); netOptions.IndentSize = n; zeroOptions.IndentSize = n; }
        if (s_random.Next(4) == 0) { string nl = s_random.Next(2) == 0 ? "\n" : "\r\n"; netOptions.NewLine = nl; zeroOptions.NewLine = nl; }

        var netOut = new ArrayBufferWriter<byte>();
        var zeroOut = new ArrayBufferWriter<byte>();
        var net = new Net.Utf8JsonWriter(netOut, netOptions);
        var zero = new Zero.Utf8JsonWriter(zeroOut, zeroOptions);
        var log = new StringBuilder();

        int steps = s_random.Next(1, 30);
        for (int step = 0; step < steps; step++)
        {
            int op = s_random.Next(28);
            string name = RandomString();
            int nameKind = s_random.Next(3);
            string text = s_random.Next(10) == 0 ? null : RandomString();
            double d = RandomDouble();
            decimal m = RandomDecimal();
            long l = s_random.NextInt64() >> s_random.Next(64);
            byte[] bytes = new byte[s_random.Next(8)];
            s_random.NextBytes(bytes);
            string raw = s_random.Next(3) == 0 ? RandomString() : RandomDocument(2);
            log.Append($"[{op} {Show(name)}|{(text == null ? "null" : Show(text))}|{d:R}|{m}|{l}] ");

            string a = Outcome(() => WriterOp(net, op, name, nameKind, text, d, m, l, bytes, raw));
            string b = Outcome(() => WriterOp(zero, op, name, nameKind, text, d, m, l, bytes, raw));
            // .NET bug: a comment's bad surrogate is looked up by its UTF-8 offset,
            // so the value named is wrong, or the lookup throws, after non-ASCII text.
            if (op == 20 && b.Contains("Invalid surrogate value") && (a.Contains("Invalid surrogate value") || a.StartsWith("IndexOutOfRangeException")))
                a = b;
            s_checks++;
            if (a != b)
            {
                Fail($"writer #{iteration} step {step}: .NET {a} / zero {b}\n  ops: {log}");
                return;
            }
            if (net.CurrentDepth != zero.CurrentDepth || net.BytesPending + net.BytesCommitted != zero.BytesPending + zero.BytesCommitted)
            {
                net.Flush(); zero.Flush();
                Fail($"writer #{iteration} step {step}: depth {net.CurrentDepth}/{zero.CurrentDepth} pending {net.BytesPending}/{zero.BytesPending}\n  ops: {log}\n  .NET {Show(netOut.WrittenSpan)}\n  zero {Show(zeroOut.WrittenSpan)}");
                return;
            }
        }
        net.Flush();
        zero.Flush();
        s_checks++;
        if (!netOut.WrittenSpan.SequenceEqual(zeroOut.WrittenSpan))
            Fail($"writer #{iteration} output:\n  .NET {Show(netOut.WrittenSpan)}\n  zero {Show(zeroOut.WrittenSpan)}\n  ops: {log}");
    }

    static void WriterOp(Net.Utf8JsonWriter w, int op, string name, int nameKind, string text, double d, decimal m, long l, byte[] bytes, string raw)
    {
        byte[] utf8Name = Encoding.UTF8.GetBytes(name);
        // A date of each kind, now and then on a whole second or day (the
        // fraction trimmed away), and an offset from -14 to +14 hours in minutes.
        long ticks = (long)((ulong)l % 3155378975999999999UL);
        if (l % 3 == 0) ticks -= ticks % TimeSpan.TicksPerSecond;
        if (l % 7 == 0) ticks -= ticks % TimeSpan.TicksPerDay;
        var date = new DateTime(ticks, (DateTimeKind)(int)((ulong)l % 3));
        long offsetMinutes = (long)((ulong)l % 1681) - 840;
        long utc = ticks - offsetMinutes * TimeSpan.TicksPerMinute;
        var dateOffset = utc < 0 || utc > DateTime.MaxValue.Ticks ? new DateTimeOffset(ticks, TimeSpan.Zero) : new DateTimeOffset(ticks, TimeSpan.FromMinutes(offsetMinutes));
        var guid = new Guid((int)l, (short)(l >> 32), (short)(l >> 48), 9, 8, 7, 6, 5, 4, 3, (byte)l);
        switch (op)
        {
            case 0: w.WriteStartObject(); break;
            case 1: w.WriteStartArray(); break;
            case 2: case 3: w.WriteEndObject(); break;
            case 4: case 5: w.WriteEndArray(); break;
            case 6: if (nameKind == 0) w.WritePropertyName(name); else if (nameKind == 1) w.WritePropertyName(name.AsSpan()); else w.WritePropertyName(utf8Name); break;
            case 7: w.WriteStringValue(text); break;
            case 8: if (text != null) w.WriteStringValue(Encoding.UTF8.GetBytes(text)); break;
            case 9: w.WriteNumberValue(d); break;
            case 10: w.WriteNumberValue((float)d); break;
            case 11: w.WriteNumberValue(m); break;
            case 12: w.WriteNumberValue(l); break;
            case 13: w.WriteNumberValue((int)l); break;
            case 14: w.WriteNumberValue((ulong)l); break;
            case 15: w.WriteBooleanValue(l % 2 == 0); break;
            case 16: w.WriteNullValue(); break;
            case 17: if (nameKind == 0) w.WriteStartObject(name); else w.WriteStartArray(utf8Name); break;
            case 18: if (nameKind == 0) w.WriteString(name, text); else if (nameKind == 1) w.WriteNumber(name.AsSpan(), l); else w.WriteBoolean(utf8Name, true); break;
            case 19: if (nameKind == 0) w.WriteNull(name); else w.WriteNumber(utf8Name, d); break;
            case 20: w.WriteCommentValue(text ?? "x*/y"); break;
            case 21: w.WriteBase64StringValue(bytes); break;
            case 22: w.WriteRawValue(raw); break;
            case 23: w.WriteStringValue(guid); break;
            case 24: if (nameKind == 0) w.WriteString(name, guid); else if (nameKind == 1) w.WriteString(name.AsSpan(), guid); else w.WriteString(utf8Name, guid); break;
            case 25: if (nameKind == 0) w.WriteStringValue(date); else if (nameKind == 1) w.WriteString(name.AsSpan(), date); else w.WriteString(utf8Name, date); break;
            case 26: if (nameKind == 0) w.WriteStringValue(dateOffset); else if (nameKind == 1) w.WriteString(name, dateOffset); else w.WriteString(utf8Name, dateOffset); break;
            default: w.WriteStringValue(name); break;
        }
    }

    static void WriterOp(Zero.Utf8JsonWriter w, int op, string name, int nameKind, string text, double d, decimal m, long l, byte[] bytes, string raw)
    {
        byte[] utf8Name = Encoding.UTF8.GetBytes(name);
        // A date of each kind, now and then on a whole second or day (the
        // fraction trimmed away), and an offset from -14 to +14 hours in minutes.
        long ticks = (long)((ulong)l % 3155378975999999999UL);
        if (l % 3 == 0) ticks -= ticks % TimeSpan.TicksPerSecond;
        if (l % 7 == 0) ticks -= ticks % TimeSpan.TicksPerDay;
        var date = new DateTime(ticks, (DateTimeKind)(int)((ulong)l % 3));
        long offsetMinutes = (long)((ulong)l % 1681) - 840;
        long utc = ticks - offsetMinutes * TimeSpan.TicksPerMinute;
        var dateOffset = utc < 0 || utc > DateTime.MaxValue.Ticks ? new DateTimeOffset(ticks, TimeSpan.Zero) : new DateTimeOffset(ticks, TimeSpan.FromMinutes(offsetMinutes));
        var guid = new Guid((int)l, (short)(l >> 32), (short)(l >> 48), 9, 8, 7, 6, 5, 4, 3, (byte)l);
        switch (op)
        {
            case 0: w.WriteStartObject(); break;
            case 1: w.WriteStartArray(); break;
            case 2: case 3: w.WriteEndObject(); break;
            case 4: case 5: w.WriteEndArray(); break;
            case 6: if (nameKind == 0) w.WritePropertyName(name); else if (nameKind == 1) w.WritePropertyName(name.AsSpan()); else w.WritePropertyName(utf8Name); break;
            case 7: w.WriteStringValue(text); break;
            case 8: if (text != null) w.WriteStringValue(Encoding.UTF8.GetBytes(text)); break;
            case 9: w.WriteNumberValue(d); break;
            case 10: w.WriteNumberValue((float)d); break;
            case 11: w.WriteNumberValue(m); break;
            case 12: w.WriteNumberValue(l); break;
            case 13: w.WriteNumberValue((int)l); break;
            case 14: w.WriteNumberValue((ulong)l); break;
            case 15: w.WriteBooleanValue(l % 2 == 0); break;
            case 16: w.WriteNullValue(); break;
            case 17: if (nameKind == 0) w.WriteStartObject(name); else w.WriteStartArray(utf8Name); break;
            case 18: if (nameKind == 0) w.WriteString(name, text); else if (nameKind == 1) w.WriteNumber(name.AsSpan(), l); else w.WriteBoolean(utf8Name, true); break;
            case 19: if (nameKind == 0) w.WriteNull(name); else w.WriteNumber(utf8Name, d); break;
            case 20: w.WriteCommentValue(text ?? "x*/y"); break;
            case 21: w.WriteBase64StringValue(bytes); break;
            case 22: w.WriteRawValue(raw); break;
            case 23: w.WriteStringValue(guid); break;
            case 24: if (nameKind == 0) w.WriteString(name, guid); else if (nameKind == 1) w.WriteString(name.AsSpan(), guid); else w.WriteString(utf8Name, guid); break;
            case 25: if (nameKind == 0) w.WriteStringValue(date); else if (nameKind == 1) w.WriteString(name.AsSpan(), date); else w.WriteString(utf8Name, date); break;
            case 26: if (nameKind == 0) w.WriteStringValue(dateOffset); else if (nameKind == 1) w.WriteString(name, dateOffset); else w.WriteString(utf8Name, dateOffset); break;
            default: w.WriteStringValue(name); break;
        }
    }

    // ---- documents ----

    static string Space()
    {
        switch (s_random.Next(12))
        {
            case 0: return " ";
            case 1: return "\n  ";
            case 2: return "\r\n\t";
            case 3: return "/*c*/";
            case 4: return "//l\n";
            default: return "";
        }
    }

    static string RandomNumber()
    {
        switch (s_random.Next(8))
        {
            case 0: return s_random.Next(-100, 100).ToString(CultureInfo.InvariantCulture);
            case 1: return s_random.NextInt64().ToString(CultureInfo.InvariantCulture);
            case 2: return ((ulong)s_random.NextInt64() * 3).ToString(CultureInfo.InvariantCulture);
            case 3: return RandomDouble() is double d && double.IsFinite(d) ? d.ToString("R", CultureInfo.InvariantCulture) : "1.5";
            case 4: return new[] { "0", "-0", "1e2", "1E+2", "1e-2", "1.0", "1.00", "-0.0", "1e400", "-1e400", "1e-400", "123456789012345678901234567890", "0.1e1", "2147483648", "-2147483649", "4294967296", "255", "256", "-129", "32768", "65536", "79228162514264337593543950335", "79228162514264337593543950336", "1.5e1", "10e-1" }[s_random.Next(25)];
            case 5: return RandomDecimal().ToString(CultureInfo.InvariantCulture);
            default: return s_random.Next(1000).ToString(CultureInfo.InvariantCulture);
        }
    }

    // A Guid in some format, now and then with a character escaped or changed:
    // for TryGetGuid, which takes only "D".
    static string GuidString()
    {
        var g = new Guid(s_random.Next(), (short)s_random.Next(), (short)s_random.Next(), 1, 2, 3, 4, 5, 6, 7, (byte)s_random.Next(256));
        string text = g.ToString(new[] { "D", "D", "D", "N", "B", "P", "X" }[s_random.Next(7)]);
        if (s_random.Next(3) == 0)
            text = text.ToUpperInvariant();
        var b = new StringBuilder("\"");
        foreach (char c in text)
        {
            int roll = s_random.Next(40);
            if (roll == 0) b.Append("\\u" + ((int)c).ToString(s_random.Next(2) == 0 ? "X4" : "x4"));
            else if (roll == 1) b.Append('g');
            else if (roll == 2) b.Append("\\ud800");
            else if (roll == 3) b.Append(' ');
            else b.Append(c);
        }
        if (s_random.Next(20) == 0) b.Append('0');
        return b.Append('"').ToString();
    }

    // An ISO 8601 date in one of the shapes .NET's reader takes, or one near
    // it: for TryGetDateTime and TryGetDateTimeOffset.
    static string DateString()
    {
        var b = new StringBuilder();
        int year = s_random.Next(8) switch { 0 => 0, 1 => 1, 2 => 9999, _ => s_random.Next(1, 10000) };
        b.Append(year.ToString("D4")).Append('-');
        b.Append(s_random.Next(10) == 0 ? s_random.Next(0, 100).ToString("D2") : s_random.Next(1, 13).ToString("D2")).Append('-');
        b.Append(s_random.Next(6) == 0 ? s_random.Next(28, 33).ToString("D2") : s_random.Next(1, 29).ToString("D2"));
        if (s_random.Next(5) != 0)
        {
            b.Append(s_random.Next(30) == 0 ? ' ' : 'T');
            b.Append(s_random.Next(12) == 0 ? "24" : s_random.Next(0, 25).ToString("D2")).Append(':');
            b.Append(s_random.Next(12) == 0 ? "00" : s_random.Next(0, 61).ToString("D2"));
            if (s_random.Next(4) != 0)
            {
                b.Append(':').Append(s_random.Next(0, 61).ToString("D2"));
                if (s_random.Next(3) == 0)
                {
                    b.Append('.');
                    int digits = s_random.Next(0, 19);
                    for (int i = 0; i < digits; i++)
                        b.Append(s_random.Next(3) == 0 ? '0' : (char)('0' + s_random.Next(10)));
                }
            }
            switch (s_random.Next(5))
            {
                case 0: b.Append('Z'); break;
                case 1: b.Append(s_random.Next(2) == 0 ? '+' : '-').Append(s_random.Next(0, 16).ToString("D2")); break;
                case 2: b.Append(s_random.Next(2) == 0 ? '+' : '-').Append(s_random.Next(0, 16).ToString("D2")).Append(':').Append(s_random.Next(0, 61).ToString("D2")); break;
            }
        }
        string text = b.ToString();
        var q = new StringBuilder("\"");
        foreach (char c in text)
        {
            int roll = s_random.Next(60);
            if (roll == 0) q.Append("\\u" + ((int)c).ToString("X4"));
            else if (roll == 1) q.Append('x');
            else q.Append(c);
        }
        return q.Append('"').ToString();
    }

    static string JsonString()
    {
        if (s_random.Next(5) == 0)
            return DateString();
        if (s_random.Next(6) == 0)
            return GuidString();
        var b = new StringBuilder("\"");
        int length = s_random.Next(8);
        for (int i = 0; i < length; i++)
        {
            switch (s_random.Next(12))
            {
                case 0: b.Append("\\n"); break;
                case 1: b.Append("\\\""); break;
                case 2: b.Append("\\u" + s_random.Next(0x10000).ToString("X4")); break;
                case 3: b.Append("\\ud83d\\ude00"); break;
                case 4: b.Append("\\/\\\\\\b\\f\\r\\t"[s_random.Next(12)] == '\\' ? "\\\\" : "\\t"); break;
                case 5: b.Append((char)s_random.Next(0x80, 0x3000)); break;
                case 6: b.Append("\U0001F600"); break;
                default: b.Append((char)s_random.Next(0x23, 0x7F) is char c && c != '\\' ? c : 'a'); break;
            }
        }
        return b.Append('"').ToString();
    }

    static string RandomDocument(int depth)
    {
        int kind = s_random.Next(depth > 0 ? 9 : 6);
        switch (kind)
        {
            case 0: return JsonString();
            case 1: case 2: return RandomNumber();
            case 3: return "true";
            case 4: return "false";
            case 5: return "null";
            case 6: case 7:
            {
                var b = new StringBuilder("{");
                int n = s_random.Next(4);
                for (int i = 0; i < n; i++)
                {
                    if (i > 0) b.Append(',');
                    b.Append(Space()).Append(JsonString()).Append(Space()).Append(':').Append(Space()).Append(RandomDocument(depth - 1)).Append(Space());
                }
                if (n > 0 && s_random.Next(10) == 0) b.Append(',');
                return b.Append('}').ToString();
            }
            default:
            {
                var b = new StringBuilder("[");
                int n = s_random.Next(4);
                for (int i = 0; i < n; i++)
                {
                    if (i > 0) b.Append(',');
                    b.Append(Space()).Append(RandomDocument(depth - 1)).Append(Space());
                }
                if (n > 0 && s_random.Next(10) == 0) b.Append(',');
                return b.Append(']').ToString();
            }
        }
    }

    static byte[] Mutate(byte[] text)
    {
        var list = new List<byte>(text);
        int count = s_random.Next(1, 3);
        for (int i = 0; i < count; i++)
        {
            int at = s_random.Next(list.Count + 1);
            string marks = " {}[],:\"\\/*-+.0123456789eEtrufalsn\n\x01\xff\xc3\xa9";
            byte b = (byte)marks[s_random.Next(marks.Length)];
            switch (s_random.Next(3))
            {
                case 0: list.Insert(at, b); break;
                case 1: if (at < list.Count) list.RemoveAt(at); break;
                default: if (at < list.Count) list[at] = b; break;
            }
        }
        return list.ToArray();
    }

    // ---- the reader ----

    static void CheckReader(int iteration)
    {
        string doc = Space() + RandomDocument(s_random.Next(5)) + Space();
        if (s_random.Next(10) == 0)
            doc += " " + RandomDocument(2);
        byte[] text = Encoding.UTF8.GetBytes(doc);
        if (s_random.Next(3) == 0)
            text = Mutate(text);

        var netOptions = new Net.JsonReaderOptions();
        var zeroOptions = new Zero.JsonReaderOptions();
        int comments = s_random.Next(3);
        netOptions.CommentHandling = (Net.JsonCommentHandling)comments;
        zeroOptions.CommentHandling = (Zero.JsonCommentHandling)comments;
        if (s_random.Next(3) == 0) { netOptions.AllowTrailingCommas = true; zeroOptions.AllowTrailingCommas = true; }
        if (s_random.Next(6) == 0) { netOptions.AllowMultipleValues = true; zeroOptions.AllowMultipleValues = true; }
        if (s_random.Next(6) == 0) { int d = s_random.Next(1, 4); netOptions.MaxDepth = d; zeroOptions.MaxDepth = d; }

        var net = new Net.Utf8JsonReader(text, netOptions);
        var zero = new Zero.Utf8JsonReader(text, zeroOptions);
        string probe = RandomString();
        for (int step = 0; step < 200; step++)
        {
            bool skip = s_random.Next(8) == 0;
            bool netRead = false, zeroRead = false;
            string a, b;
            if (skip)
            {
                a = Outcome(() => { });
                b = a;
                string sa = SkipNet(ref net), sb = SkipZero(ref zero);
                a = sa; b = sb;
                netRead = zeroRead = true;
            }
            else
            {
                a = ReadNet(ref net, out netRead);
                b = ReadZero(ref zero, out zeroRead);
            }
            s_checks++;
            if (a != b)
            {
                Fail($"reader #{iteration} step {step}{(skip ? " (skip)" : "")}: .NET {a} / zero {b}\n  options {comments} {netOptions.AllowTrailingCommas} {netOptions.AllowMultipleValues} {netOptions.MaxDepth}\n  text {Show(text)}");
                return;
            }
            if (!a.StartsWith("ok") || a == "ok false")
                return;
            string ta = TraceNet(ref net, probe), tb = TraceZero(ref zero, probe);
            s_checks++;
            if (ta != tb)
            {
                Fail($"reader #{iteration} step {step} token:\n  .NET {ta}\n  zero {tb}\n  text {Show(text)}");
                return;
            }
        }
    }

    static string ReadNet(ref Net.Utf8JsonReader r, out bool read)
    {
        try { read = r.Read(); return read ? "ok true" : "ok false"; }
        catch (Exception e) { read = false; return (e is Net.JsonException ? "JsonException" : e.GetType().Name) + ": " + e.Message; }
    }

    static string ReadZero(ref Zero.Utf8JsonReader r, out bool read)
    {
        try { read = r.Read(); return read ? "ok true" : "ok false"; }
        catch (Exception e) { read = false; return e.GetType().Name + ": " + e.Message; }
    }

    static string SkipNet(ref Net.Utf8JsonReader r)
    {
        try { r.Skip(); return "ok skip"; }
        catch (Exception e) { return (e is Net.JsonException ? "JsonException" : e.GetType().Name) + ": " + e.Message; }
    }

    static string SkipZero(ref Zero.Utf8JsonReader r)
    {
        try { r.Skip(); return "ok skip"; }
        catch (Exception e) { return e.GetType().Name + ": " + e.Message; }
    }

    static string Try(Func<string> f)
    {
        try { return f(); }
        catch (Exception e) { return (e is Net.JsonException ? "JsonException" : e.GetType().Name) + ": " + e.Message; }
    }

    delegate string NetF(ref Net.Utf8JsonReader r);
    delegate string ZeroF(ref Zero.Utf8JsonReader r);

    static string TryNet(ref Net.Utf8JsonReader r, NetF f)
    {
        try { var c = r; return f(ref c); }
        catch (Exception e) { return (e is Net.JsonException ? "JsonException" : e.GetType().Name) + ": " + e.Message; }
    }

    static string TryZero(ref Zero.Utf8JsonReader r, ZeroF f)
    {
        try { var c = r; return f(ref c); }
        catch (Exception e) { return e.GetType().Name + ": " + e.Message; }
    }

    static string TraceNet(ref Net.Utf8JsonReader r, string probe)
    {
        var b = new StringBuilder();
        b.Append($"{r.TokenType} start {r.TokenStartIndex} consumed {r.BytesConsumed} depth {r.CurrentDepth} escaped {r.ValueIsEscaped} value {Show(r.ValueSpan)}");
        b.Append(" | str ").Append(TryNet(ref r, (ref Net.Utf8JsonReader c) => { return Show(c.GetString() ?? "<null>"); }));
        if (r.TokenType == Net.JsonTokenType.String || r.TokenType == Net.JsonTokenType.PropertyName)
        {
            b.Append(" | eq ").Append(TryNet(ref r, (ref Net.Utf8JsonReader c) => { return c.ValueTextEquals(probe) + "/" + c.ValueTextEquals(Encoding.UTF8.GetBytes(probe)); }));
            b.Append(" | eqself ").Append(TryNet(ref r, (ref Net.Utf8JsonReader c) => { string s = c.GetString(); return c.ValueTextEquals(s) + "/" + c.ValueTextEquals(Encoding.UTF8.GetBytes(s)); }));
            b.Append(" | b64 ").Append(TryNet(ref r, (ref Net.Utf8JsonReader c) => { return c.TryGetBytesFromBase64(out byte[] v) ? Convert.ToHexString(v) : "no"; }));
            b.Append(" | guid ").Append(TryNet(ref r, (ref Net.Utf8JsonReader c) => { return c.TryGetGuid(out Guid v) ? v.ToString() : "no " + v; }));
            b.Append(" | getguid ").Append(TryNet(ref r, (ref Net.Utf8JsonReader c) => { return c.GetGuid().ToString(); }));
            b.Append(" | dt ").Append(TryNet(ref r, (ref Net.Utf8JsonReader c) => { return c.TryGetDateTime(out DateTime v) ? v.Ticks + "/" + v.Kind : "no " + v.Ticks; }));
            b.Append(" | getdt ").Append(TryNet(ref r, (ref Net.Utf8JsonReader c) => { var v = c.GetDateTime(); return v.Ticks + "/" + v.Kind; }));
            b.Append(" | dto ").Append(TryNet(ref r, (ref Net.Utf8JsonReader c) => { return c.TryGetDateTimeOffset(out DateTimeOffset v) ? v.Ticks + "@" + v.Offset.Ticks : "no " + v.Ticks; }));
            b.Append(" | getdto ").Append(TryNet(ref r, (ref Net.Utf8JsonReader c) => { var v = c.GetDateTimeOffset(); return v.Ticks + "@" + v.Offset.Ticks; }));
            b.Append(" | copy ").Append(TryNet(ref r, (ref Net.Utf8JsonReader c) => { Span<byte> dst = stackalloc byte[64]; int n = c.CopyString(dst); return Show(dst.Slice(0, n)); }));
            b.Append(" | small ").Append(TryNet(ref r, (ref Net.Utf8JsonReader c) => { Span<byte> dst = stackalloc byte[3]; int n = c.CopyString(dst); Span<char> cs = stackalloc char[2]; int m = c.CopyString(cs); return Show(dst.Slice(0, n)) + Show(new string(cs.Slice(0, m))); }));
        }
        if (r.TokenType == Net.JsonTokenType.Number)
        {
            b.Append(" | i32 ").Append(TryNet(ref r, (ref Net.Utf8JsonReader c) => { return c.TryGetInt32(out int v) ? v.ToString() : "no"; }));
            b.Append(" | i64 ").Append(TryNet(ref r, (ref Net.Utf8JsonReader c) => { return c.TryGetInt64(out long v) ? v.ToString() : "no"; }));
            b.Append(" | u64 ").Append(TryNet(ref r, (ref Net.Utf8JsonReader c) => { return c.TryGetUInt64(out ulong v) ? v.ToString() : "no"; }));
            b.Append(" | u8 ").Append(TryNet(ref r, (ref Net.Utf8JsonReader c) => { return c.TryGetByte(out byte v) ? v.ToString() : "no"; }));
            b.Append(" | i16 ").Append(TryNet(ref r, (ref Net.Utf8JsonReader c) => { return c.TryGetInt16(out short v) ? v.ToString() : "no"; }));
            b.Append(" | f64 ").Append(TryNet(ref r, (ref Net.Utf8JsonReader c) => { return c.TryGetDouble(out double v) ? BitConverter.DoubleToInt64Bits(v).ToString("X") : "no"; }));
            b.Append(" | f32 ").Append(TryNet(ref r, (ref Net.Utf8JsonReader c) => { return c.TryGetSingle(out float v) ? BitConverter.SingleToInt32Bits(v).ToString("X") : "no"; }));
            b.Append(" | dec ").Append(TryNet(ref r, (ref Net.Utf8JsonReader c) => { return c.TryGetDecimal(out decimal v) ? v.ToString(CultureInfo.InvariantCulture) : "no"; }));
            b.Append(" | geti ").Append(TryNet(ref r, (ref Net.Utf8JsonReader c) => { return c.GetInt32().ToString(); }));
        }
        else
        {
            b.Append(" | num ").Append(TryNet(ref r, (ref Net.Utf8JsonReader c) => { return c.GetInt32().ToString(); }));
        }
        b.Append(" | bool ").Append(TryNet(ref r, (ref Net.Utf8JsonReader c) => { return c.GetBoolean().ToString(); }));
        return b.ToString();
    }

    static string TraceZero(ref Zero.Utf8JsonReader r, string probe)
    {
        var b = new StringBuilder();
        b.Append($"{(Net.JsonTokenType)(int)r.TokenType} start {r.TokenStartIndex} consumed {r.BytesConsumed} depth {r.CurrentDepth} escaped {r.ValueIsEscaped} value {Show(r.ValueSpan)}");
        b.Append(" | str ").Append(TryZero(ref r, (ref Zero.Utf8JsonReader c) => { return Show(c.GetString() ?? "<null>"); }));
        if (r.TokenType == Zero.JsonTokenType.String || r.TokenType == Zero.JsonTokenType.PropertyName)
        {
            b.Append(" | eq ").Append(TryZero(ref r, (ref Zero.Utf8JsonReader c) => { return c.ValueTextEquals(probe) + "/" + c.ValueTextEquals(Encoding.UTF8.GetBytes(probe)); }));
            b.Append(" | eqself ").Append(TryZero(ref r, (ref Zero.Utf8JsonReader c) => { string s = c.GetString(); return c.ValueTextEquals(s) + "/" + c.ValueTextEquals(Encoding.UTF8.GetBytes(s)); }));
            b.Append(" | b64 ").Append(TryZero(ref r, (ref Zero.Utf8JsonReader c) => { return c.TryGetBytesFromBase64(out byte[] v) ? Convert.ToHexString(v) : "no"; }));
            b.Append(" | guid ").Append(TryZero(ref r, (ref Zero.Utf8JsonReader c) => { return c.TryGetGuid(out Guid v) ? v.ToString() : "no " + v; }));
            b.Append(" | getguid ").Append(TryZero(ref r, (ref Zero.Utf8JsonReader c) => { return c.GetGuid().ToString(); }));
            b.Append(" | dt ").Append(TryZero(ref r, (ref Zero.Utf8JsonReader c) => { return c.TryGetDateTime(out DateTime v) ? v.Ticks + "/" + v.Kind : "no " + v.Ticks; }));
            b.Append(" | getdt ").Append(TryZero(ref r, (ref Zero.Utf8JsonReader c) => { var v = c.GetDateTime(); return v.Ticks + "/" + v.Kind; }));
            b.Append(" | dto ").Append(TryZero(ref r, (ref Zero.Utf8JsonReader c) => { return c.TryGetDateTimeOffset(out DateTimeOffset v) ? v.Ticks + "@" + v.Offset.Ticks : "no " + v.Ticks; }));
            b.Append(" | getdto ").Append(TryZero(ref r, (ref Zero.Utf8JsonReader c) => { var v = c.GetDateTimeOffset(); return v.Ticks + "@" + v.Offset.Ticks; }));
            b.Append(" | copy ").Append(TryZero(ref r, (ref Zero.Utf8JsonReader c) => { Span<byte> dst = stackalloc byte[64]; int n = c.CopyString(dst); return Show(dst.Slice(0, n)); }));
            b.Append(" | small ").Append(TryZero(ref r, (ref Zero.Utf8JsonReader c) => { Span<byte> dst = stackalloc byte[3]; int n = c.CopyString(dst); Span<char> cs = stackalloc char[2]; int m = c.CopyString(cs); return Show(dst.Slice(0, n)) + Show(new string(cs.Slice(0, m))); }));
        }
        if (r.TokenType == Zero.JsonTokenType.Number)
        {
            b.Append(" | i32 ").Append(TryZero(ref r, (ref Zero.Utf8JsonReader c) => { return c.TryGetInt32(out int v) ? v.ToString() : "no"; }));
            b.Append(" | i64 ").Append(TryZero(ref r, (ref Zero.Utf8JsonReader c) => { return c.TryGetInt64(out long v) ? v.ToString() : "no"; }));
            b.Append(" | u64 ").Append(TryZero(ref r, (ref Zero.Utf8JsonReader c) => { return c.TryGetUInt64(out ulong v) ? v.ToString() : "no"; }));
            b.Append(" | u8 ").Append(TryZero(ref r, (ref Zero.Utf8JsonReader c) => { return c.TryGetByte(out byte v) ? v.ToString() : "no"; }));
            b.Append(" | i16 ").Append(TryZero(ref r, (ref Zero.Utf8JsonReader c) => { return c.TryGetInt16(out short v) ? v.ToString() : "no"; }));
            b.Append(" | f64 ").Append(TryZero(ref r, (ref Zero.Utf8JsonReader c) => { return c.TryGetDouble(out double v) ? BitConverter.DoubleToInt64Bits(v).ToString("X") : "no"; }));
            b.Append(" | f32 ").Append(TryZero(ref r, (ref Zero.Utf8JsonReader c) => { return c.TryGetSingle(out float v) ? BitConverter.SingleToInt32Bits(v).ToString("X") : "no"; }));
            b.Append(" | dec ").Append(TryZero(ref r, (ref Zero.Utf8JsonReader c) => { return c.TryGetDecimal(out decimal v) ? v.ToString(CultureInfo.InvariantCulture) : "no"; }));
            b.Append(" | geti ").Append(TryZero(ref r, (ref Zero.Utf8JsonReader c) => { return c.GetInt32().ToString(); }));
        }
        else
        {
            b.Append(" | num ").Append(TryZero(ref r, (ref Zero.Utf8JsonReader c) => { return c.GetInt32().ToString(); }));
        }
        b.Append(" | bool ").Append(TryZero(ref r, (ref Zero.Utf8JsonReader c) => { return c.GetBoolean().ToString(); }));
        return b.ToString();
    }

    // ---- the document ----

    static List<string> s_others = new List<string>();

    // Documents to compare with doc by DeepEquals: random ones, and doc with its
    // numbers spelled otherwise (1 -> 1.0, 1e0; 10 -> 1e1).
    static List<string> Others(string doc)
    {
        var others = new List<string> { RandomDocument(2), doc };
        others.Add(System.Text.RegularExpressions.Regex.Replace(doc, @"(?<![\w.eE+\-\\])(-?\d+)(?![\d.eE])", m => s_random.Next(2) == 0 ? m.Value + ".0" : m.Value + "e0"));
        others.Add(System.Text.RegularExpressions.Regex.Replace(doc, @"(?<![\w.eE+\-\\])(-?\d+)0(?![\d.eE])", "${1}e1"));
        others.Add("{\"b\":1,\"a\":[1,2],\"a\":2}");
        others.Add("{\"a\":[1.0,2e0],\"b\":10e-1,\"a\":2}");
        return others;
    }

    static void CheckDocument(int iteration)
    {
        string doc = Space() + RandomDocument(s_random.Next(5)) + Space();
        byte[] text = Encoding.UTF8.GetBytes(doc);
        if (s_random.Next(4) == 0)
            text = Mutate(text);
        int comments = s_random.Next(3) == 0 ? 1 : 0;
        if (s_random.Next(30) == 0) comments = 2;
        bool commas = s_random.Next(3) == 0;
        int depth = s_random.Next(6) == 0 ? s_random.Next(1, 4) : 0;
        int how = s_random.Next(3);
        string probe = s_random.Next(3) == 0 ? RandomString() : "a";
        s_others = Others(doc);
        string a = ParseNet(text, comments, commas, depth, how, probe);
        string b = ParseZero(text, comments, commas, depth, how, probe);
        s_checks++;
        if (a != b)
        {
            // The first line that differs.
            string[] la = a.Split('\n'), lb = b.Split('\n');
            int i = 0;
            while (i < la.Length && i < lb.Length && la[i] == lb[i]) i++;
            Fail($"document #{iteration} (how {how}, comments {comments}, commas {commas}, depth {depth}, probe {Show(probe)}):\n  .NET {(i < la.Length ? la[i] : "(end)")}\n  zero {(i < lb.Length ? lb[i] : "(end)")}\n  text {Show(text)}");
        }
    }

    static string DescribeNet(Net.JsonElement e, string probe, int depth)
    {
        var b = new StringBuilder();
        b.Append(e.ValueKind.ToString()).Append(" |").Append(Show(e.ToString())).Append("| raw |").Append(Show(e.GetRawText())).Append('|');
        b.Append(" str:").Append(Value(() => Show(e.GetString() ?? "(null)")));
        b.Append(" bool:").Append(Value(() => e.GetBoolean().ToString()));
        b.Append(" len:").Append(Value(() => e.GetArrayLength().ToString()));
        b.Append(" count:").Append(Value(() => e.GetPropertyCount().ToString()));
        b.Append(" prop:").Append(Value(() => e.GetProperty(probe).GetRawText()));
        b.Append(" i32:").Append(Value(() => e.GetInt32().ToString()));
        b.Append(" eq:").Append(Value(() => e.ValueEquals(probe).ToString()));
        b.Append(" eqnull:").Append(Value(() => e.ValueEquals((string)null).ToString()));
        b.Append(" b64:").Append(Value(() => e.TryGetBytesFromBase64(out byte[] bytes) ? Convert.ToHexString(bytes) : "no"));
        b.Append(" guid:").Append(Value(() => e.TryGetGuid(out Guid g) ? g.ToString() : "no")).Append(Value(() => e.GetGuid().ToString()));
        b.Append(" date:").Append(Value(() => e.TryGetDateTime(out DateTime d) ? d.ToString("O", CultureInfo.InvariantCulture) : "no")).Append(Value(() => e.GetDateTimeOffset().ToString("O", CultureInfo.InvariantCulture)));
        b.Append(" clone:").Append(Value(() => Show(e.Clone().GetRawText())));
        b.Append(" deep:").Append(Net.JsonElement.DeepEquals(e, e.Clone()));
        b.Append(" write:").Append(Value(() => WriteNet(e, false))).Append(" indented:").Append(Value(() => WriteNet(e, true)));
        b.Append('\n');
        switch (e.ValueKind)
        {
            case Net.JsonValueKind.Object:
                foreach (Net.JsonProperty p in e.EnumerateObject())
                {
                    b.Append(' ', depth * 2).Append("name |").Append(Show(p.Name)).Append("| prop |").Append(Show(p.ToString())).Append("| eq:").Append(p.NameEquals(probe)).Append(p.NameEquals(p.Name));
                    b.Append(" get:").Append(Value(() => Show(e.GetProperty(p.Name).GetRawText())));
                    b.Append(" try:").Append(e.TryGetProperty(Encoding.UTF8.GetBytes(p.Name), out Net.JsonElement found) ? Show(found.GetRawText()) : "none");
                    b.Append('\n').Append(' ', depth * 2).Append(DescribeNet(p.Value, probe, depth + 1));
                }
                break;
            case Net.JsonValueKind.Array:
                int n = e.GetArrayLength();
                b.Append(' ', depth * 2).Append("[n]:").Append(Value(() => e[n].GetRawText())).Append(" [-1]:").Append(Value(() => e[-1].GetRawText()));
                if (n > 0) b.Append(" [last]:").Append(Show(e[n - 1].GetRawText()));
                b.Append('\n');
                foreach (Net.JsonElement item in e.EnumerateArray())
                    b.Append(' ', depth * 2).Append(DescribeNet(item, probe, depth + 1));
                break;
            case Net.JsonValueKind.Number:
                b.Append(' ', depth * 2);
                b.Append(e.TryGetSByte(out sbyte v1) ? v1.ToString() : "-").Append(',');
                b.Append(e.TryGetByte(out byte v2) ? v2.ToString() : "-").Append(',');
                b.Append(e.TryGetInt16(out short v3) ? v3.ToString() : "-").Append(',');
                b.Append(e.TryGetUInt16(out ushort v4) ? v4.ToString() : "-").Append(',');
                b.Append(e.TryGetInt32(out int v5) ? v5.ToString() : "-").Append(',');
                b.Append(e.TryGetUInt32(out uint v6) ? v6.ToString() : "-").Append(',');
                b.Append(e.TryGetInt64(out long v7) ? v7.ToString() : "-").Append(',');
                b.Append(e.TryGetUInt64(out ulong v8) ? v8.ToString() : "-").Append(',');
                b.Append(e.TryGetSingle(out float v9) ? v9.ToString("R", CultureInfo.InvariantCulture) : "-").Append(',');
                b.Append(e.TryGetDouble(out double v10) ? v10.ToString("R", CultureInfo.InvariantCulture) : "-").Append(',');
                b.Append(e.TryGetDecimal(out decimal v11) ? v11.ToString(CultureInfo.InvariantCulture) : "-");
                b.Append(" get:").Append(Value(() => e.GetDouble().ToString("R", CultureInfo.InvariantCulture))).Append(Value(() => e.GetUInt64().ToString()));
                b.Append('\n');
                break;
        }
        return b.ToString();
    }

    static string WriteNet(Net.JsonElement e, bool indented)
    {
        var output = new ArrayBufferWriter<byte>();
        using (var w = new Net.Utf8JsonWriter(output, new Net.JsonWriterOptions { Indented = indented, NewLine = "\n" }))
            e.WriteTo(w);
        return Show(output.WrittenSpan);
    }

    static string ParseNet(byte[] text, int comments, bool commas, int depth, int how, string probe)
    {
        Net.JsonDocument document = null;
        string outcome = Outcome(() =>
        {
            var options = new Net.JsonDocumentOptions { AllowTrailingCommas = commas, CommentHandling = (Net.JsonCommentHandling)comments, MaxDepth = depth };
            if (how == 0)
                document = Net.JsonDocument.Parse(new ReadOnlyMemory<byte>(text), options);
            else if (how == 1)
                document = Net.JsonDocument.Parse(Encoding.UTF8.GetString(text), options);
            else
            {
                var reader = new Net.Utf8JsonReader(text, new Net.JsonReaderOptions { AllowTrailingCommas = commas, CommentHandling = (Net.JsonCommentHandling)comments, MaxDepth = depth });
                document = Net.JsonDocument.ParseValue(ref reader);
                document.Dispose();
                document = Net.JsonDocument.ParseValue(ref reader);
            }
        });
        if (document == null)
            return outcome;
        string description = Value(() => DescribeNet(document.RootElement, probe, 0));
        // DeepEquals with other documents: shuffled properties, other spellings of numbers.
        foreach (string other in s_others)
            description += " deq:" + Value(() => { using var o = Net.JsonDocument.Parse(other); return Net.JsonElement.DeepEquals(document.RootElement, o.RootElement).ToString(); });
        document.Dispose();
        return description + "\nafter dispose: " + Value(() => document.RootElement.ValueKind.ToString());
    }

    static string DescribeZero(Zero.JsonElement e, string probe, int depth)
    {
        var b = new StringBuilder();
        b.Append(e.ValueKind.ToString()).Append(" |").Append(Show(e.ToString())).Append("| raw |").Append(Show(e.GetRawText())).Append('|');
        b.Append(" str:").Append(Value(() => Show(e.GetString() ?? "(null)")));
        b.Append(" bool:").Append(Value(() => e.GetBoolean().ToString()));
        b.Append(" len:").Append(Value(() => e.GetArrayLength().ToString()));
        b.Append(" count:").Append(Value(() => e.GetPropertyCount().ToString()));
        b.Append(" prop:").Append(Value(() => e.GetProperty(probe).GetRawText()));
        b.Append(" i32:").Append(Value(() => e.GetInt32().ToString()));
        b.Append(" eq:").Append(Value(() => e.ValueEquals(probe).ToString()));
        b.Append(" eqnull:").Append(Value(() => e.ValueEquals((string)null).ToString()));
        b.Append(" b64:").Append(Value(() => e.TryGetBytesFromBase64(out byte[] bytes) ? Convert.ToHexString(bytes) : "no"));
        b.Append(" guid:").Append(Value(() => e.TryGetGuid(out Guid g) ? g.ToString() : "no")).Append(Value(() => e.GetGuid().ToString()));
        b.Append(" date:").Append(Value(() => e.TryGetDateTime(out DateTime d) ? d.ToString("O", CultureInfo.InvariantCulture) : "no")).Append(Value(() => e.GetDateTimeOffset().ToString("O", CultureInfo.InvariantCulture)));
        b.Append(" clone:").Append(Value(() => Show(e.Clone().GetRawText())));
        b.Append(" deep:").Append(Zero.JsonElement.DeepEquals(e, e.Clone()));
        b.Append(" write:").Append(Value(() => WriteZero(e, false))).Append(" indented:").Append(Value(() => WriteZero(e, true)));
        b.Append('\n');
        switch (e.ValueKind)
        {
            case Zero.JsonValueKind.Object:
                foreach (Zero.JsonProperty p in e.EnumerateObject())
                {
                    b.Append(' ', depth * 2).Append("name |").Append(Show(p.Name)).Append("| prop |").Append(Show(p.ToString())).Append("| eq:").Append(p.NameEquals(probe)).Append(p.NameEquals(p.Name));
                    b.Append(" get:").Append(Value(() => Show(e.GetProperty(p.Name).GetRawText())));
                    b.Append(" try:").Append(e.TryGetProperty(Encoding.UTF8.GetBytes(p.Name), out Zero.JsonElement found) ? Show(found.GetRawText()) : "none");
                    b.Append('\n').Append(' ', depth * 2).Append(DescribeZero(p.Value, probe, depth + 1));
                }
                break;
            case Zero.JsonValueKind.Array:
                int n = e.GetArrayLength();
                b.Append(' ', depth * 2).Append("[n]:").Append(Value(() => e[n].GetRawText())).Append(" [-1]:").Append(Value(() => e[-1].GetRawText()));
                if (n > 0) b.Append(" [last]:").Append(Show(e[n - 1].GetRawText()));
                b.Append('\n');
                foreach (Zero.JsonElement item in e.EnumerateArray())
                    b.Append(' ', depth * 2).Append(DescribeZero(item, probe, depth + 1));
                break;
            case Zero.JsonValueKind.Number:
                b.Append(' ', depth * 2);
                b.Append(e.TryGetSByte(out sbyte v1) ? v1.ToString() : "-").Append(',');
                b.Append(e.TryGetByte(out byte v2) ? v2.ToString() : "-").Append(',');
                b.Append(e.TryGetInt16(out short v3) ? v3.ToString() : "-").Append(',');
                b.Append(e.TryGetUInt16(out ushort v4) ? v4.ToString() : "-").Append(',');
                b.Append(e.TryGetInt32(out int v5) ? v5.ToString() : "-").Append(',');
                b.Append(e.TryGetUInt32(out uint v6) ? v6.ToString() : "-").Append(',');
                b.Append(e.TryGetInt64(out long v7) ? v7.ToString() : "-").Append(',');
                b.Append(e.TryGetUInt64(out ulong v8) ? v8.ToString() : "-").Append(',');
                b.Append(e.TryGetSingle(out float v9) ? v9.ToString("R", CultureInfo.InvariantCulture) : "-").Append(',');
                b.Append(e.TryGetDouble(out double v10) ? v10.ToString("R", CultureInfo.InvariantCulture) : "-").Append(',');
                b.Append(e.TryGetDecimal(out decimal v11) ? v11.ToString(CultureInfo.InvariantCulture) : "-");
                b.Append(" get:").Append(Value(() => e.GetDouble().ToString("R", CultureInfo.InvariantCulture))).Append(Value(() => e.GetUInt64().ToString()));
                b.Append('\n');
                break;
        }
        return b.ToString();
    }

    static string WriteZero(Zero.JsonElement e, bool indented)
    {
        var output = new ArrayBufferWriter<byte>();
        using (var w = new Zero.Utf8JsonWriter(output, new Zero.JsonWriterOptions { Indented = indented, NewLine = "\n" }))
            e.WriteTo(w);
        return Show(output.WrittenSpan);
    }

    static string ParseZero(byte[] text, int comments, bool commas, int depth, int how, string probe)
    {
        Zero.JsonDocument document = null;
        string outcome = Outcome(() =>
        {
            var options = new Zero.JsonDocumentOptions { AllowTrailingCommas = commas, CommentHandling = (Zero.JsonCommentHandling)comments, MaxDepth = depth };
            if (how == 0)
                document = Zero.JsonDocument.Parse(new ReadOnlyMemory<byte>(text), options);
            else if (how == 1)
                document = Zero.JsonDocument.Parse(Encoding.UTF8.GetString(text), options);
            else
            {
                var reader = new Zero.Utf8JsonReader(text, new Zero.JsonReaderOptions { AllowTrailingCommas = commas, CommentHandling = (Zero.JsonCommentHandling)comments, MaxDepth = depth });
                document = Zero.JsonDocument.ParseValue(ref reader);
                document.Dispose();
                document = Zero.JsonDocument.ParseValue(ref reader);
            }
        });
        if (document == null)
            return outcome;
        string description = Value(() => DescribeZero(document.RootElement, probe, 0));
        // DeepEquals with other documents: shuffled properties, other spellings of numbers.
        foreach (string other in s_others)
            description += " deq:" + Value(() => { using var o = Zero.JsonDocument.Parse(other); return Zero.JsonElement.DeepEquals(document.RootElement, o.RootElement).ToString(); });
        document.Dispose();
        return description + "\nafter dispose: " + Value(() => document.RootElement.ValueKind.ToString());
    }
}
