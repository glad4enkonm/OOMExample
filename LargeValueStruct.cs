namespace OOMExample;

public unsafe struct LargeValueStruct
{
    public const int Size = 4 * 1024;

    public fixed byte Data[Size];

    public void Touch()
    {
        fixed (byte* p = Data)
        {
            p[0] = 1;
            p[Size - 1] = 1;
        }
    }
}
