// svd2cs: a chip's SVD file -> C# register types (lib/Registers.cs's
// Register<T> and friends), one struct per peripheral block, a struct per
// register value with a property per field.
//
//   dotnet run -- CHIP.svd OUT.cs NAMESPACE [--fixes rp2350] [--checks CHECKS.cs]
//
// What it does to the SVD on the way, in order:
//   1. Fixes: errors in the file that are known (rp2350: see Rp2350Fixes).
//   2. Numbered registers become sets: GPIO0_CTRL ... GPIO47_CTRL, the same
//      fields at a constant stride, become GpioCtrl(n). The fields' names
//      are the first register's; enumerated values that differ between the
//      registers are dropped (the field is then a number).
//   3. Identical register layouts within a peripheral share one value type.
//
// A peripheral derived from another (I2C1 from I2C0) is the same block type
// at another address. Peripherals that answer at +0x1000/+0x2000/+0x3000
// (XOR/SET/CLEAR) get AtomicRegister for their read-write registers, except
// registers with fields that change when read or are cleared by writing 1.
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

if (args.Length < 3)
{
    Console.Error.WriteLine("usage: svd2cs CHIP.svd OUT.cs NAMESPACE [--fixes rp2350]");
    return 2;
}
int fixesAt = Array.IndexOf(args, "--fixes");
string fixes = fixesAt > 0 && fixesAt + 1 < args.Length ? args[fixesAt + 1] : "";
var device = Svd.Load(args[0]);
if (fixes == "rp2350")
{
    Rp2350Fixes.Apply(device);
    Rp2350Fixes.Skip(device);
}
else if (fixes.Length > 0)
{
    Console.Error.WriteLine($"svd2cs: no fixes named {fixes}");
    return 2;
}
string code = Emit.Device(device, args[2], Path.GetFileName(args[0]), fixes);
File.WriteAllText(args[1], code, new UTF8Encoding(false));
// --checks FILE.cs: the check list, for check.sh.
int checks = Array.IndexOf(args, "--checks");
if (checks > 0 && checks + 1 < args.Length)
    File.WriteAllText(args[checks + 1], Emit.Checks(device, args[2]), new UTF8Encoding(false));
Console.WriteLine($"svd2cs: {device.Peripherals.Count} peripherals -> {args[1]} ({code.Length / 1024} KB)");
return 0;

// ---- the SVD, as far as it's used ----------------------------------------------

sealed class Device
{
    public string Name = "";
    public List<Peripheral> Peripherals = [];
    public List<(string Name, int Number, string Description)> Interrupts = [];
}

sealed class Peripheral
{
    public string Name = "", Description = "", DerivedFrom = "";
    public ulong Base;
    public List<Register> Registers = [];
}

sealed class Register
{
    public string Name = "", Description = "", Access = "";
    public uint Offset;
    public uint? Reset;
    public List<Field> Fields = [];
}

sealed class Field
{
    public string Name = "", Description = "", Access = "", ModifiedWrite = "", ReadAction = "";
    public int Lsb, Width;
    public List<(string Name, uint Value, string Description)> Enum = [];

    public Field Copy()
    {
        var f = (Field)MemberwiseClone();
        f.Enum = [.. Enum];
        return f;
    }
}

static class Svd
{
    public static Device Load(string path)
    {
        XElement root = XDocument.Load(path).Root!;
        var device = new Device { Name = root.Element("name")?.Value ?? "" };
        foreach (XElement p in root.Element("peripherals")!.Elements("peripheral"))
        {
            var peripheral = new Peripheral
            {
                Name = p.Element("name")!.Value,
                Description = Text(p.Element("description")),
                DerivedFrom = p.Attribute("derivedFrom")?.Value ?? "",
                Base = Number(p.Element("baseAddress")!.Value),
            };
            // The processor's interrupt lines the peripheral drives.
            foreach (XElement i in p.Elements("interrupt"))
                device.Interrupts.Add((i.Element("name")!.Value, (int)Number(i.Element("value")!.Value), Text(i.Element("description"))));
            foreach (XElement r in p.Element("registers")?.Elements("register") ?? [])
            {
                if (r.Element("dim") != null)
                    throw new InvalidOperationException($"{peripheral.Name}.{r.Element("name")!.Value}: dim isn't handled");
                var register = new Register
                {
                    Name = r.Element("name")!.Value,
                    Description = Text(r.Element("description")),
                    Access = r.Element("access")?.Value ?? "",
                    Offset = (uint)Number(r.Element("addressOffset")!.Value),
                    Reset = r.Element("resetValue") is XElement reset ? (uint)Number(reset.Value) : null,
                };
                foreach (XElement f in r.Element("fields")?.Elements("field") ?? [])
                {
                    var field = new Field
                    {
                        Name = f.Element("name")!.Value,
                        Description = Text(f.Element("description")),
                        Access = f.Element("access")?.Value ?? register.Access,
                        ModifiedWrite = f.Element("modifiedWriteValues")?.Value ?? "",
                        ReadAction = f.Element("readAction")?.Value ?? "",
                    };
                    (field.Lsb, field.Width) = Bits(f);
                    foreach (XElement e in f.Element("enumeratedValues")?.Elements("enumeratedValue") ?? [])
                        field.Enum.Add((e.Element("name")!.Value, (uint)Number(e.Element("value")!.Value), Text(e.Element("description"))));
                    register.Fields.Add(field);
                }
                if (register.Access.Length == 0)
                    register.Access = AccessOf(register.Fields);
                peripheral.Registers.Add(register);
            }
            device.Peripherals.Add(peripheral);
        }
        return device;
    }

