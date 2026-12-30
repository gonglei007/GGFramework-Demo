public static class MatrixEntry
{
#if DOUBLE_REWARD
    public static int Grant(int amount) => MathRule.Compute(amount, 2);
#else
    public static int Grant(int amount) => MathRule.Compute(amount, 1);
#endif
}
