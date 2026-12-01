// Fuzzes zerocore's decimal (System/Decimal.cs, renamed ZDecimal by
// fuzz-decimal.sh) against .NET's: every operation's bits, or the exception
// and its message, must match. Parsing runs through zerocore's Number.Scan,
// first with the invariant culture's fast path, then with NumberFormatInfos
// of its own. Usage: fuzz-decimal.sh [iterations] [seed]
using CultureInfo = System.Globalization.CultureInfo;
using NumberStyles = System.Globalization.NumberStyles;
using System;
using System.Text;
using ZeroTest;
using G = System.Globalization;
using Z = ZeroTest;

static class Program
{
    static Random R = new Random(12345);
    static int failures;
    static long checks;

    static (decimal, ZDecimal) RandomPair()
    {
        int kind = R.Next(12);
        if (kind == 10)
        {
            // Edges: the extremes, one, and the smallest step.
            switch (R.Next(6))
            {
                case 0: return (decimal.MaxValue, ZDecimal.MaxValue);
                case 1: return (decimal.MinValue, ZDecimal.MinValue);
                case 2: return (decimal.One, ZDecimal.One);
                case 3: return (decimal.MinusOne, ZDecimal.MinusOne);
                case 4: return (new decimal(1, 0, 0, false, 28), new ZDecimal(1, 0, 0, false, 28));
                default: { bool s = R.Next(2) == 0; return (new decimal(-1, -1, -1, s, 28), new ZDecimal(-1, -1, -1, s, 28)); }
            }
        }
        int lo = 0, mid = 0, hi = 0;
        int limbs = R.Next(4);
        if (kind == 0) { lo = R.Next(0, 1000); }
        else if (kind == 11) { lo = R.Next(0, 4) * 5 * (int)Math.Pow(10, R.Next(0, 6)); }
        else
        {
            if (limbs >= 1) lo = R.Next(int.MinValue, int.MaxValue);
            if (limbs >= 2) mid = R.Next(int.MinValue, int.MaxValue);
            if (limbs >= 3) hi = R.Next(int.MinValue, int.MaxValue) >> R.Next(0, 32);
        }
        bool neg = R.Next(2) == 0;
        byte scale = (byte)(kind == 1 ? 0 : R.Next(0, 29));
        if (kind == 2 || kind == 11) scale = (byte)R.Next(0, 8);
        return (new decimal(lo, mid, hi, neg, scale), new ZDecimal(lo, mid, hi, neg, scale));
    }

    static string Bits(decimal d)
    {
        int[] b = decimal.GetBits(d);
        return $"{b[0]:x8} {b[1]:x8} {b[2]:x8} {b[3]:x8} ({d.ToString(CultureInfo.InvariantCulture)})";
    }

    static string Bits(ZDecimal d)
    {
        Span<int> b = stackalloc int[4];
        ZDecimal.GetBits(d, b);
        return $"{b[0]:x8} {b[1]:x8} {b[2]:x8} {b[3]:x8} ({d})";
    }

    static string Text(double d) => BitConverter.DoubleToInt64Bits(d).ToString("x16") + " " + d.ToString("R", CultureInfo.InvariantCulture);
    static string Text(float f) => BitConverter.SingleToInt32Bits(f).ToString("x8") + " " + f.ToString("R", CultureInfo.InvariantCulture);

    static void Check(string what, Func<string> expected, Func<string> actual)
    {
        checks++;
        string e, a;
        try { e = expected(); } catch (Exception ex) { e = ex.GetType().Name + ": " + ex.Message; }
        try { a = actual(); } catch (Exception ex) { a = ex.GetType().Name + ": " + ex.Message; }
        if (e != a)
        {
            failures++;
            string op = System.Text.RegularExpressions.Regex.Replace(what.Split(' ')[0], "[-0-9,].*", "");
            ByOp.TryGetValue(op, out int seen);
            ByOp[op] = seen + 1;
            if (seen < 3)
                Console.WriteLine($"{what}\n  .NET: {e}\n  zero: {a}");
        }
    }

