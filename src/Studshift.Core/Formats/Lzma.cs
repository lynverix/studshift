using System.Buffers.Binary;

namespace Studshift.Core.Formats;

/// <summary>LZMA1 decompression, following the public domain LZMA specification.</summary>
public static class Lzma
{
    private const int MaxOutput = 1 << 30;

    /// <param name="properties">The 5-byte LZMA properties.</param>
    /// <param name="input">The raw range coded stream.</param>
    public static byte[] Decompress(ReadOnlySpan<byte> properties, ReadOnlySpan<byte> input, int size)
    {
        if (properties.Length < 5 || properties[0] >= 9 * 5 * 5 || size < 0 || size > MaxOutput)
            throw new InvalidDataException("Invalid LZMA header.");
        int lc = properties[0] % 9, lp = properties[0] / 9 % 5, pb = properties[0] / 45;

        var output = new byte[size];
        var rc = new RangeDecoder(input);
        var literals = Probabilities(0x300 << (lc + lp));
        ushort[] isMatch = Probabilities(192), isRep = Probabilities(12), isRepG0 = Probabilities(12),
            isRepG1 = Probabilities(12), isRepG2 = Probabilities(12), isRep0Long = Probabilities(192);
        ushort[] slots = Probabilities(4 * 64), special = Probabilities(115), align = Probabilities(16);
        LengthDecoder matchLength = new(), repeatLength = new();
        uint rep0 = 0, rep1 = 0, rep2 = 0, rep3 = 0;
        int state = 0, pos = 0;

        while (pos < size)
        {
            var posState = pos & ((1 << pb) - 1);
            if (rc.Bit(ref isMatch[(state << 4) + posState]) == 0)
            {
                var previous = pos > 0 ? output[pos - 1] : 0;
                var table = 0x300 * (((pos & ((1 << lp) - 1)) << lc) + (previous >> (8 - lc)));
                var symbol = 1;
                if (state >= 7)
                {
                    int matchByte = output[pos - (int)rep0 - 1];
                    while (symbol < 0x100)
                    {
                        var matchBit = (matchByte >> 7) & 1;
                        matchByte <<= 1;
                        var bit = rc.Bit(ref literals[table + ((1 + matchBit) << 8) + symbol]);
                        symbol = (symbol << 1) | bit;
                        if (matchBit != bit) break;
                    }
                }
                while (symbol < 0x100) symbol = (symbol << 1) | rc.Bit(ref literals[table + symbol]);
                output[pos++] = (byte)symbol;
                state = state < 4 ? 0 : state < 10 ? state - 3 : state - 6;
                continue;
            }

            int length;
            if (rc.Bit(ref isRep[state]) != 0)
            {
                if (rc.Bit(ref isRepG0[state]) == 0)
                {
                    if (rc.Bit(ref isRep0Long[(state << 4) + posState]) == 0)
                    {
                        if (rep0 >= pos) throw Corrupt();
                        output[pos] = output[pos - (int)rep0 - 1];
                        pos++;
                        state = state < 7 ? 9 : 11;
                        continue;
                    }
                }
                else
                {
                    uint distance;
                    if (rc.Bit(ref isRepG1[state]) == 0) distance = rep1;
                    else
                    {
                        if (rc.Bit(ref isRepG2[state]) == 0) distance = rep2;
                        else (distance, rep3) = (rep3, rep2);
                        rep2 = rep1;
                    }
                    rep1 = rep0;
                    rep0 = distance;
                }
                length = repeatLength.Decode(ref rc, posState);
                state = state < 7 ? 8 : 11;
            }
            else
            {
                (rep3, rep2, rep1) = (rep2, rep1, rep0);
                length = matchLength.Decode(ref rc, posState);
                state = state < 7 ? 7 : 10;

                var slot = rc.Tree(slots.AsSpan(Math.Min(length, 3) * 64, 64), 6);
                if (slot < 4) rep0 = (uint)slot;
                else
                {
                    var bits = (slot >> 1) - 1;
                    rep0 = (uint)(2 | (slot & 1)) << bits;
                    if (slot < 14) rep0 += rc.ReverseTree(special.AsSpan((int)rep0 - slot), bits);
                    else rep0 += (rc.Direct(bits - 4) << 4) + rc.ReverseTree(align, 4);
                }
                if (rep0 == uint.MaxValue) break; // end marker
            }

            length += 2;
            if (rep0 >= pos || length > size - pos) throw Corrupt();
            for (var i = 0; i < length; i++, pos++) output[pos] = output[pos - (int)rep0 - 1];
        }
        return pos == size ? output : throw Corrupt();
    }