    static (int, int) Bits(XElement f)
    {
        if (f.Element("bitRange") is XElement range)
        {
            Match m = Regex.Match(range.Value, @"^\[(\d+):(\d+)\]$");
            int msb = int.Parse(m.Groups[1].Value), lsb = int.Parse(m.Groups[2].Value);
            return (lsb, msb - lsb + 1);
        }
        if (f.Element("bitOffset") is XElement offset)
            return (int.Parse(offset.Value), int.Parse(f.Element("bitWidth")!.Value));
        int l = int.Parse(f.Element("lsb")!.Value), h = int.Parse(f.Element("msb")!.Value);
        return (l, h - l + 1);
    }

    public static string AccessOf(List<Field> fields)
    {
        bool read = fields.Count == 0 || fields.Any(f => f.Access != "write-only");
        bool write = fields.Count == 0 || fields.Any(f => f.Access != "read-only");
        return read && write ? "read-write" : read ? "read-only" : "write-only";
    }

    static ulong Number(string text)
    {
        text = text.Trim();
        return text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? ulong.Parse(text[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture)
            : ulong.Parse(text, CultureInfo.InvariantCulture);
    }

    static string Text(XElement? e) => e == null ? "" : Regex.Replace(e.Value, @"\s+", " ").Trim();
}

// ---- known errors in the RP2350's SVD (pico-sdk 2.3.1) ------------------------------
//
// The ones rp235x-pac's svd/RP2350.yaml corrects (rp-rs/rp235x-pac, BSD-3-Clause),
// written again here: whatever changes what code may do with a register.

static class Rp2350Fixes
{
    public static void Apply(Device device)
    {
        Peripheral Get(string name) => device.Peripherals.Single(p => p.Name == name);

        // SIO: a spinlock is read (to claim it) and written (to release it).
        foreach (Register r in Get("SIO").Registers.Where(r => Regex.IsMatch(r.Name, @"^SPINLOCK\d+$")))
            r.Access = "read-write";

        // DMA: CHn_AL1/2/3_CTRL are CHn_CTRL_TRIG's fields at other
        // addresses (without the trigger); the SVD gives them one 32-bit field.
        Peripheral dma = Get("DMA");
        foreach (Register r in dma.Registers)
        {
            Match m = Regex.Match(r.Name, @"^CH(\d+)_AL[123]_CTRL$");
            if (!m.Success)
                continue;
            Register trigger = dma.Registers.Single(t => t.Name == $"CH{m.Groups[1].Value}_CTRL_TRIG");
            r.Fields = [.. trigger.Fields.Select(f => f.Copy())];
            r.Access = trigger.Access;
            r.Reset = trigger.Reset;
        }

        // DMA: the TREQ_SEL enumeration has only the timers; these are the
        // DREQ numbers (pico-sdk hardware/regs/dreq.h).
        var treq = new List<(string, uint, string)>();
        for (uint pio = 0; pio < 3; pio++)
        {
            for (uint sm = 0; sm < 4; sm++)
                treq.Add(($"PIO{pio}_TX{sm}", pio * 8 + sm, ""));
            for (uint sm = 0; sm < 4; sm++)
                treq.Add(($"PIO{pio}_RX{sm}", pio * 8 + 4 + sm, ""));
        }
        treq.AddRange([("SPI0_TX", 24, ""), ("SPI0_RX", 25, ""), ("SPI1_TX", 26, ""), ("SPI1_RX", 27, ""),
            ("UART0_TX", 28, ""), ("UART0_RX", 29, ""), ("UART1_TX", 30, ""), ("UART1_RX", 31, "")]);
        for (uint pwm = 0; pwm < 12; pwm++)
            treq.Add(($"PWM_WRAP{pwm}", 32 + pwm, ""));
        treq.AddRange([("I2C0_TX", 44, ""), ("I2C0_RX", 45, ""), ("I2C1_TX", 46, ""), ("I2C1_RX", 47, ""),
            ("ADC", 48, ""), ("XIP_STREAM", 49, ""), ("XIP_QMITX", 50, ""), ("XIP_QMIRX", 51, ""),
            ("HSTX", 52, ""), ("CORESIGHT", 53, ""), ("SHA256", 54, ""),
            ("TIMER0", 59, "DMA pacing timer 0"), ("TIMER1", 60, "DMA pacing timer 1"),
            ("TIMER2", 61, "DMA pacing timer 2"), ("TIMER3", 62, "DMA pacing timer 3"),
            ("PERMANENT", 63, "No pacing: as fast as possible")]);
        foreach (Field f in dma.Registers.Where(r => Regex.IsMatch(r.Name, @"^CH\d+_(CTRL_TRIG|AL[123]_CTRL)$"))
                     .SelectMany(r => r.Fields).Where(f => f.Name == "TREQ_SEL"))
            f.Enum = [.. treq];

        // IO_BANK0: FUNCSEL's values differ per pin in the SVD (spi0_rx on
        // one, uart1_tx on another); these are the functions, as the
        // pico-sdk's gpio_function_t names them. Not every pin has every one.
        foreach (Field f in Get("IO_BANK0").Registers.Where(r => Regex.IsMatch(r.Name, @"^GPIO\d+_CTRL$"))
                     .SelectMany(r => r.Fields).Where(f => f.Name == "FUNCSEL"))
            f.Enum = [("HSTX", 0, "HSTX (GPIO12-19)"), ("SPI", 1, ""), ("UART", 2, ""), ("I2C", 3, ""), ("PWM", 4, ""),
                ("SIO", 5, "Software control, through SIO"), ("PIO0", 6, ""), ("PIO1", 7, ""), ("PIO2", 8, ""),
                ("GPCK", 9, "Clock in or out (GPOUT, GPIN), or XIP_CS1n, or trace"), ("USB", 10, "USB VBUS and over-current"),
                ("UART_AUX", 11, "UART TX/RX on the pins that otherwise have CTS/RTS"), ("NULL", 31, "Nothing: the pin's reset state")];

        // SPI: frame format.
        foreach (Field f in Get("SPI0").Registers.Where(r => r.Name == "SSPCR0").SelectMany(r => r.Fields).Where(f => f.Name == "FRF"))
            f.Enum = [("MOTOROLA", 0, "Motorola SPI"), ("TEXAS_INSTRUMENTS", 1, "TI synchronous serial"),
                ("NATIONAL_MICROWIRE", 2, "National Semiconductor Microwire")];
    }