    static readonly System.Collections.Generic.Dictionary<string, int> ByOp = new();

    static readonly NumberStyles[] Styles =
    {
        NumberStyles.Number, NumberStyles.Float, NumberStyles.Currency, NumberStyles.Any, NumberStyles.Integer,
        NumberStyles.None, NumberStyles.AllowDecimalPoint, NumberStyles.AllowThousands | NumberStyles.AllowDecimalPoint,
        NumberStyles.AllowExponent | NumberStyles.AllowDecimalPoint, NumberStyles.Float | NumberStyles.AllowThousands,
        NumberStyles.AllowParentheses | NumberStyles.AllowDecimalPoint, NumberStyles.AllowTrailingSign | NumberStyles.AllowTrailingWhite,
        NumberStyles.AllowCurrencySymbol | NumberStyles.AllowDecimalPoint, NumberStyles.AllowExponent | NumberStyles.AllowLeadingSign,
        NumberStyles.HexNumber, (NumberStyles)0x10000,
    };

    static readonly MidpointRounding[] Modes =
    {
        MidpointRounding.ToEven, MidpointRounding.AwayFromZero, MidpointRounding.ToZero,
        MidpointRounding.ToNegativeInfinity, MidpointRounding.ToPositiveInfinity,
    };

    static int Main(string[] args)
    {
        int n = args.Length > 0 ? int.Parse(args[0]) : 200000;
        if (args.Length > 1) R = new Random(int.Parse(args[1]));
        for (int i = 0; i < n; i++)
        {
            var (a, za) = RandomPair();
            var (b, zb) = RandomPair();
            string ab = $"{Bits(a)} , {Bits(b)}";
            Check("add " + ab, () => Bits(a + b), () => Bits(za + zb));
            Check("sub " + ab, () => Bits(a - b), () => Bits(za - zb));
            Check("mul " + ab, () => Bits(a * b), () => Bits(za * zb));
            Check("div " + ab, () => Bits(a / b), () => Bits(za / zb));
            Check("rem " + ab, () => Bits(a % b), () => Bits(za % zb));
            Check("cmp " + ab, () => decimal.Compare(a, b).ToString(), () => ZDecimal.Compare(za, zb).ToString());
            Check("str " + Bits(a), () => a.ToString(CultureInfo.InvariantCulture), () => za.ToString());
            int k = R.Next(0, 29);
            Check($"round{k} " + Bits(a), () => Bits(decimal.Round(a, k)), () => Bits(ZDecimal.Round(za, k)));
            MidpointRounding mode = Modes[R.Next(Modes.Length)];
            Check($"roundmode{k},{mode} " + Bits(a), () => Bits(decimal.Round(a, k, mode)), () => Bits(ZDecimal.Round(za, k, mode)));
            Check($"roundmode0,{mode} " + Bits(a), () => Bits(decimal.Round(a, mode)), () => Bits(ZDecimal.Round(za, mode)));
            Check("floor " + Bits(a), () => Bits(decimal.Floor(a)), () => Bits(ZDecimal.Floor(za)));
            Check("ceil " + Bits(a), () => Bits(decimal.Ceiling(a)), () => Bits(ZDecimal.Ceiling(za)));
            Check("trunc " + Bits(a), () => Bits(decimal.Truncate(a)), () => Bits(ZDecimal.Truncate(za)));
            Check("todouble " + Bits(a), () => Text((double)a), () => Text((double)za));
            Check("tolong " + Bits(a), () => ((long)a).ToString(), () => ((long)za).ToString());
            Check("toulong " + Bits(a), () => ((ulong)a).ToString(), () => ((ulong)za).ToString());
            Check("toint " + Bits(a), () => ((int)a).ToString(), () => ((int)za).ToString());
            Check("touint " + Bits(a), () => decimal.ToUInt32(a).ToString(), () => ZDecimal.ToUInt32(za).ToString());
            Check("toshort " + Bits(a), () => decimal.ToInt16(a).ToString(), () => ZDecimal.ToInt16(za).ToString());
            Check("tobyte " + Bits(a), () => decimal.ToByte(a).ToString(), () => ZDecimal.ToByte(za).ToString());
            Check("tosbyte " + Bits(a), () => decimal.ToSByte(a).ToString(), () => ZDecimal.ToSByte(za).ToString());
            // Convert rounds half to even first; zerocore's Convert is
            // decimal.Round then the cast.
            Check("convert " + Bits(a), () => Convert.ToInt32(a) + " " + Convert.ToInt64(a) + " " + Convert.ToByte(a),
                () => (int)ZDecimal.Round(za, 0) + " " + (long)ZDecimal.Round(za, 0) + " " + (byte)ZDecimal.Round(za, 0));
            Check("parse " + Bits(a), () => Bits(decimal.Parse(a.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture)),
                () => Bits(ZDecimal.Parse(za.ToString())));
            Check("hash " + ab, () => (a == b) ? "eq" : "ne",
                () => (za == zb) ? (za.GetHashCode() == zb.GetHashCode() ? "eq" : "HASH-DIFFERS") : "ne");

            // The rest of .NET 11's static members.
            Check("min " + ab, () => Bits(decimal.Min(a, b)), () => Bits(ZDecimal.Min(za, zb)));
            Check("max " + ab, () => Bits(decimal.Max(a, b)), () => Bits(ZDecimal.Max(za, zb)));
            Check("minmag " + ab, () => Bits(decimal.MinMagnitude(a, b)), () => Bits(ZDecimal.MinMagnitude(za, zb)));
            Check("maxmag " + ab, () => Bits(decimal.MaxMagnitude(a, b)), () => Bits(ZDecimal.MaxMagnitude(za, zb)));
            Check("copysign " + ab, () => Bits(decimal.CopySign(a, b)), () => Bits(ZDecimal.CopySign(za, zb)));
            var (c, zc) = RandomPair();
            Check("clamp " + ab + " , " + Bits(c), () => Bits(decimal.Clamp(a, b, c)), () => Bits(ZDecimal.Clamp(za, zb, zc)));
            Check("is " + Bits(a),
                () => $"{decimal.IsInteger(a)} {decimal.IsEvenInteger(a)} {decimal.IsOddInteger(a)} {decimal.IsNegative(a)} {decimal.IsPositive(a)} {decimal.IsCanonical(a)} {decimal.Sign(a)}",
                () => $"{ZDecimal.IsInteger(za)} {ZDecimal.IsEvenInteger(za)} {ZDecimal.IsOddInteger(za)} {ZDecimal.IsNegative(za)} {ZDecimal.IsPositive(za)} {ZDecimal.IsCanonical(za)} {ZDecimal.Sign(za)}");
            Check("oacy " + Bits(a), () => decimal.ToOACurrency(a).ToString(), () => ZDecimal.ToOACurrency(za).ToString());
            long cy = R.NextInt64(long.MinValue, long.MaxValue) >> R.Next(0, 63);
            if (R.Next(4) == 0) cy = cy / 10000 * 10000 + R.Next(0, 4) * 10;
            Check("fromoacy " + cy, () => Bits(decimal.FromOACurrency(cy)), () => Bits(ZDecimal.FromOACurrency(cy)));
            int[] bits = { R.Next(), R.Next(), R.Next(), R.Next(3) == 0 ? R.Next(int.MinValue, int.MaxValue) : (R.Next(0, 31) << 16) | (R.Next(2) << 31) };
            if (R.Next(20) == 0) Array.Resize(ref bits, R.Next(0, 6));
            string bitsText = string.Join(",", bits);
            Check("ctorbits " + bitsText, () => Bits(new decimal(bits)), () => Bits(new ZDecimal(bits)));
            Check("ctorspan " + bitsText, () => Bits(new decimal((ReadOnlySpan<int>)bits)), () => Bits(new ZDecimal((ReadOnlySpan<int>)bits)));
            int room = R.Next(0, 6);
            Check("trygetbits " + room + " " + Bits(a), () => { Span<int> d = stackalloc int[room]; return decimal.TryGetBits(a, d, out int w) + " " + w + " " + string.Join(",", d.ToArray()); },
                () => { Span<int> d = stackalloc int[room]; return ZDecimal.TryGetBits(za, d, out int w) + " " + w + " " + string.Join(",", d.ToArray()); });
            Check("getbits " + room + " " + Bits(a), () => { Span<int> d = stackalloc int[room]; return decimal.GetBits(a, d).ToString(); },
                () => { Span<int> d = stackalloc int[room]; return ZDecimal.GetBits(za, d).ToString(); });
            Check("getbitsarray " + Bits(a), () => string.Join(",", decimal.GetBits(a)), () => string.Join(",", ZDecimal.GetBits(za)));
            int size = R.Next(0, 40);
            Check("format8 " + size + " " + Bits(a), () => Utf8Format(a, "N2", size), () => Utf8Format(za, "N2", size));

            double dv = RandomDouble();
            Check("fromdouble " + dv.ToString("R", CultureInfo.InvariantCulture), () => Bits((decimal)dv), () => Bits((ZDecimal)dv));
            long lv = R.NextInt64(long.MinValue, long.MaxValue) >> R.Next(0, 63);
            Check("fromlong " + lv, () => Bits((decimal)lv), () => Bits((ZDecimal)lv));
            float fv = (float)RandomDouble();
            Check("fromfloat " + fv.ToString("R", CultureInfo.InvariantCulture), () => Bits((decimal)fv), () => Bits((ZDecimal)fv));
            Check("tofloat " + Bits(a), () => Text((float)a), () => Text((float)za));

            // Math.Round on double and float, every mode.
            int digits = R.Next(-1, 17);
            Check($"mathround{digits},{mode} {Text(dv)}", () => Text(Math.Round(dv, digits, mode)), () => Text(ZMath.Round(dv, digits, mode)));
            Check($"mathroundmode{mode} {Text(dv)}", () => Text(Math.Round(dv, mode)), () => Text(ZMath.Round(dv, 0, mode)));
            int fdigits = R.Next(-1, 8);
            Check($"mathfround{fdigits},{mode} {Text(fv)}", () => Text(MathF.Round(fv, fdigits, mode)), () => Text(ZMathF.Round(fv, fdigits, mode)));

            string text = RandomText();
            Check("parsetext " + text, () => Bits(decimal.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture)),
                () => Bits(ZDecimal.Parse(text, NumberStyles.Float, null)));
            CheckParse(RandomStyledText(), null, null);
        }
        Check("roundmode bad", () => Bits(decimal.Round(1.5m, (MidpointRounding)7)), () => Bits(ZDecimal.Round(ZDecimal.One, (MidpointRounding)7)));
        Check("roundmode baddigits", () => Bits(decimal.Round(1.5m, 29, MidpointRounding.ToZero)), () => Bits(ZDecimal.Round(ZDecimal.One, 29, MidpointRounding.ToZero)));
        Check("mathround bad", () => Text(Math.Round(1.5, 2, (MidpointRounding)(-1))), () => Text(ZMath.Round(1.5, 2, (MidpointRounding)(-1))));
        Check("parse null", () => Bits(decimal.Parse((string)null)), () => Bits(ZDecimal.Parse((string)null)));
        Check("tryparse null", () => decimal.TryParse((string)null, out _).ToString(), () => ZDecimal.TryParse((string)null, out _).ToString());
        Check("ctorbits null", () => Bits(new decimal((int[])null)), () => Bits(new ZDecimal((int[])null)));
        Check("hash 1.0/1.00", () => "eq", () => new ZDecimal(10, 0, 0, false, 1).GetHashCode() == new ZDecimal(100, 0, 0, false, 2).GetHashCode() ? "eq" : "ne");

