public static class MathRule
{
    public static int Compute(int input, int factor)
    {
        if (input < 0) throw new System.InvalidOperationException("Injected entry failure");
        return input * factor;
    }
}
