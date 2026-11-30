// expect: ZERO019
// A `volatile` field, refused for the microcontrollers by zero-bitcode
// check-volatile: their compiler drops the keyword, and this loop would read
// the flag once and spin for ever. Volatile.Read(ref s_done) is the way.
public static class Program
{
    static volatile bool s_done;

    public static int Main()
    {
        int spins = 0;
        while (!s_done)
            spins++;
        return spins;
    }
}