        // Symbols of their own: the culture path of Number.Scan.
        var cultures = new (G.NumberFormatInfo, Z.NumberFormatInfo)[]
        {
            Symbols(",", ".", "€", ",", "."),
            Symbols(",", " ", "kr", ",", " "),
            Symbols(".", "'", "CHF", ".", "'"),
            Symbols("<>", "--", "$$", ".", ","),
        };
        foreach (var (g, z) in cultures)
        {
            g.NegativeSign = R.Next(2) == 0 ? "-" : "−";
            z.NegativeSign = g.NegativeSign;
        }
        for (int i = 0; i < n / 4; i++)
        {
            var (g, z) = cultures[R.Next(cultures.Length)];
            CheckParse(RandomStyledText(g), g, z);
        }
        for (int i = 0; i < n / 20; i++)
            CheckParse(RandomStyledText(), null, null);

        foreach (var kv in ByOp)
            Console.WriteLine($"  {kv.Key}: {kv.Value}");
        Console.WriteLine($"{checks} checks, {failures} failures");
        return failures == 0 ? 0 : 1;
    }

    static (G.NumberFormatInfo, Z.NumberFormatInfo) Symbols(string point, string group, string currency, string currencyPoint, string currencyGroup)
    {
        var g = (G.NumberFormatInfo)G.NumberFormatInfo.InvariantInfo.Clone();
        var z = (Z.NumberFormatInfo)Z.NumberFormatInfo.InvariantInfo.Clone();
        g.NumberDecimalSeparator = z.NumberDecimalSeparator = point;
        g.NumberGroupSeparator = z.NumberGroupSeparator = group;
        g.CurrencySymbol = z.CurrencySymbol = currency;
        g.CurrencyDecimalSeparator = z.CurrencyDecimalSeparator = currencyPoint;
        g.CurrencyGroupSeparator = z.CurrencyGroupSeparator = currencyGroup;
        return (g, z);
    }

    // Every overload that reads text, with each style, against .NET's.
    static void CheckParse(string text, G.NumberFormatInfo g, Z.NumberFormatInfo z)
    {
        IFormatProvider gp = g ?? (IFormatProvider)CultureInfo.InvariantCulture;
        NumberStyles style = Styles[R.Next(Styles.Length)];
        string label = $"parsestyle {style} [{text}]" + (g == null ? "" : " " + g.NumberDecimalSeparator);
        Check(label, () => Bits(decimal.Parse(text, style, gp)), () => Bits(ZDecimal.Parse(text, style, z)));
        Check("tryparse" + label, () => decimal.TryParse(text, style, gp, out decimal v) + " " + Bits(v),
            () => ZDecimal.TryParse(text, style, z, out ZDecimal v) + " " + Bits(v));
        if (R.Next(4) == 0)
        {
            byte[] utf8 = Encoding.UTF8.GetBytes(text);
            Check("parse8" + label, () => Bits(decimal.Parse(utf8, style, gp)), () => Bits(ZDecimal.Parse(utf8, style, z)));
            Check("tryparse8" + label, () => decimal.TryParse(utf8, style, gp, out decimal v) + " " + Bits(v),
                () => ZDecimal.TryParse(utf8, style, z, out ZDecimal v) + " " + Bits(v));
        }
        if (g == null && R.Next(4) == 0)
        {
            Check("parsedefault " + text, () => Bits(decimal.Parse(text, CultureInfo.InvariantCulture)), () => Bits(ZDecimal.Parse(text)));
            Check("parsespan " + text, () => Bits(decimal.Parse(text.AsSpan(), provider: CultureInfo.InvariantCulture)), () => Bits(ZDecimal.Parse(text.AsSpan())));
            Check("tryparsedefault " + text, () => decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal v) + " " + Bits(v),
                () => ZDecimal.TryParse(text, out ZDecimal v) + " " + Bits(v));
        }
    }

    static string Utf8Format(decimal d, string format, int size)
    {
        Span<byte> buffer = stackalloc byte[size];
        return d.TryFormat(buffer, out int written, format, CultureInfo.InvariantCulture) + " " + Encoding.UTF8.GetString(buffer.Slice(0, written));
    }

    static string Utf8Format(ZDecimal d, string format, int size)
    {
        Span<byte> buffer = stackalloc byte[size];
        return d.TryFormat(buffer, out int written, format, null) + " " + Encoding.UTF8.GetString(buffer.Slice(0, written));
    }

    static double RandomDouble()
    {
        switch (R.Next(6))
        {
            case 0: return Math.Round(R.NextDouble() * 1000, R.Next(0, 6)) * (R.Next(2) == 0 ? -1 : 1);
            case 1: return R.NextDouble() * Math.Pow(10, R.Next(-30, 30));
            case 2: return R.Next(-100000, 100000) / 100.0;
            case 3: return BitConverter.Int64BitsToDouble(R.NextInt64());
            // Halfway at some digit: 2.5, 0.125, 1.005.
            case 4: return (R.Next(-100000, 100000) + 0.5) / Math.Pow(10, R.Next(0, 6));
            default: return R.NextDouble();
        }
    }

    static string Digits(int count)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < count; i++) sb.Append((char)('0' + R.Next(10)));
        return sb.ToString();
    }

    static string RandomText()
    {
        var sb = new StringBuilder();
        if (R.Next(3) == 0) sb.Append('-');
        sb.Append(Digits(R.Next(0, 32)));
        if (R.Next(2) == 0)
            sb.Append('.').Append(Digits(R.Next(0, 35)));
        if (sb.Length == 0 || sb.ToString() == "-" || sb.ToString().EndsWith(".") && sb.Length == 1) sb.Append('0');
        if (R.Next(6) == 0) sb.Append('e').Append(R.Next(-30, 30));
        return sb.ToString();
    }

    // Text of every shape the styles take or refuse: white space, signs at
    // either end, parentheses, currency symbols, group separators, exponents,
    // and digit runs that end exactly on a tie past the 29th digit.
    static string RandomStyledText(G.NumberFormatInfo info = null)
    {
        string point = info?.NumberDecimalSeparator ?? ".";
        string group = info?.NumberGroupSeparator ?? ",";
        string currency = info?.CurrencySymbol ?? "¤";
        string minus = info?.NegativeSign ?? "-";
        if (info != null && R.Next(3) == 0)
        {
            point = info.CurrencyDecimalSeparator;
            group = info.CurrencyGroupSeparator;
        }
        var sb = new StringBuilder();
        if (R.Next(4) == 0) sb.Append(R.Next(2) == 0 ? " " : "\t ");
        bool parens = R.Next(12) == 0;
        if (parens) sb.Append('(');
        if (R.Next(6) == 0) sb.Append(currency);
        if (R.Next(3) == 0) sb.Append(R.Next(3) == 0 ? "+" : minus);
        if (R.Next(10) == 0) sb.Append(' ');
        switch (R.Next(5))
        {
            case 0:
                // Grouped: 1,234,567.
                sb.Append(R.Next(1, 1000));
                for (int g = R.Next(0, 9); g > 0; g--) sb.Append(group).Append(Digits(3));
                break;
            case 1:
                // A tie, or a hair off one, past the last digit kept.
                sb.Append(Digits(R.Next(1, 30))).Append(R.Next(2) == 0 ? "5" : "4").Append('0', R.Next(0, 20));
                if (R.Next(2) == 0) sb.Append('1');
                break;
            case 2:
                sb.Append('0', R.Next(0, 4)).Append(Digits(R.Next(0, 50)));
                break;
            default:
                sb.Append(Digits(R.Next(1, 12)));
                break;
        }
        if (R.Next(2) == 0)
        {
            sb.Append(point);
            if (R.Next(5) == 0)
                sb.Append(Digits(R.Next(20, 40))).Append('5').Append('0', R.Next(0, 12));
            else
                sb.Append(Digits(R.Next(0, 12)));
            if (R.Next(8) == 0) sb.Append('0', R.Next(1, 20));
        }
        if (R.Next(5) == 0) sb.Append(R.Next(2) == 0 ? 'e' : 'E').Append(R.Next(3) == 0 ? "+" : R.Next(2) == 0 ? minus : "").Append(R.Next(0, 40));
        if (R.Next(10) == 0) sb.Append(R.Next(2) == 0 ? "-" : "+");
        if (R.Next(10) == 0) sb.Append(currency);
        if (parens && R.Next(5) != 0) sb.Append(')');
        if (R.Next(4) == 0) sb.Append(R.Next(2) == 0 ? " " : " \n");
        if (R.Next(30) == 0) sb.Append('\0');
        if (R.Next(40) == 0) sb.Insert(R.Next(sb.Length + 1), "x");
        if (R.Next(60) == 0) return R.Next(3) switch { 0 => "", 1 => " ", _ => point };
        return sb.ToString();
    }
}

