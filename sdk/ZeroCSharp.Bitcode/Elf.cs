// zero-bitcode elf-trim PROGRAM: cuts a 64-bit ELF program after the end of
// its last segment, in place.
//
// Release builds for Linux link with lld's -z nosectionheader: the section
// headers and the sections' names (about 2.5 KB) are read only by tools that
// take a program apart, never by the kernel or the dynamic loader, which go by
// the program headers. lld leaves the space they would have taken, as zeros;
// this cuts it. build.sh's trim_elf does the same in bash.
using System.Buffers.Binary;

namespace ZeroBitcode;

static class Elf
{
    public static void Trim(string[] args)
    {
        if (args.Length != 1)
            throw new ToolFailure("elf-trim", "usage: zero-bitcode elf-trim PROGRAM");
        string path = args[0];
        byte[] data = File.ReadAllBytes(path);
        // e_ident: \x7fELF, ELFCLASS64, ELFDATA2LSB; the header is 64 bytes.
        if (data.Length < 64 || data[0] != 0x7F || data[1] != 'E' || data[2] != 'L' || data[3] != 'F'
            || data[4] != 2 || data[5] != 1)
            throw new ToolFailure("elf-trim", $"{path}: not a 64-bit little-endian ELF program");
        if (BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(40)) != 0)
            throw new ToolFailure("elf-trim", $"{path}: still has section headers, which this would cut");
        ulong phoff = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(32));
        ushort phentsize = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(54));
        ushort phnum = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(56));
        ulong end = 0;
        for (int i = 0; i < phnum; i++)
        {
            ulong at = phoff + (ulong)(i * phentsize);
            if (at + 56 > (ulong)data.Length)
                throw new ToolFailure("elf-trim", $"{path}: program header {i} runs past the end of the file");
            // Elf64_Phdr: p_offset at 8, p_filesz at 32.
            ulong offset = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan((int)at + 8));
            ulong size = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan((int)at + 32));
            end = Math.Max(end, offset + size);
        }
        if (end > (ulong)data.Length)
            throw new ToolFailure("elf-trim", $"{path}: a segment runs past the end of the file");
        if (end < (ulong)data.Length)
            File.WriteAllBytes(path, data.AsSpan(0, (int)end).ToArray());
    }
}
