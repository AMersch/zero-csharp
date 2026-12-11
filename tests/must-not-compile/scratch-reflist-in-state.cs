// expect: CS8352
// A list of references from the scope can't be put in the state, which
// outlives the callback.
using System;

public ref struct Holder
{
    public ScratchRefList<string> Kept;
}

public static class Program
{
    public static void Main()
    {
        var holder = new Holder();
        Arena.Scratch(ref holder, static (scoped ScratchScope scratch, scoped ref Holder state) =>
        {
            state.Kept = scratch.RefList<string>();
        });
    }
}