namespace ZeroTest
{
    // What the copied files take from the rest of zerocore.
    static unsafe partial class Number
    {
        internal static string FromChars(char* chars, int length) => new string(chars, 0, length);
        internal static ReadOnlySpan<char> AsSpan(string text) => text;
        // Number.cs isn't copied; only a current culture with symbols of its own uses this.
        internal static string IntegerToString(ulong raw, bool signed, int bits, string format, IFormatProvider provider) => throw new NotSupportedException();

        // Number.cs's, writing into an array.
        internal static string DecimalToString(ulong lo64, uint hi32, int scale, bool negative, string format, IFormatProvider provider)
        {
            char[] chars = new char[4096];
            if (!TryFormatDecimal(lo64, hi32, scale, negative, chars, out int written, format, provider))
                throw new NotSupportedException("longer than 4096 chars");
            return new string(chars, 0, written);
        }

        internal static bool TryFormatDecimal(ulong lo64, uint hi32, int scale, bool negative, Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider provider)
        {
            char letter = ParseFormat(format, out int precision);
            NumberFormatInfo info = InfoFor(provider, letter, ref precision);
            fixed (char* chars = destination)
            {
                var sink = new Sink(chars, destination.Length) { Info = info };
                FormatDecimal(lo64, hi32, scale, negative, letter, precision, ref sink);
                charsWritten = sink.Fits ? sink.Length : 0;
                return sink.Fits;
            }
        }
    }

