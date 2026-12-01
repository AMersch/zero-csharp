// Compares the generated register code with the pico-sdk's hardware/regs
// headers, which Raspberry Pi generates from the same chip description with
// their own tool: every block's base address, every register's offset
// (through the generated accessors, so folding into sets and their strides
// are checked), and every field's bits (through the generated properties and
// With methods). A mismatch fails; what the headers don't have is counted.
//
// Usage (check.sh does it): Check HEADERS_DIR
using System.Globalization;
using System.Text.RegularExpressions;

static class Check
{
    static int Main(string[] args)
    {
        var defines = new Dictionary<string, ulong>();
        foreach (string file in Directory.GetFiles(args[0], "*.h"))
            foreach (Match m in Regex.Matches(File.ReadAllText(file), @"^#define (\w+)\s+(?:_u\()?(0x[0-9a-fA-F]+|\d+)\)?[ \t]*$", RegexOptions.Multiline))
            {
                string v = m.Groups[2].Value;
                defines[m.Groups[1].Value] = v.StartsWith("0x") ? ulong.Parse(v[2..], NumberStyles.HexNumber) : ulong.Parse(v);
            }

        int failures = 0, checkedAddresses = 0, checkedFields = 0;
        var missing = new List<string>();
        foreach (var (name, value) in GeneratedRegisters.Addresses())
        {
            if (!defines.TryGetValue(name, out ulong expected))
            {
                missing.Add(name);
                continue;
            }
            checkedAddresses++;
            if (expected != value)
            {
                Console.WriteLine($"FAIL {name}: generated 0x{value:x}, headers 0x{expected:x}");
                failures++;
            }
        }
        foreach (var (name, read, code) in GeneratedRegisters.Fields())
        {
            if (!defines.TryGetValue(name + "_BITS", out ulong bits) || !defines.TryGetValue(name + "_LSB", out ulong lsb))
            {
                missing.Add(name);
                continue;
            }
            checkedFields++;
            uint mask = (uint)bits, max = mask >> (int)lsb;
            bool ok = read ? code(mask) == max && code(~mask) == 0 : code(max) == mask;
            if (!ok)
            {
                Console.WriteLine(read
                    ? $"FAIL {name}: from 0x{mask:x8} the property gives 0x{code(mask):x}, not 0x{max:x}; from 0x{~mask:x8} 0x{code(~mask):x}, not 0"
                    : $"FAIL {name}: With({max:x}) gives 0x{code(max):x8}, not 0x{mask:x8}");
                failures++;
            }
        }

        // What the headers name that the generated code doesn't reach (left
        // out on purpose: the debug registers, OTP_DATA_RAW), by prefix.
        Console.WriteLine($"{checkedAddresses} addresses and {checkedFields} fields match the headers; {failures} differ.");
        if (missing.Count > 0)
        {
            Console.WriteLine($"{missing.Count} not in the headers, by block (the SVD fixes add some):");
            foreach (var group in missing.GroupBy(n => n.Split('_')[0]).OrderByDescending(g => g.Count()))
                Console.WriteLine($"  {group.Key,-14} {group.Count(),5}  e.g. {group.First()}");
        }
        return failures == 0 ? 0 : 1;
    }
}
