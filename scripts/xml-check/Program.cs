// Compares lib/'s XmlWriter (built here in namespace ZeroXml) with .NET's
// System.Xml: random sequences of writer calls, right and wrong, with
// random settings. The text written and each exception's type and message
// must match.
//
// Usage: dotnet run -- [iterations] [seed]

using System;
using System.Collections.Generic;
using System.Text;
using Net = System.Xml;
using Zero = ZeroXml;

static class Program
{
    static Random s_random = new Random(1);
    static int s_failures;
    static int s_checks;

    static int Main(string[] args)
    {
        int iterations = args.Length > 0 ? int.Parse(args[0]) : 20000;
        s_random = new Random(args.Length > 1 ? int.Parse(args[1]) : 12345);
        for (int i = 0; i < iterations && s_failures < 30; i++)
            CheckWriter(i);
        Console.WriteLine($"{s_checks} checks, {s_failures} failures");
        return s_failures == 0 ? 0 : 1;
    }

    static string Show(string s)
    {
        var b = new StringBuilder();
        foreach (char c in s)
            b.Append(c >= 0x20 && c < 0x7F ? c.ToString() : $"\\u{(int)c:X4}");
        return b.ToString();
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
            return e.GetType().Name + ": " + e.Message;
        }
    }

    // ---- random input ----

    static T Pick<T>(params T[] items) => items[s_random.Next(items.Length)];

    static string RandomName()
    {
        switch (s_random.Next(14))
        {
            case 0: return Pick("", null, "1a", "a b", "a:b", ":a", "a:", "-x", "\u00E9", "x.y-z_1", "xmlns", "xml", "XML");
            default: return Pick("a", "b", "c", "item", "root", "x");
        }
    }

    static string RandomPrefix() => s_random.Next(3) switch
    {
        0 => null,
        1 => Pick("", "p", "q", "xml", "xmlns", "1p"),
        _ => Pick("p", "q"),
    };

    static string RandomNs() => s_random.Next(3) switch
    {
        0 => null,
        1 => Pick("", "urn:a", "urn:b", "http://www.w3.org/XML/1998/namespace", "http://www.w3.org/2000/xmlns/"),
        _ => Pick("urn:a", "urn:b"),
    };

    static string RandomText()
    {
        int length = s_random.Next(4) == 0 ? 0 : s_random.Next(8);
        var b = new StringBuilder();
        for (int i = 0; i < length; i++)
        {
            switch (s_random.Next(12))
            {
                case 0: b.Append(Pick('&', '<', '>', '"', '\'')); break;
                case 1: b.Append(Pick('\n', '\r', '\t')); break;
                case 2: b.Append(Pick("\r\n", "]]>", "--", "?>", "-")); break;
                case 3: b.Append((char)s_random.Next(0x20)); break;
                case 4: b.Append(Pick('\uD800', '\uDC00', '\uFFFE', '\uFFFF', '\u0085', '\u2028', '\u00E9', '\u00A0')); break;
                case 5: b.Append("😀"); break;
                default: b.Append((char)s_random.Next('a', 'z' + 1)); break;
            }
        }
        if (s_random.Next(20) == 0) return null;
        return b.ToString();
    }

    // ---- the writer ----

    static void CheckWriter(int iteration)
    {
        var net = new Net.XmlWriterSettings();
        var zero = new Zero.XmlWriterSettings();
        string settings = "";
        void Set(string name, Action a, Action b) { a(); b(); settings += name + " "; }
        if (s_random.Next(2) == 0) Set("indent", () => net.Indent = true, () => zero.Indent = true);
        if (s_random.Next(4) == 0) Set("attrlines", () => net.NewLineOnAttributes = true, () => zero.NewLineOnAttributes = true);
        if (s_random.Next(3) == 0) Set("nodecl", () => net.OmitXmlDeclaration = true, () => zero.OmitXmlDeclaration = true);
        int level = s_random.Next(3);
        Set("level" + level, () => net.ConformanceLevel = (Net.ConformanceLevel)level, () => zero.ConformanceLevel = (Zero.ConformanceLevel)level);
        int newLines = s_random.Next(3);
        Set("newlines" + newLines, () => net.NewLineHandling = (Net.NewLineHandling)newLines, () => zero.NewLineHandling = (Zero.NewLineHandling)newLines);
        string nl = Pick("\n", "\r\n", "\n");
        Set("nl" + (nl.Length), () => net.NewLineChars = nl, () => zero.NewLineChars = nl);
        string ind = Pick("  ", "\t", " ");
        Set("ind" + Show(ind), () => net.IndentChars = ind, () => zero.IndentChars = ind);
        if (s_random.Next(6) == 0) Set("nocheck", () => net.CheckCharacters = false, () => zero.CheckCharacters = false);
        if (s_random.Next(6) == 0) Set("noend", () => net.WriteEndDocumentOnClose = false, () => zero.WriteEndDocumentOnClose = false);

        var netText = new StringBuilder();
        var zeroText = new StringBuilder();
        // Where the text goes: a StringBuilder mostly; a StringWriter; a
        // MemoryStream in UTF-8 with and without a BOM, or UTF-16.
        int output = s_random.Next(10);
        var netStream = new System.IO.MemoryStream();
        var zeroStream = new System.IO.MemoryStream();
        var netWriter = new System.IO.StringWriter(netText);
        var zeroWriter = new System.IO.StringWriter(zeroText);
        Net.XmlWriter a = null;
        Zero.XmlWriter b = null;
        string ea = Outcome(() =>
        {
            switch (output)
            {
                case 0: case 1: { Encoding e = output == 0 ? Encoding.UTF8 : new UTF8Encoding(false); net.Encoding = e; a = Net.XmlWriter.Create(netStream, net); break; }
                case 2: net.Encoding = Encoding.Unicode; a = Net.XmlWriter.Create(netStream, net); break;
                case 3: a = Net.XmlWriter.Create(netWriter, net); break;
                default: a = Net.XmlWriter.Create(netText, net); break;
            }
        });
        string eb = Outcome(() =>
        {
            switch (output)
            {
                case 0: case 1: { Encoding e = output == 0 ? Encoding.UTF8 : new UTF8Encoding(false); zero.Encoding = e; b = Zero.XmlWriter.Create(zeroStream, zero); break; }
                case 2: zero.Encoding = Encoding.Unicode; b = Zero.XmlWriter.Create(zeroStream, zero); break;
                case 3: b = Zero.XmlWriter.Create(zeroWriter, zero); break;
                default: b = Zero.XmlWriter.Create(zeroText, zero); break;
            }
        });
        settings += "output" + output + " ";
        s_checks++;
        if (ea != eb)
        {
            Fail($"writer #{iteration}: {settings} create\n  .NET {ea}\n  zero {eb}");
            return;
        }
        if (ea != "ok")
            return;
        var calls = new StringBuilder();
        int steps = s_random.Next(1, 20);
        for (int step = 0; step < steps; step++)
        {
            (string call, Action<Net.XmlWriter> onNet, Action<Zero.XmlWriter> onZero) = RandomCall();
            calls.Append(call).Append("; ");
            string ra = Outcome(() => onNet(a));
            string rb = Outcome(() => onZero(b));
            s_checks++;
            if (ra != rb)
            {
                Fail($"writer #{iteration}: {settings}\n  {calls}\n  .NET {ra}\n  zero {rb}");
                return;
            }
            if (ra != "ok")
                return;
            string sa = a.WriteState.ToString(), sb = ((int)b.WriteState).ToString();
            string la = $"{(int)a.XmlSpace} {a.XmlLang ?? "null"}", lb = $"{(int)b.XmlSpace} {b.XmlLang ?? "null"}";
            if (la != lb)
            {
                Fail($"writer #{iteration}: {settings}\n  {calls}\n  space/lang .NET {la} / zero {lb}");
                return;
            }
            if ((int)a.WriteState != (int)b.WriteState)
            {
                Fail($"writer #{iteration}: {settings}\n  {calls}\n  state .NET {sa} / zero {(Net.WriteState)(int)b.WriteState}");
                return;
            }
        }
        string ca = Outcome(() => a.Dispose());
        string cb = Outcome(() => b.Dispose());
        s_checks++;
        string ta = output <= 2 ? Convert.ToHexString(netStream.ToArray()) : netText.ToString();
        string tb = output <= 2 ? Convert.ToHexString(zeroStream.ToArray()) : zeroText.ToString();
        if (ca != cb || ta != tb)
            Fail($"writer #{iteration}: {settings}\n  {calls}\n  .NET {ca} {Show(ta)}\n  zero {cb} {Show(tb)}");
    }

    static (string, Action<Net.XmlWriter>, Action<Zero.XmlWriter>) RandomCall()
    {
        string name = RandomName(), prefix = RandomPrefix(), ns = RandomNs(), text = RandomText();
        switch (s_random.Next(38))
        {
            case 22: { string e = Pick("amp", "lt", "foo", "", "1x", null); return ($"EntityRef({e ?? "null"})", w => w.WriteEntityRef(e), w => w.WriteEntityRef(e)); }
            case 23: { char c = Pick('A', '\u00E9', '\u0001', '\uD800', '\uFFFE', '<', '\n'); return ($"CharEntity({Show(c.ToString())})", w => w.WriteCharEntity(c), w => w.WriteCharEntity(c)); }
            case 24: { int v = s_random.Next(-5, 5); return ($"Value({v})", w => w.WriteValue(v), w => w.WriteValue(v)); }
            case 25: { double d = Pick(0.1, -0.0, double.PositiveInfinity, double.NaN, 1e21, 3.0); return ($"Value({d})", w => w.WriteValue(d), w => w.WriteValue(d)); }
            case 26: { bool v = s_random.Next(2) == 0; return ($"Value({v})", w => w.WriteValue(v), w => w.WriteValue(v)); }
            case 27: return ($"ValueString({Show(text ?? "null")})", w => w.WriteValue(text), w => w.WriteValue(text));
            case 28: return ($"QualifiedName({name ?? "null"},{ns ?? "null"})", w => w.WriteQualifiedName(name, ns), w => w.WriteQualifiedName(name, ns));
            case 29: return ($"LookupPrefix({ns ?? "null"})", w => { string p = w.LookupPrefix(ns); if (p != null) w.WriteComment("prefix " + p); }, w => { string p = w.LookupPrefix(ns); if (p != null) w.WriteComment("prefix " + p); });
            case 30: { string p = Pick("p", "q", "xml", "xmlns", ""); string v = Pick("urn:a", "urn:b", "", "http://www.w3.org/XML/1998/namespace", "http://www.w3.org/2000/xmlns/"); return ($"Xmlns({p},{v})", w => w.WriteAttributeString("xmlns", p, null, v), w => w.WriteAttributeString("xmlns", p, null, v)); }
            case 31: { string v = Pick("urn:a", "urn:b", "", "urn:c"); return ($"DefaultXmlns({v})", w => w.WriteAttributeString("xmlns", v), w => w.WriteAttributeString("xmlns", v)); }
            case 32: { string v = Pick("en", " preserve ", "default", "bogus", ""); string n = Pick("lang", "space"); return ($"Xml{n}({Show(v)})", w => w.WriteAttributeString("xml", n, null, v), w => w.WriteAttributeString("xml", n, null, v)); }
            case 33: { string n = Pick("html", "a:b", "1x", "", null); string pub = Pick(null, "-//W3C//DTD", "bad\u00E9"); string sys = Pick(null, "x.dtd", "a\u0001"); string sub = Pick(null, "<!ENTITY e 'x'>", ""); return ($"DocType({n ?? "null"},{pub ?? "null"},{sys ?? "null"},{sub ?? "null"})", w => w.WriteDocType(n, pub, sys, sub), w => w.WriteDocType(n, pub, sys, sub)); }
            case 34: { byte[] bytes = new byte[s_random.Next(5)]; s_random.NextBytes(bytes); return ($"Base64({Convert.ToHexString(bytes)})", w => w.WriteBase64(bytes, 0, bytes.Length), w => w.WriteBase64(bytes, 0, bytes.Length)); }
            case 35: { string n = Pick("a:b", "x", "a b", ":", "-a"); return ($"Name({n})", w => w.WriteName(n), w => w.WriteName(n)); }
            case 36: { char lo = Pick('\uDE00', 'a'); char hi = Pick('\uD83D', 'b'); return ($"SurrogateCharEntity", w => w.WriteSurrogateCharEntity(lo, hi), w => w.WriteSurrogateCharEntity(lo, hi)); }
            case 37: { string t = text ?? ""; return ($"Chars({Show(t)})", w => w.WriteChars(t.ToCharArray(), 0, t.Length), w => w.WriteChars(t.ToCharArray(), 0, t.Length)); }
            case 0: return ("StartDocument", w => w.WriteStartDocument(), w => w.WriteStartDocument());
            case 1: { bool sa = s_random.Next(2) == 0; return ($"StartDocument({sa})", w => w.WriteStartDocument(sa), w => w.WriteStartDocument(sa)); }
            case 2: return ("EndDocument", w => w.WriteEndDocument(), w => w.WriteEndDocument());
            case 3: case 4: case 5:
                return ($"StartElement({prefix ?? "null"},{name ?? "null"},{ns ?? "null"})", w => w.WriteStartElement(prefix, name, ns), w => w.WriteStartElement(prefix, name, ns));
            case 6: case 7:
                return ($"StartElement({name ?? "null"})", w => w.WriteStartElement(name), w => w.WriteStartElement(name));
            case 8: case 9: return ("EndElement", w => w.WriteEndElement(), w => w.WriteEndElement());
            case 10: return ("FullEndElement", w => w.WriteFullEndElement(), w => w.WriteFullEndElement());
            case 11: case 12:
                return ($"Attribute({prefix ?? "null"},{name ?? "null"},{ns ?? "null"},{Show(text ?? "null")})", w => w.WriteAttributeString(prefix, name, ns, text), w => w.WriteAttributeString(prefix, name, ns, text));
            case 13: return ($"Attribute({name ?? "null"},{Show(text ?? "null")})", w => w.WriteAttributeString(name, text), w => w.WriteAttributeString(name, text));
            case 14: case 15: return ($"String({Show(text ?? "null")})", w => w.WriteString(text), w => w.WriteString(text));
            case 16: return ($"CData({Show(text ?? "null")})", w => w.WriteCData(text), w => w.WriteCData(text));
            case 17: return ($"Comment({Show(text ?? "null")})", w => w.WriteComment(text), w => w.WriteComment(text));
            case 18: return ($"PI({name ?? "null"},{Show(text ?? "null")})", w => w.WriteProcessingInstruction(name, text), w => w.WriteProcessingInstruction(name, text));
            case 19: { string ws = Pick(" ", "\n", "\t ", "x", ""); return ($"Whitespace({Show(ws)})", w => w.WriteWhitespace(ws), w => w.WriteWhitespace(ws)); }
            case 20: return ($"ElementString({name ?? "null"},{Show(text ?? "null")})", w => w.WriteElementString(name, text), w => w.WriteElementString(name, text));
            default: return ($"Raw({Show(text ?? "null")})", w => w.WriteRaw(text), w => w.WriteRaw(text));
        }
    }

    static void Fail(string what)
    {
        s_failures++;
        Console.WriteLine("FAIL " + what);
    }
}