    // Left out of the generated code: what only a debugger uses. From the
    // processor's own registers (PPB), the trace and debug units (ITM, DWT
    // but its cycle counter, flash patch, ETM trace, cross-trigger, debug
    // control) and the CoreSight identification registers; kept are NVIC,
    // SysTick, MPU, SAU, the system control block and the FPU's. And
    // OTP_DATA_RAW: the OTP without its error correction, which OTP_DATA
    // reads with it.
    public static void Skip(Device device)
    {
        device.Peripherals.RemoveAll(p => p.Name == "OTP_DATA_RAW");
        var debug = new Regex(@"^(ITM|FP|TRC|CTI|INT|ID|TPIU|DAUTH|DSCSR|DHCSR|DCRSR|DCRDR|DDEVARCH|DDEVTYPE|DPIDR|DCIDR)_|PIDR|CIDR|DEVARCH|DEVTYPE|DEVID|CLAIM|LAR$|LSR$|AUTHSTATUS|^DWT_(?!CTRL$|CYCCNT$)");
        foreach (Peripheral p in device.Peripherals.Where(p => p.Name == "PPB"))
            p.Registers.RemoveAll(r => debug.IsMatch(r.Name));
    }

    // Peripherals without the XOR/SET/CLEAR aliases. SIO has registers of
    // its own for that (GPIO_OUT_SET...); the processor's own registers
    // (PPB, EPPB) are Arm's; the others are memories or FIFOs, where a
    // read-modify-write has side effects. The rest are the APB peripherals
    // and DMA, PIO and USB, on which the pico-sdk uses hw_set_bits.
    public static readonly HashSet<string> NoAliases =
    [
        "SIO", "SIO_NS", "PPB", "PPB_NS", "EPPB", "USB_DEVICE_DPRAM", "XIP_AUX", "HSTX_FIFO",
        "CORESIGHT_TRACE", "OTP_DATA", "OTP_DATA_RAW", "BOOTRAM", "VIRTUAL",
    ];
}

// ---- C# -------------------------------------------------------------------------------

// A register, or a numbered set of them, as the block shows it.
sealed class Slot
{
    public string Name = "";             // C#: GpioCtrl
    public Register First = null!;       // the layout
    public uint Offset, Stride;
    public int FirstIndex, Count;        // Count 0: a single register
    public string ValueType = "";        // "": a word register
    public uint? Reset;
    public List<(Register Register, int Index)> Members = [];   // the SVD's registers in it
}

// What a value type's fields became: for the check list (Emit.Checks).
sealed record FieldCode(string Property, string Type, bool Read, bool Write);

static class Emit
{
    public static string Device(Device device, string ns, string source, string fixes)
    {
        var s = new StringBuilder();
        s.AppendLine($"// <auto-generated/> by scripts/svd2cs from {source} ({device.Name}){(fixes.Length > 0 ? $", with its {fixes} fixes" : "")}.");
        s.AppendLine("// Don't edit: change the generator and run scripts/svd2cs/generate.sh. The SVD is");
        s.AppendLine("// Raspberry Pi Ltd's, BSD-3-Clause (lib/THIRD-PARTY-NOTICES.txt).");
        s.AppendLine("#pragma warning disable CS1591");
        s.AppendLine("using Hardware;"); s.AppendLine("using Inline = System.Runtime.CompilerServices.MethodImplAttribute;"); s.AppendLine("using static System.Runtime.CompilerServices.MethodImplOptions;");
        s.AppendLine();
        s.AppendLine($"namespace {ns};");
        s.AppendLine();

        // Block types: one per peripheral that isn't derived; derived ones
        // and their bases with the same, digit-less name (I2C0, I2C1 -> I2c).
        var byName = device.Peripherals.ToDictionary(p => p.Name);
        var family = device.Peripherals.Where(p => p.DerivedFrom.Length > 0).Select(p => p.DerivedFrom).ToHashSet();
        string BlockName(Peripheral p)
        {
            Peripheral root = p.DerivedFrom.Length > 0 ? byName[p.DerivedFrom] : p;
            string name = Pascal(root.Name);
            if (family.Contains(root.Name) && !root.Name.EndsWith("_NS"))
                name = Regex.Replace(name, @"\d+$", "");
            return name + "Block";
        }

        s.AppendLine($"/// <summary>The {device.Name}'s peripherals, each a block of registers at its address.</summary>");
        s.AppendLine("public static class Chip");
        s.AppendLine("{");
        foreach (Peripheral p in device.Peripherals.Where(p => p.Registers.Count > 0 || p.DerivedFrom.Length > 0))
        {
            Peripheral root = p.DerivedFrom.Length > 0 ? byName[p.DerivedFrom] : p;
            Summary(s, "    ", root.Description.Length > 0 ? $"{p.Name}: {root.Description}" : p.Name);
            s.AppendLine($"    public static {BlockName(p)} {Pascal(p.Name)} => new(0x{p.Base:x8});");
        }
        s.AppendLine("}");

        // The interrupt lines, by number, for Hardware.Interrupts.
        if (device.Interrupts.Count > 0)
        {
            s.AppendLine();
            s.AppendLine($"/// <summary>The {device.Name}'s interrupts: each number is the line's in the processor's interrupt controller (NVIC), for Hardware.Interrupts.</summary>");
            s.AppendLine("public enum Interrupt");
            s.AppendLine("{");
            foreach (var (name, number, description) in device.Interrupts.OrderBy(i => i.Number))
            {
                if (description.Length > 0)
                    Summary(s, "    ", description);
                s.AppendLine($"    {Pascal(name)} = {number},");
            }
            s.AppendLine("}");
        }

        foreach (Peripheral p in device.Peripherals.Where(p => p.DerivedFrom.Length == 0 && p.Registers.Count > 0))
            Block(s, p, BlockName(p), !Rp2350Fixes.NoAliases.Contains(p.Name));
        return s.ToString();
    }