    // What the copied files ask of CultureInfo: the invariant culture.
    public class CultureInfo : IFormatProvider
    {
        public static CultureInfo CurrentCulture { get; } = new CultureInfo();
        public NumberFormatInfo NumberFormat => NumberFormatInfo.InvariantInfo;
        public object GetFormat(Type formatType) => null;
    }

    // What Decimal.cs and the rounding overloads take from Math.
    static partial class ZMath
    {
        internal static int Max(int a, int b) => Math.Max(a, b);
        internal static int Min(int a, int b) => Math.Min(a, b);
        internal static double Pow(double x, double y) => Math.Pow(x, y);
        internal static double Round(double x) => Math.Round(x);
        internal static double Truncate(double x) => Math.Truncate(x);
        internal static double Floor(double x) => Math.Floor(x);
        internal static double Ceiling(double x) => Math.Ceiling(x);
        internal static double Abs(double x) => Math.Abs(x);
        internal static double CopySign(double x, double y) => Math.CopySign(x, y);
    }

    static partial class ZMathF
    {
        internal static float Round(float x) => MathF.Round(x);
        internal static float Truncate(float x) => MathF.Truncate(x);
        internal static float Floor(float x) => MathF.Floor(x);
        internal static float Ceiling(float x) => MathF.Ceiling(x);
        internal static float Abs(float x) => MathF.Abs(x);
        internal static float CopySign(float x, float y) => MathF.CopySign(x, y);
    }
}
