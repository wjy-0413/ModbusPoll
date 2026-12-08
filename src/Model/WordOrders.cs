using System;
using System.Globalization;

namespace ModbusPoll
{
    /// <summary>
    /// 32/64 位数据的四种字序/字节序组合。order:
    /// 0 = 大端（ABCD / ABCDEFGH）
    /// 1 = 16 位字交换（CDAB / GHEFCDAB）
    /// 2 = 字内字节交换（BADC / BADCFEHG）
    /// 3 = 小端（DCBA / HGFEDCBA）
    /// </summary>
    public static class WordOrders
    {
        public const int BigEndian = 0;
        public const int WordSwap = 1;
        public const int ByteSwap = 2;
        public const int LittleEndian = 3;

        private static readonly string[] Labels32 =
            { "ABCD 大端", "CDAB 字交换", "BADC 字节交换", "DCBA 小端" };

        private static readonly string[] Labels64 =
            { "ABCDEFGH 大端", "GHEFCDAB 字倒序", "BADCFEHG 字节交换", "HGFEDCBA 小端" };

        public static string[] GetLabels(int widthBytes)
        {
            return widthBytes == 8 ? Labels64 : Labels32;
        }

        public static string Label(int widthBytes, int order)
        {
            string[] labels = GetLabels(widthBytes);
            if (order < 0 || order >= labels.Length) order = 0;
            return labels[order];
        }

        // ---------------------------------------------------------------- 32 位

        public static uint Decode32(ushort r0, ushort r1, int order)
        {
            int a, b, c, d;
            switch (Normalize(order))
            {
                case WordSwap:
                    a = r1 >> 8; b = r1 & 0xFF; c = r0 >> 8; d = r0 & 0xFF;
                    break;
                case ByteSwap:
                    a = r0 & 0xFF; b = r0 >> 8; c = r1 & 0xFF; d = r1 >> 8;
                    break;
                case LittleEndian:
                    a = r1 & 0xFF; b = r1 >> 8; c = r0 & 0xFF; d = r0 >> 8;
                    break;
                default:
                    a = r0 >> 8; b = r0 & 0xFF; c = r1 >> 8; d = r1 & 0xFF;
                    break;
            }
            return ((uint)a << 24) | ((uint)b << 16) | ((uint)c << 8) | (uint)d;
        }

        public static ushort[] Encode32(uint value, int order)
        {
            int a = (int)((value >> 24) & 0xFF);
            int b = (int)((value >> 16) & 0xFF);
            int c = (int)((value >> 8) & 0xFF);
            int d = (int)(value & 0xFF);
            switch (Normalize(order))
            {
                case WordSwap:
                    return new[] { (ushort)((c << 8) | d), (ushort)((a << 8) | b) };
                case ByteSwap:
                    return new[] { (ushort)((b << 8) | a), (ushort)((d << 8) | c) };
                case LittleEndian:
                    return new[] { (ushort)((d << 8) | c), (ushort)((b << 8) | a) };
                default:
                    return new[] { (ushort)((a << 8) | b), (ushort)((c << 8) | d) };
            }
        }

        public static string FormatUInt32(ushort r0, ushort r1, int order)
        {
            return Decode32(r0, r1, order).ToString(CultureInfo.InvariantCulture);
        }

        public static string FormatInt32(ushort r0, ushort r1, int order)
        {
            return ((int)Decode32(r0, r1, order)).ToString(CultureInfo.InvariantCulture);
        }

        public static string FormatHex32(ushort r0, ushort r1, int order)
        {
            return "0x" + Decode32(r0, r1, order).ToString("X8");
        }

        public static string FormatFloat32(ushort r0, ushort r1, int order)
        {
            float value = BitConverter.ToSingle(BitConverter.GetBytes(Decode32(r0, r1, order)), 0);
            return FormatSingle(value);
        }

        // ---------------------------------------------------------------- 64 位