    static void Block(StringBuilder s, Peripheral p, string name, bool aliases)
    {
        List<Slot> slots = Fold(p);

        // One value type per distinct layout (fields, their access and enums).
        var types = new Dictionary<string, (string Name, Register Layout)>();
        var used = new HashSet<string>(slots.Select(x => x.Name)) { "Address" };
        foreach (Slot slot in slots)
        {
            if (IsWord(slot.First))
                continue;
            string key = Signature(slot.First);
            if (!types.TryGetValue(key, out var type))
            {
                string typeName = slot.Name + "Value";
                while (!used.Add(typeName))
                    typeName += "_";
                type = (typeName, slot.First);
                types[key] = type;
            }
            slot.ValueType = type.Name;
        }

        s.AppendLine();
        Summary(s, "", p.Description.Length > 0 ? p.Description : p.Name);
        s.AppendLine($"public readonly struct {name}(nuint address)");
        s.AppendLine("{");
        s.AppendLine("    /// <summary>The block's first register.</summary>");
        s.AppendLine("    public readonly nuint Address = address;");
        foreach (Slot slot in slots)
        {
            s.AppendLine();
            string description = slot.First.Description;
            if (slot.Count > 0)
                description = $"(n = {slot.FirstIndex} to {slot.FirstIndex + slot.Count - 1}) {description}";
            Summary(s, "    ", description.Length > 0 ? description : slot.First.Name);
            string kind = RegisterType(slot, aliases && Aliasable(slot.First));
            if (slot.Count == 0)
                s.AppendLine($"    public {kind} {slot.Name} => new(Address + 0x{slot.Offset:x});");
            else
                s.AppendLine($"    public {kind} {slot.Name}(int n) => new(Address + 0x{slot.Offset:x} + RegisterIndex.Offset(n, {slot.FirstIndex}, {slot.Count}, 0x{slot.Stride:x}));");
        }
        foreach (var (typeName, layout) in types.Values)
            Value(s, typeName, layout, [.. slots.Where(x => x.ValueType == typeName)], name);
        Blocks.Add((p, name, slots));
        s.AppendLine("}");
    }

