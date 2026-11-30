// What C64.Link does differently for another 6502 target.
//
// C64.Link turns a program's bitcode into a .prg with llvm-mos and knows how
// to get the 6502 compiler past what it can't do. A target with a machine of
// its own (another memory map, code kept in banks, say) derives from
// MosTarget and overrides what differs, so C64.Link needs no checks for it.
// MosTarget as it is, is the C64.
namespace ZeroBitcode;

/// <summary>
/// The link under way, for a target to compile or link again with. The lists
/// are the link's own: what a target changes in them, the next try has.
/// </summary>
sealed record LinkContext(string Clang, string[] Mos, List<string> Whole, List<string> Separate, List<string> Extra,
    string Runtime, string SaveBasic, string Output, string OutDir, string Name, string LlvmMos);

/// <summary>What to do about a program that is too big.</summary>
enum Overflow
{
    Retry,      // link again: the options or the lists were changed
    Done,       // the output holds a result after all
    GiveUp,     // the build fails, saying by how much
}

class MosTarget
{
    /// <summary>llvm-mos's configuration (mos-NAME.cfg), the runtime's folder and the command (NAME-link).</summary>
    public virtual string Name => "c64";

    /// <summary>As in "doesn't fit in ... memory".</summary>
    public virtual string Memory => "a C64's";

    /// <summary>As in "calls functions ... doesn't have".</summary>
    public virtual string Runtime => "the C64's runtime (c64/runtime.c)";

    /// <summary>Before the first link: adds compiler options this program needs.</summary>
    public virtual void Prepare(LinkContext link, List<string> options) { }

    /// <summary>The link worked. True to link once more, with what was changed.</summary>
    public virtual bool Linked(LinkContext link, List<string> options) => false;

    /// <summary>The link failed. True if an earlier result is in the output, and that one is to be kept.</summary>
    public virtual bool FallBack(LinkContext link, string log) => false;

    /// <summary>The program is too big; the linker's log says where and by how much.</summary>
    public virtual Overflow Overflowed(LinkContext link, string log, List<string> options) => Overflow.GiveUp;

    /// <summary>
    /// Whether the link fails when the program's code and statics end less
    /// than __stack_reserve_size below __stack, where the soft stack would run
    /// over them. A target whose soft stack lives elsewhere says false.
    /// </summary>
    public virtual bool ChecksSoftStackRoom => true;

    /// <summary>
    /// Whether musl's math functions (--libm) are compiled and linked with the
    /// program. A target whose runtime has its own says false.
    /// </summary>
    public virtual bool MuslMath => true;

    /// <summary>More lines for the message that the program doesn't fit.</summary>
    public virtual IEnumerable<string> Hints => [];
}
