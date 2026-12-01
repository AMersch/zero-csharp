// A WebAssembly object file's data and functions, for 32-bit RISC-V: an ELF
// object file. Pointers and integers are 32 bits and share registers, as on
// the 386 and Cortex-M, so only the assembly's spelling differs: '#' starts
// a comment and C symbols have no leading underscore.
namespace ZeroBitcode;

sealed class RiscV : Target
{
    public override string Tool => "zero-bitcode wasm2riscv";
    public override string Prefix => "";
    public override bool ReadOnlyInFlash => true;
}
