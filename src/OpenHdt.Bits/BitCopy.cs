namespace OpenHdt.Bits;

/// <summary>Copying bit fields between buffers, LSB first: bit <c>k</c> lives in bit <c>k mod 8</c> of byte <c>k div 8</c>.</summary>
internal static class BitCopy
{
    public static int ByteCount(int bits) => (bits + 7) >> 3;

    public static void Copy(ReadOnlySpan<byte> source, int sourceStartBit, Span<byte> target, int targetStartBit, int bitCount)
    {
        // whole bytes at byte boundaries are the common case (MPSSE answers, frames); copy them at once
        if ((sourceStartBit & 7) == 0 && (targetStartBit & 7) == 0)
        {
            int whole = bitCount >> 3;
            source.Slice(sourceStartBit >> 3, whole).CopyTo(target[(targetStartBit >> 3)..]);

            // the loop below copies the tail of fewer than 8 bits, starting where the whole bytes ended
            sourceStartBit += whole * 8;
            targetStartBit += whole * 8;
            bitCount &= 7;
        }

        for (int i = 0; i < bitCount; i++)
        {
            int s = sourceStartBit + i;
            int t = targetStartBit + i;
            if ((source[s >> 3] >> (s & 7) & 1) != 0)
                target[t >> 3] |= (byte)(1 << (t & 7));
            else
                target[t >> 3] &= (byte)~(1 << (t & 7));
        }
    }

    /// <summary>Clears the unused high bits of the last byte, so that equal strings have equal bytes.</summary>
    public static void ClearTail(Span<byte> bytes, int bits)
    {
        if ((bits & 7) != 0)
            bytes[bits >> 3] &= (byte)((1 << (bits & 7)) - 1);
    }
}
