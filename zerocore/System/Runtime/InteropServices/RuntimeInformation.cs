using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.Mos;
using System.Runtime.Intrinsics.X86;

namespace System.Runtime.InteropServices
{
    // .NET's processors, and the C64's under zero-csharp's own name (as in
    // Intrinsics/Mos.cs), far from .NET's numbers so a new one of theirs
    // can't take it.
    public enum Architecture
    {
        X86,
        X64,
        Arm,
        Arm64,
        Wasm,
        S390x,
        LoongArch64,
        Armv6,
        Ppc64le,
        RiscV64,
        Mos6502 = 6502,
    }

    public static class RuntimeInformation
    {
        // The processor the program was compiled for. On x64 and arm64 the
        // compiler knows it: X64.IsSupported and Arm64.IsSupported are
        // constants there, and the rest folds away. The build for WebAssembly,
        // DOS (a 386), the microcontrollers (32-bit Arm) and the Commander X16
        // (a 65C02) is one, so those ask the runtime which system it is
        // (ZeroSystem, as OperatingSystem).
        public static Architecture ProcessArchitecture
        {
            get
            {
                if (X86Base.X64.IsSupported)
                    return Architecture.X64;
                if (ArmBase.Arm64.IsSupported)
                    return Architecture.Arm64;
                if (Mos6502.IsSupported)
                    return Architecture.Mos6502;
                return Platform.ZeroSystem() switch
                {
                    OperatingSystem.Dos => Architecture.X86,
                    OperatingSystem.Microcontroller => Architecture.Arm,
                    OperatingSystem.CommanderX16 => Architecture.Mos6502,
                    _ => Architecture.Wasm,
                };
            }
        }
    }
}