    // The check list: every register of the SVD (after the fixes) with its
    // offset as the generated code computes it, every field with its bits,
    // named as the pico-sdk's hardware/regs headers name them
    // (<BLOCK>_<REGISTER>_OFFSET, _<FIELD>_BITS), for check.sh to compare.
    public static string Checks(Device device, string ns)
    {
        var byName = device.Peripherals.ToDictionary(p => p.Name);
        var family = device.Peripherals.Where(p => p.DerivedFrom.Length > 0).Select(p => p.DerivedFrom).ToHashSet();
        string Prefix(Peripheral p) => p.Name switch
        {
            "PPB" => "M33",          // m33.h
            "PLL_SYS" => "PLL",      // pll.h, for both PLLs
            "XIP_CTRL" => "XIP",     // xip.h
            _ => family.Contains(p.Name) && !p.Name.EndsWith("_NS") ? Regex.Replace(p.Name, @"\d+$", "") : p.Name,
        };

        var s = new StringBuilder();
        s.AppendLine("// <auto-generated/> by scripts/svd2cs: what the generated code has for each register");
        s.AppendLine("// and field, named as in the pico-sdk's headers, for scripts/svd2cs/check.sh.");
        s.AppendLine("using Hardware;");
        s.AppendLine($"using {ns};");
        s.AppendLine();
        s.AppendLine("static class GeneratedRegisters");
        s.AppendLine("{");
        s.AppendLine("    public static IEnumerable<(string Name, ulong Value)> Addresses()");
        s.AppendLine("    {");
        foreach (Peripheral p in device.Peripherals.Where(p => p.Registers.Count > 0 || p.DerivedFrom.Length > 0))
            s.AppendLine($"        yield return (\"{p.Name}_BASE\", Chip.{Pascal(p.Name)}.Address);");
        // intctrl.h: TIMER0_IRQ_0 0 ...
        foreach (var (name, _, _) in device.Interrupts)
            s.AppendLine($"        yield return (\"{name}\", (ulong)Interrupt.{Pascal(name)});");
        foreach (var (p, block, slots) in Blocks)
        {
            string chip = $"Chip.{Pascal(p.Name)}", prefix = Prefix(p);
            foreach (Slot slot in slots)
                foreach (var (register, index) in slot.Members)
                {
                    string at = slot.Count > 0 ? $"{chip}.{slot.Name}({index})" : $"{chip}.{slot.Name}";
                    s.AppendLine($"        yield return (\"{prefix}_{register.Name}_OFFSET\", {at}.Address - {chip}.Address);");
                }
        }
        s.AppendLine("    }");
        s.AppendLine();
        // read: raw -> the field's value; write: the field's largest value -> raw.
        s.AppendLine("    public static IEnumerable<(string Name, bool Read, Func<uint, uint> Code)> Fields()");
        s.AppendLine("    {");
        foreach (var (p, block, slots) in Blocks)
        {
            string prefix = Prefix(p);
            foreach (Slot slot in slots.Where(x => x.ValueType.Length > 0))
            {
                List<FieldCode> codes = Fields[$"{block}.{slot.ValueType}"];
                string value = $"{block}.{slot.ValueType}";
                foreach (var (register, _) in slot.Members)
                    for (int i = 0; i < register.Fields.Count; i++)
                    {
                        FieldCode code = codes[i];
                        string name = $"{prefix}_{register.Name}_{register.Fields[i].Name}";
                        if (code.Read)
                        {
                            string get = code.Type == "bool" ? $"new {value}(raw).{code.Property} ? 1u : 0u" : $"(uint)new {value}(raw).{code.Property}";
                            s.AppendLine($"        yield return (\"{name}\", true, raw => {get});");
                        }
                        else
                        {
                            string arg = code.Type switch { "bool" => "raw != 0", "uint" => "raw", _ => $"({value}.{code.Type})raw" };
                            s.AppendLine($"        yield return (\"{name}\", false, raw => new {value}(0).With{code.Property}({arg}).Raw);");
                        }
                    }
            }
        }
        s.AppendLine("    }");
        s.AppendLine("}");
        return s.ToString();
    }