    /// <summary>Valve's lump wrapper: "LZMA", uncompressed size, compressed size, properties, stream.</summary>
    public static byte[] DecompressValve(ReadOnlySpan<byte> data)
    {
        if (data.Length < 17 || !data.StartsWith("LZMA"u8)) throw Corrupt();
        var size = BinaryPrimitives.ReadInt32LittleEndian(data[4..]);
        var compressed = BinaryPrimitives.ReadInt32LittleEndian(data[8..]);
        if (compressed < 0 || compressed > data.Length - 17) throw Corrupt();
        return Decompress(data.Slice(12, 5), data.Slice(17, compressed), size);
    }

    private static InvalidDataException Corrupt() => new("Corrupt LZMA data.");

    private static ushort[] Probabilities(int count)
    {
        var result = new ushort[count];
        Array.Fill(result, (ushort)1024);
        return result;
    }

    private ref struct RangeDecoder
    {
        private readonly ReadOnlySpan<byte> _input;
        private int _position;
        private uint _range, _code;

        public RangeDecoder(ReadOnlySpan<byte> input)
        {
            if (input.Length < 5) throw Corrupt();
            _input = input;
            _position = 5;
            _range = uint.MaxValue;
            _code = BinaryPrimitives.ReadUInt32BigEndian(input[1..]);
        }

        private void Normalize()
        {
            if (_range >= 1u << 24) return;
            if (_position >= _input.Length) throw Corrupt();
            _range <<= 8;
            _code = (_code << 8) | _input[_position++];
        }

        public int Bit(ref ushort probability)
        {
            var bound = (_range >> 11) * probability;
            int bit;
            if (_code < bound)
            {
                probability += (ushort)((2048 - probability) >> 5);
                _range = bound;
                bit = 0;
            }
            else
            {
                probability -= (ushort)(probability >> 5);
                _code -= bound;
                _range -= bound;
                bit = 1;
            }
            Normalize();
            return bit;
        }

        public uint Direct(int count)
        {
            uint result = 0;
            while (count-- > 0)
            {
                _range >>= 1;
                var bit = _code >= _range;
                if (bit) _code -= _range;
                result = (result << 1) | (bit ? 1u : 0u);
                Normalize();
            }
            return result;
        }

        public int Tree(Span<ushort> probabilities, int bits)
        {
            var m = 1;
            for (var i = 0; i < bits; i++) m = (m << 1) | Bit(ref probabilities[m]);
            return m - (1 << bits);
        }

        public uint ReverseTree(Span<ushort> probabilities, int bits)
        {
            var m = 1;
            uint symbol = 0;
            for (var i = 0; i < bits; i++)
            {
                var bit = Bit(ref probabilities[m]);
                m = (m << 1) | bit;
                symbol |= (uint)bit << i;
            }
            return symbol;
        }
    }

    private sealed class LengthDecoder
    {
        private readonly ushort[] _choice = Probabilities(2), _low = Probabilities(16 * 8), _mid = Probabilities(16 * 8), _high = Probabilities(256);

        public int Decode(ref RangeDecoder rc, int posState)
        {
            if (rc.Bit(ref _choice[0]) == 0) return rc.Tree(_low.AsSpan(posState * 8, 8), 3);
            if (rc.Bit(ref _choice[1]) == 0) return 8 + rc.Tree(_mid.AsSpan(posState * 8, 8), 3);
            return 16 + rc.Tree(_high, 8);
        }
    }
}
