using System;
using System.Buffers.Binary;

namespace OpenGaussConnector.Util
{
    /// <summary>
    /// SM3 digest (GB/T 32905-2016) used by openGauss SM3 password authentication.
    /// </summary>
    static class SM3Digest
    {
        static readonly uint[] IV =
        {
            0x7380166f, 0x4914b2b9, 0x172442d7, 0xda8a0600,
            0xa96f30bc, 0x163138aa, 0xe38dee4d, 0xb0fb0e4e
        };

        internal static byte[] Hash(byte[] data)
        {
            var bitLength = (ulong)data.Length * 8;
            var paddedLength = ((data.Length + 9 + 63) / 64) * 64;
            var padded = new byte[paddedLength];
            Buffer.BlockCopy(data, 0, padded, 0, data.Length);
            padded[data.Length] = 0x80;
            BinaryPrimitives.WriteUInt64BigEndian(padded.AsSpan(paddedLength - 8), bitLength);

            var v = new uint[8];
            Array.Copy(IV, v, IV.Length);
            var w = new uint[68];
            var wPrime = new uint[64];

            for (var block = 0; block < paddedLength; block += 64)
            {
                for (var i = 0; i < 16; i++)
                    w[i] = BinaryPrimitives.ReadUInt32BigEndian(padded.AsSpan(block + i * 4));

                for (var j = 16; j < 68; j++)
                {
                    var x = w[j - 16] ^ w[j - 9] ^ RotateLeft(w[j - 3], 15);
                    w[j] = x ^ RotateLeft(x, 15) ^ RotateLeft(x, 23)
                           ^ RotateLeft(w[j - 13], 7) ^ w[j - 6];
                }

                for (var j = 0; j < 64; j++)
                    wPrime[j] = w[j] ^ w[j + 4];

                var a = v[0];
                var b = v[1];
                var c = v[2];
                var d = v[3];
                var e = v[4];
                var f = v[5];
                var g = v[6];
                var h = v[7];

                for (var j = 0; j < 64; j++)
                {
                    var t = j < 16 ? 0x79cc4519u : 0x7a879d8au;
                    var ss1 = RotateLeft(RotateLeft(a, 12) + e + RotateLeft(t, j % 32), 7);
                    var ss2 = ss1 ^ RotateLeft(a, 12);
                    var tt1 = (j < 16 ? a ^ b ^ c : (a & b) | (a & c) | (b & c)) + d + ss2 + wPrime[j];
                    var tt2 = (j < 16 ? e ^ f ^ g : (e & f) | (~e & g)) + h + ss1 + w[j];
                    d = c;
                    c = RotateLeft(b, 9);
                    b = a;
                    a = tt1;
                    h = g;
                    g = RotateLeft(f, 19);
                    f = e;
                    e = tt2 ^ RotateLeft(tt2, 9) ^ RotateLeft(tt2, 17);
                }

                v[0] ^= a;
                v[1] ^= b;
                v[2] ^= c;
                v[3] ^= d;
                v[4] ^= e;
                v[5] ^= f;
                v[6] ^= g;
                v[7] ^= h;
            }

            var result = new byte[32];
            for (var i = 0; i < 8; i++)
                BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(i * 4), v[i]);
            return result;
        }

        static uint RotateLeft(uint value, int bits)
            => (value << bits) | (value >> (32 - bits));
    }
}