    static string RegisterType(Slot slot, bool atomic)
    {
        string access = slot.First.Access;
        if (slot.ValueType.Length == 0)
            return access switch { "read-only" => "ReadOnlyWordRegister", "write-only" => "WriteOnlyWordRegister", _ => "WordRegister" };
        string t = slot.ValueType;
        return access switch
        {
            "read-only" => $"ReadOnlyRegister<{t}>",
            "write-only" => $"WriteOnlyRegister<{t}>",
            _ => atomic ? $"AtomicRegister<{t}>" : $"Register<{t}>",
        };
    }

    // A register whose fields change when read, or are cleared by writing 1,
    // doesn't get the aliases: the SET alias reads and writes the whole word.
    static bool Aliasable(Register r) =>
        r.Fields.All(f => f.ReadAction.Length == 0 && f.ModifiedWrite.Length == 0);

    // One field over all 32 bits, with no enumerated values: just a number.
    static bool IsWord(Register r) =>
        r.Fields.Count == 0 || (r.Fields.Count == 1 && r.Fields[0].Width == 32 && r.Fields[0].Enum.Count == 0);

    static string Signature(Register r) => r.Access + "|" + string.Join(";", r.Fields.Select(f =>
        $"{Pascal(f.Name)}:{f.Lsb}:{f.Width}:{f.Access}:{f.ModifiedWrite}:{string.Join(",", f.Enum.Select(e => $"{e.Name}={e.Value}"))}"));

    // Layout for folding: positions and access, not names.
    static string Shape(Register r) => r.Access + "|" + string.Join(";", r.Fields.Select(f =>
        $"{f.Lsb}:{f.Width}:{f.Access}:{f.ModifiedWrite}:{f.ReadAction}"));

