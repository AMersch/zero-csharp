using System.Text.RegularExpressions;

namespace ZeroBitcode;

static class NativeLinkCheck
{
    public sealed record Source(string Path, string Feature, string Required);

    public static void Check(string nm, string program, IReadOnlyList<Source> sources,
        Func<int, string> objectPath, Func<string, IEnumerable<string>, (int Code, string Log)> run)
    {
        HashSet<string> linked = Symbols(nm, program, false, run);
        for (int i = 0; i < sources.Count; i++)
        {
            Source source = sources[i];
            if (source.Required.Equals("false", StringComparison.OrdinalIgnoreCase))
                continue;
            foreach (string symbol in Symbols(nm, objectPath(i), true, run))
                if (!linked.Contains(symbol))
                    throw new ToolFailure("error ZERO024",
                        $"'{symbol}' from ZeroNativeSource '{source.Path}' is not in '{program}' (Feature '{source.Feature}'). "
                        + "Check that Feature matches its [FeatureSwitchDefinition], or set Required=\"false\" for optional sources.");
        }
    }

    public static void CheckMap(string[] args)
    {
        if (args.Length < 3 || (args.Length - 3) % 3 != 0)
            throw Tools.Fail("usage: native-check-map MAP OBJECTDIR CLANG [SOURCE FEATURE REQUIRED ...]");
        string map = args[0], objects = args[1];
        var sources = new List<Source>();
        for (int i = 3; i < args.Length; i += 3)
            sources.Add(new Source(args[i], args[i + 1], args[i + 2]));
        var linked = new HashSet<string>(StringComparer.Ordinal);
        foreach (string line in File.ReadLines(map))
        {
            Match elf = Regex.Match(line, @"^\s*[0-9a-fA-F]+\s+[0-9a-fA-F]+\s+[0-9a-fA-F]+\s+\d+\s+(\S+)\s*$");
            Match coff = Regex.Match(line, @"^\s*[0-9a-fA-F]{4}:[0-9a-fA-F]{8}\s+(\S+)\s+[0-9a-fA-F]{16}\s");
            Match macho = Regex.Match(line, @"^0x[0-9a-fA-F]+\s+0x[0-9a-fA-F]+\s+\[\s*\d+\]\s+(\S+)\s*$");
            Match match = elf.Success ? elf : coff.Success ? coff : macho;
            if (match.Success)
                linked.Add(match.Groups[1].Value);
        }

        if (sources.All(source => source.Required.Equals("false", StringComparison.OrdinalIgnoreCase)))
            return;
        string nm = FindNm(args[2]);
        for (int i = 0; i < sources.Count; i++)
        {
            Source source = sources[i];
            if (source.Required.Equals("false", StringComparison.OrdinalIgnoreCase))
                continue;
            foreach (string symbol in Symbols(nm, Path.Combine(objects, $"own-{i}.o"), true, C64.Capture))
                if (!linked.Contains(symbol))
                    throw new ToolFailure("error ZERO024",
                        $"'{symbol}' from ZeroNativeSource '{source.Path}' is not in the linked program (Feature '{source.Feature}'). "
                        + "Check that Feature matches its [FeatureSwitchDefinition], or set Required=\"false\" for optional sources.");
        }
    }

    static string FindNm(string clang)
    {
        var candidates = new List<string>();
        string? folder = Path.GetDirectoryName(clang);
        if (!string.IsNullOrEmpty(folder))
            candidates.Add(Path.Combine(folder, OperatingSystem.IsWindows() ? "llvm-nm.exe" : "llvm-nm"));
        candidates.Add("llvm-nm");
        for (int version = 22; version >= 15; version--)
            candidates.Add($"llvm-nm-{version}");
        candidates.Add("/opt/homebrew/opt/llvm/bin/llvm-nm");
        candidates.Add("/usr/local/opt/llvm/bin/llvm-nm");
        if (OperatingSystem.IsWindows())
            foreach (string programFiles in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                             Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) }.Where(f => f != ""))
                candidates.Add(Path.Combine(programFiles, "LLVM", "bin", "llvm-nm.exe"));
        foreach (string candidate in candidates)
        {
            try
            {
                if (C64.Capture(candidate, ["--version"]).Code == 0)
                    return candidate;
            }
            catch (System.ComponentModel.Win32Exception) { }
        }
        return "nm";
    }

    static HashSet<string> Symbols(string nm, string file, bool globalsOnly,
        Func<string, IEnumerable<string>, (int Code, string Log)> run)
    {
        string[] args = globalsOnly ? ["-g", file] : [file];
        (int code, string log) = (0, "");
        try
        {
            (code, log) = run(nm, args);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            throw Tools.Fail("ZeroNativeSource link verification needs llvm-nm or nm on PATH.");
        }
        if (code != 0)
            throw Tools.Fail($"reading symbols from {file} failed:\n{log}");
        return log.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .Where(fields => fields.Length >= 2 && fields[^2].Length == 1
                && char.IsLetter(fields[^2][0]) && fields[^2] is not ("U" or "u" or "w" or "v"))
            .Select(fields => fields[^1])
            .ToHashSet(StringComparer.Ordinal);
    }
}
