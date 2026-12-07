using System;
using System.Runtime.InteropServices;

public static class UnsafeCode
{
    public static T ByteArrayToStructure<T>(byte[] data)
    {
        GCHandle handle = GCHandle.Alloc(data, GCHandleType.Pinned);
        try
        {
            return Marshal.PtrToStructure<T>(handle.AddrOfPinnedObject());
        }
        finally
        {
            handle.Free();
        }
    }

    public static byte[] SubArray(byte[] array, int offset, int length)
    {
        byte[] result = new byte[length];
        Buffer.BlockCopy(array, offset, result, 0, length);
        return result;
    }
}