    static List<Slot> Fold(Peripheral p)
    {
        // Every way a register's name can be read as "a set member, number k":
        // each run of digits in it, replaced by #.
        var candidates = new Dictionary<string, List<(Register Register, int Index)>>();
        foreach (Register r in p.Registers)
            foreach (Match m in Regex.Matches(r.Name, @"\d+"))
            {
                string key = r.Name[..m.Index] + "#" + r.Name[(m.Index + m.Length)..];
                if (!candidates.TryGetValue(key, out var list))
                    candidates[key] = list = [];
                list.Add((r, int.Parse(m.Value)));
            }

        var taken = new HashSet<Register>();
        var slots = new List<Slot>();
        foreach (var (key, all) in candidates.OrderByDescending(c => c.Value.Count).ThenBy(c => c.Key, StringComparer.Ordinal))
        {
            var members = all.Where(m => !taken.Contains(m.Register)).OrderBy(m => m.Index).ToList();
            if (members.Count < 2)
                continue;
            int first = members[0].Index;
            bool numbered = members.Select((m, i) => m.Index == first + i).All(x => x);
            uint stride = members[1].Register.Offset - members[0].Register.Offset;
            bool even = stride > 0 && members.Select((m, i) => m.Register.Offset == members[0].Register.Offset + stride * (uint)i).All(x => x);
            string shape = Shape(members[0].Register);
            if (!numbered || !even || members.Any(m => Shape(m.Register) != shape))
                continue;

            // The first register describes the set; enumerations the members
            // disagree on are dropped.
            Register layout = members[0].Register;
            var merged = new Register
            {
                Name = layout.Name, Description = layout.Description, Access = layout.Access,
                Offset = layout.Offset, Reset = layout.Reset,
                Fields = [.. layout.Fields.Select(f => f.Copy())],
            };
            for (int i = 0; i < merged.Fields.Count; i++)
            {
                string e = Enum(merged.Fields[i]);
                if (members.Any(m => Enum(m.Register.Fields[i]) != e))
                    merged.Fields[i].Enum = [];
            }
            uint? reset = members.All(m => m.Register.Reset == layout.Reset) ? layout.Reset : null;
            foreach (var m in members)
                taken.Add(m.Register);
            slots.Add(new Slot
            {
                Name = Pascal(Regex.Replace(key.Replace("#", ""), "__+", "_").Trim('_')),
                First = merged, Offset = layout.Offset, Stride = stride,
                FirstIndex = first, Count = members.Count, Reset = reset,
                Members = [.. members],
            });
        }
        foreach (Register r in p.Registers.Where(r => !taken.Contains(r)))
            slots.Add(new Slot { Name = Pascal(r.Name), First = r, Offset = r.Offset, Reset = r.Reset, Members = [(r, 0)] });

        // Names must be unique: a set named like a single register gets "s".
        var seen = new HashSet<string>();
        foreach (Slot slot in slots.OrderBy(x => x.Count == 0 ? 0 : 1).ThenBy(x => x.Offset))
            while (!seen.Add(slot.Name))
                slot.Name += slot.Count > 0 ? "s" : "_";
        return [.. slots.OrderBy(x => x.Offset)];
    }

    static string Enum(Field f) => string.Join(",", f.Enum.Select(e => $"{e.Name}={e.Value}"));

    // Per block and value type, its fields' code, in the SVD's field order.
    public static readonly Dictionary<string, List<FieldCode>> Fields = [];
    public static readonly List<(Peripheral Peripheral, string Block, List<Slot> Slots)> Blocks = [];

