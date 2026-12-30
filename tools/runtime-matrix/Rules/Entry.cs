public static class MatrixEntry
{
#if DOUBLE_REWARD
    public static int Grant(int amount) => amount * 2;
#else
    public static int Grant(int amount) => amount;
#endif
}
