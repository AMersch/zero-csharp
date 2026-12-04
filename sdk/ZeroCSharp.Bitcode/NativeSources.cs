// A project's own C and assembly (ZeroNativeSource): the files they include,
// written to a list the SDK reads as inputs of the next build, so changing a
// header or an included assembly file builds the program again.
//
// C and .S (which the preprocessor reads) through clang -M, with the flags
// the compile uses, which knows #include's rules; assembly's .include and
// .incbin, which the preprocessor doesn't see, by reading the sources and
// every file they include, the preprocessor's too. A name there is looked
// up as clang's assembler does (LLVM's SourceMgr::OpenIncludeFile): as
// given, from the folder the compiler runs in, then in each -I folder in
// order.
using System.Text.RegularExpressions;

namespace ZeroBitcode;

static class NativeSources
{
    // The directive starts a statement: at the start of the line or after
    // labels ("payload: .incbin ...").
    static readonly Regex AssemblyInclude = new(
        @"^[ \t]*(?:[A-Za-z_.$][A-Za-z0-9_.$]*:[ \t]*)*\.(include|incbin)[ \t]+""([^""]+)""", RegexOptions.Multiline);

    // listIncludes(source, depFile): runs clang -M -MT x -MF depFile on the
    // source, with the compile's flags. If that fails for a source, the
    // compile will fail too; the list then keeps what the last one had, so
    // that a header changed since stays an input of the next build.
    public static void WriteDependencies(string listFile, IReadOnlyList<string> sources, string folder,
        IReadOnlyList<string> searched, string work, Func<string, string, (int Code, string Log)> listIncludes)
    {
        var found = new SortedSet<string>(StringComparer.Ordinal);
        bool complete = true;
        for (int i = 0; i < sources.Count; i++)
        {
            string source = sources[i];
            string extension = Path.GetExtension(source);
            var included = new List<string>();
            if (extension is ".c" or ".S")
            {
                string depFile = Path.Combine(work, $"own-{i}.d");
                if (File.Exists(depFile))
                    File.Delete(depFile);
                if (listIncludes(source, depFile).Code == 0 && File.Exists(depFile))
                    included.AddRange(MakeRule(File.ReadAllText(depFile)).Select(f => Path.GetFullPath(f, folder)));
                else
                    complete = false;
            }
            foreach (string file in included)
                found.Add(file);
            // The assembler's own includes, in the source and in what its
            // preprocessor brought in.
            if (extension is not ".c")
                foreach (string file in included.Prepend(source).ToList())
                    AddAssemblyIncludes(file, folder, searched, found);
        }
        foreach (string source in sources)
            found.Remove(source);
        if (!complete && File.Exists(listFile))
            found.UnionWith(File.ReadAllLines(listFile).Where(line => line.Length > 0));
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

    static void AddAssemblyIncludes(string file, string folder, IReadOnlyList<string> searched, SortedSet<string> found)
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
            string? path = searched.Prepend(folder)
                .Select(dir => Path.GetFullPath(name, dir))
                .FirstOrDefault(File.Exists);
            // An included file is read for its own .include; .incbin's is data.
            if (path != null && found.Add(path) && m.Groups[1].Value == "include")
                AddAssemblyIncludes(path, folder, searched, found);
        }
    }
}