    static void Value(StringBuilder s, string name, Register layout, List<Slot> users, string block)
    {
        var fieldCode = Fields[$"{block}.{name}"] = [];
        s.AppendLine();
        string of = string.Join(", ", users.Select(u => u.Name + (u.Count > 0 ? "(n)" : "")));
        Summary(s, "    ", $"The value of {of}: a 32-bit word, a property per field. WithX gives the value with field X changed; XBit (one bit) and XMask (several) are the field's bits alone, for SetBits, ClearBits, ToggleBits, WriteMasked and |.");
        s.AppendLine($"    public readonly struct {name}(uint raw) : IRegisterValue<{name}>");
        s.AppendLine("    {");
        s.AppendLine("        /// <summary>The 32-bit word.</summary>");
        s.AppendLine("        public uint Raw { get; } = raw;");
        s.AppendLine($"        static {name} IRegisterValue<{name}>.FromRaw(uint raw) => new(raw);");
        s.AppendLine($"        [Inline(AggressiveInlining)] public static {name} operator |({name} a, {name} b) => new(a.Raw | b.Raw);");
        s.AppendLine($"        [Inline(AggressiveInlining)] public static {name} operator &({name} a, {name} b) => new(a.Raw & b.Raw);");
        // A reset value only if every register of this layout has the same.
        if (users[0].Reset is uint reset && users.All(u => u.Reset == reset))
        {
            s.AppendLine("        /// <summary>The value after a reset.</summary>");
            s.AppendLine($"        public static {name} AfterReset => new(0x{reset:x8});");
        }

        var names = new HashSet<string> { "Raw", "AfterReset", "FromRaw", name };
        foreach (Field f in layout.Fields)
        {
            string field = Pascal(f.Name);
            if (field.Length == 0 || !names.Add(field))
                field += "Field";
            names.Add(field);
            fieldCode.Add(new FieldCode(field, f.Width == 1 ? "bool" : f.Enum.Count > 0 ? field + "Values" : "uint",
                f.Access != "write-only", f.Access != "read-only"));
            uint mask = f.Width == 32 ? 0xffffffffu : ((1u << f.Width) - 1) << f.Lsb;
            bool read = f.Access != "write-only", write = f.Access != "read-only";
            string description = f.Description.Length > 0 ? f.Description : f.Name;
            if (f.ModifiedWrite == "oneToClear")
                description = "Write 1 to clear. " + description;
            if (f.ReadAction.Length > 0)
                description = "Reading changes it. " + description;
            string type, get, set;
            string enumName = "";
            // One bit is a bool, whatever the SVD names its two values
            // (DISABLED/ENABLED, mostly): the field's name says what true is.
            if (f.Width == 1)
                f.Enum = [];
            if (f.Enum.Count > 0)
            {
                enumName = field + "Values";
                names.Add(enumName);
                type = enumName;
                get = $"({type})((Raw & 0x{mask:x}u) >> {f.Lsb})";
                set = $"(((uint)value << {f.Lsb}) & 0x{mask:x}u)";
            }
            else if (f.Width == 1)
            {
                type = "bool";
                get = $"(Raw & 0x{mask:x}u) != 0";
                set = $"(value ? 0x{mask:x}u : 0u)";
            }
            else
            {
                type = "uint";
                get = f.Lsb == 0 && f.Width == 32 ? "Raw" : $"(Raw & 0x{mask:x}u) >> {f.Lsb}";
                set = f.Lsb == 0 && f.Width == 32 ? "value" : $"((value << {f.Lsb}) & 0x{mask:x}u)";
            }
            s.AppendLine();
            Summary(s, "        ", $"[{f.Lsb + f.Width - 1}:{f.Lsb}] {description}");
            if (read)
                s.AppendLine($"        public {type} {field} => {get};");
            if (write)
            {
                // With..., ...Bit and ...Mask go undocumented: the same words
                // on thousands of members (the value type's summary says it).
                s.AppendLine($"        [Inline(AggressiveInlining)] public {name} With{field}({type} value) => new((Raw & ~0x{mask:x}u) | {set});");
                if (f.Width == 1)
                {
                    names.Add(field + "Bit");
                    s.AppendLine($"        public static {name} {field}Bit {{ [Inline(AggressiveInlining)] get => new(0x{mask:x}u); }}");
                }
                else
                {
                    names.Add(field + "Mask");
                    s.AppendLine($"        public static {name} {field}Mask {{ [Inline(AggressiveInlining)] get => new(0x{mask:x}u); }}");
                }
            }
            if (f.Enum.Count > 0)
            {
                s.AppendLine($"        public enum {enumName} : uint");
                s.AppendLine("        {");
                var members = new HashSet<string>();
                foreach (var e in f.Enum)
                {
                    string member = Pascal(e.Name);
                    if (member.Length == 0 || char.IsDigit(member[0]))
                        member = "Value" + member;
                    while (!members.Add(member))
                        member += "_";
                    if (e.Description.Length > 0)
                        Summary(s, "            ", e.Description);
                    s.AppendLine($"            {member} = {e.Value},");
                }
                s.AppendLine("        }");
            }
        }
        s.AppendLine("    }");
    }

    static void Summary(StringBuilder s, string indent, string text)
    {
        // The first sentence, at most 160 characters: the SVD's longer texts
        // are the datasheet's, which is where to read them.
        Match sentence = Regex.Match(text, @"^.+?[.!?](?=\s|$)");
        if (sentence.Success && sentence.Length < text.Length && !text.StartsWith("The value of "))
            text = sentence.Value;
        if (text.Length > 160 && !text.StartsWith("The value of "))
            text = text[..text.LastIndexOf(' ', 157)] + " ...";
        text = text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
        s.AppendLine($"{indent}/// <summary>{text}</summary>");
    }

    // GPIO0_CTRL -> Gpio0Ctrl; sio -> Sio; I2C_SS -> I2cSs.
    public static string Pascal(string name)
    {
        var s = new StringBuilder();
        foreach (string part in Regex.Split(name, @"[^A-Za-z0-9]+").Where(x => x.Length > 0))
            s.Append(char.ToUpperInvariant(part[0])).Append(part[1..].ToLowerInvariant());
        return s.ToString();
    }
}
