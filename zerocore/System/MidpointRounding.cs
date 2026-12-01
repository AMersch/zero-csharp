namespace System
{
    // How Math.Round and decimal.Round treat a value halfway between two
    // results (ToEven, AwayFromZero), or which way they always go (the rest).
    public enum MidpointRounding
    {
        ToEven = 0,
        AwayFromZero = 1,
        ToZero = 2,
        ToNegativeInfinity = 3,
        ToPositiveInfinity = 4,
    }
}