        public static ulong Decode64(ushort r0, ushort r1, ushort r2, ushort r3, int order)
        {
            // 规范字节 b0..b7（大端），按 order 从寄存器还原
            int[] b = new int[8];
            switch (Normalize(order))
            {
                case WordSwap:
                    b[0] = r3 >> 8; b[1] = r3 & 0xFF;
                    b[2] = r2 >> 8; b[3] = r2 & 0xFF;
                    b[4] = r1 >> 8; b[5] = r1 & 0xFF;
                    b[6] = r0 >> 8; b[7] = r0 & 0xFF;
                    break;
                case ByteSwap:
                    b[0] = r0 & 0xFF; b[1] = r0 >> 8;
                    b[2] = r1 & 0xFF; b[3] = r1 >> 8;
                    b[4] = r2 & 0xFF; b[5] = r2 >> 8;
                    b[6] = r3 & 0xFF; b[7] = r3 >> 8;
                    break;
                case LittleEndian:
                    b[0] = r3 & 0xFF; b[1] = r3 >> 8;
                    b[2] = r2 & 0xFF; b[3] = r2 >> 8;
                    b[4] = r1 & 0xFF; b[5] = r1 >> 8;
                    b[6] = r0 & 0xFF; b[7] = r0 >> 8;
                    break;
                default:
                    b[0] = r0 >> 8; b[1] = r0 & 0xFF;
                    b[2] = r1 >> 8; b[3] = r1 & 0xFF;
                    b[4] = r2 >> 8; b[5] = r2 & 0xFF;
                    b[6] = r3 >> 8; b[7] = r3 & 0xFF;
                    break;
            }

            ulong value = 0;
            for (int i = 0; i < 8; i++) value = (value << 8) | (uint)b[i];
            return value;
        }

        public static ushort[] Encode64(ulong value, int order)
        {
            int[] b = new int[8];
            for (int i = 7; i >= 0; i--)
            {
                b[i] = (int)(value & 0xFF);
                value >>= 8;
            }

            switch (Normalize(order))
            {
                case WordSwap:
                    return new[]
                    {
                        (ushort)((b[6] << 8) | b[7]), (ushort)((b[4] << 8) | b[5]),
                        (ushort)((b[2] << 8) | b[3]), (ushort)((b[0] << 8) | b[1])
                    };
                case ByteSwap:
                    return new[]
                    {
                        (ushort)((b[1] << 8) | b[0]), (ushort)((b[3] << 8) | b[2]),
                        (ushort)((b[5] << 8) | b[4]), (ushort)((b[7] << 8) | b[6])
                    };
                case LittleEndian:
                    return new[]
                    {
                        (ushort)((b[7] << 8) | b[6]), (ushort)((b[5] << 8) | b[4]),
                        (ushort)((b[3] << 8) | b[2]), (ushort)((b[1] << 8) | b[0])
                    };
                default:
                    return new[]
                    {
                        (ushort)((b[0] << 8) | b[1]), (ushort)((b[2] << 8) | b[3]),
                        (ushort)((b[4] << 8) | b[5]), (ushort)((b[6] << 8) | b[7])
                    };
            }
        }

        public static string FormatUInt64(ushort r0, ushort r1, ushort r2, ushort r3, int order)
        {
            return Decode64(r0, r1, r2, r3, order).ToString(CultureInfo.InvariantCulture);
        }

        public static string FormatInt64(ushort r0, ushort r1, ushort r2, ushort r3, int order)
        {
            return ((long)Decode64(r0, r1, r2, r3, order)).ToString(CultureInfo.InvariantCulture);
        }

        public static string FormatHex64(ushort r0, ushort r1, ushort r2, ushort r3, int order)
        {
            return "0x" + Decode64(r0, r1, r2, r3, order).ToString("X16");
        }

        public static string FormatFloat64(ushort r0, ushort r1, ushort r2, ushort r3, int order)
        {
            double value = BitConverter.ToDouble(BitConverter.GetBytes(Decode64(r0, r1, r2, r3, order)), 0);
            return FormatDouble(value);
        }

        // ---------------------------------------------------------------- 辅助

        private static int Normalize(int order)
        {
            if (order < 0 || order > 3) return 0;
            return order;
        }

        public static string FormatSingle(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) return "";
            if (Math.Abs(value) >= 1e7 || (value != 0 && Math.Abs(value) < 1e-4))
                return value.ToString("0.#######E+0", CultureInfo.InvariantCulture);
            return value.ToString("0.#######", CultureInfo.InvariantCulture);
        }

        public static string FormatDouble(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return "";
            if (Math.Abs(value) >= 1e7 || (value != 0 && Math.Abs(value) < 1e-4))
                return value.ToString("0.#######E+0", CultureInfo.InvariantCulture);
            return value.ToString("0.#######", CultureInfo.InvariantCulture);
        }
    }
}
