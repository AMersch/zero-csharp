// A project's own C and assembly (ZeroNativeSource): the files they include,
// written to a list the SDK reads as inputs of the next build, so changing a
// header or an included assembly file builds the program again.
//
// C and .S (which the preprocessor reads) through clang -M, which knows
// #include's rules; assembly's .include and .incbin, which the preprocessor
// doesn't see, by reading the files: each name relative to the including
// file's folder first, then to the searched folders, as clang's assembler
// looks (the source's own folder is among the searched ones).
using System.Text.RegularExpressions;

namespace ZeroBitcode;

static class NativeSources
{
    static readonly Regex AssemblyInclude = new(@"^\s*\.(include|incbin)\s+""([^""]+)""", RegexOptions.Multiline);

    // listIncludes(source, depFile): runs clang -M -MT x -MF depFile on the
    // source. A source it can't read is left to the compile, which says why.
    public static void WriteDependencies(string listFile, IReadOnlyList<string> sources, IReadOnlyList<string> searched,
        string work, Func<string, string, (int Code, string Log)> listIncludes)
    {
        var found = new SortedSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < sources.Count; i++)
        {
            string source = sources[i];
            string extension = Path.GetExtension(source);
            if (extension is ".c" or ".S")
            {
                string depFile = Path.Combine(work, $"own-{i}.d");
                if (listIncludes(source, depFile).Code == 0 && File.Exists(depFile))
                    foreach (string file in MakeRule(File.ReadAllText(depFile)))
                        found.Add(Path.GetFullPath(file, Path.GetDirectoryName(source)!));
            }
            if (extension is not ".c")
                AddAssemblyIncludes(source, searched, found);
        }
        foreach (string source in sources)
            found.Remove(source);
        Directory.CreateDirectory(Path.GetDirectoryName(listFile)!);
        File.WriteAllLines(listFile, found);
    }

    // The prerequisites of "x: a b \<newline> c", with "\ " for a space.
    static IEnumerable<string> MakeRule(string text)
    {
        text = text.Replace("\\\r\n", " ").Replace("\\\n", " ");
        int colon = text.IndexOf(": ", StringComparison.Ordinal);
        if (colon < 0)
            yield break;
        var name = new System.Text.StringBuilder();
        string rest = text[(colon + 2)..];
        for (int i = 0; i <= rest.Length; i++)
        {
            if (i < rest.Length && rest[i] == '\\' && i + 1 < rest.Length && rest[i + 1] == ' ')
            {
                name.Append(' ');
                i++;
            }
            else if (i == rest.Length || char.IsWhiteSpace(rest[i]))
            {
                if (name.Length > 0)
                    yield return name.ToString();
                name.Clear();
            }
            else
                name.Append(rest[i]);
        }
    }

    static void AddAssemblyIncludes(string file, IReadOnlyList<string> searched, SortedSet<string> found)
    {
        string text;
        try
        {
            text = File.ReadAllText(file);
        }
        catch (IOException)
        {
            return;
        }
        foreach (Match m in AssemblyInclude.Matches(text))
        {
            string name = m.Groups[2].Value;
            string? path = new[] { Path.GetDirectoryName(file)! }.Concat(searched)
                .Select(folder => Path.GetFullPath(name, folder))
                .FirstOrDefault(File.Exists);
            // An included file is read for its own .include; .incbin's is data.
            if (path != null && found.Add(path) && m.Groups[1].Value == "include")
                AddAssemblyIncludes(path, searched, found);
        }
    }
}
