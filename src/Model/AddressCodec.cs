using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ModbusPoll
{
    /// <summary>地址与数值的解析、显示。</summary>
    public static class AddressCodec
    {
        public static string FunctionLabel(BlockFunction function)
        {
            switch (function)
            {
                case BlockFunction.Coils: return "读线圈 (01)";
                case BlockFunction.DiscreteInputs: return "读离散输入 (02)";
                case BlockFunction.HoldingRegisters: return "读保持寄存器 (03)";
                case BlockFunction.InputRegisters: return "读输入寄存器 (04)";
                default: return "未知";
            }
        }

        public static string ShortFunctionLabel(BlockFunction function)
        {
            switch (function)
            {
                case BlockFunction.Coils: return "01 线圈";
                case BlockFunction.DiscreteInputs: return "02 离散输入";
                case BlockFunction.HoldingRegisters: return "03 保持寄存器";
                case BlockFunction.InputRegisters: return "04 输入寄存器";
                default: return "未知";
            }
        }

        public static string ToDisplayAddress(BlockFunction function, ushort address)
        {
            switch (function)
            {
                case BlockFunction.Coils: return (address + 1).ToString("00000");
                case BlockFunction.DiscreteInputs: return (address + 10001).ToString("00000");
                case BlockFunction.HoldingRegisters: return (address + 40001).ToString();
                case BlockFunction.InputRegisters: return (address + 30001).ToString();
                default: return address.ToString();
            }
        }

        /// <summary>
        /// 解析地址。支持：
        /// 40001/30001/10001/00001 五种标准编号；0x0010 十六进制；纯数字视为 0 基偏移；&amp;100 强制按 0 基偏移。
        /// </summary>
        public static bool TryParseAddress(string text, BlockFunction function, out ushort address, out string error)
        {
            address = 0;
            error = null;
            if (text == null || text.Trim().Length == 0)
            {
                error = "地址不能为空";
                return false;
            }

            string value = text.Trim();

            if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ||
                value.StartsWith("&", StringComparison.OrdinalIgnoreCase))
            {
                bool forcedOffset = value.StartsWith("&");
                string hexPart = forcedOffset ? value.Substring(1) : value.Substring(2);
                int parsed;
                if (!int.TryParse(hexPart, forcedOffset ? NumberStyles.Integer : NumberStyles.HexNumber,
                        CultureInfo.InvariantCulture, out parsed) || parsed < 0 || parsed > 65535)
                {
                    error = "十六进制地址无效（范围 0x0000..0xFFFF）";
                    return false;
                }
                address = (ushort)parsed;
                return true;
            }

            int number;
            if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out number) || number < 0)
            {
                error = "地址必须是数字，例如 40001、0x10 或 &100";
                return false;
            }

            if (number > 65535 && value.Length < 5)
            {
                error = "地址超出 0..65535";
                return false;
            }

            BlockFunction convention;
            int offset;
            if (value.Length == 5 && TryDecodeFiveDigit(value, out convention, out offset))
            {
                if (convention != function)
                {
                    error = string.Format("{0} 属于「{1}」，与当前功能「{2}」不匹配；如确需 0 基偏移请写成 &{3}",
                        value, ShortFunctionLabel(convention), ShortFunctionLabel(function), number);
                    return false;
                }
                address = (ushort)offset;
                return true;
            }

            if (value.Length == 6 && (value[0] == '4' || value[0] == '3'))
            {
                int baseValue = value[0] == '4' ? 400001 : 300001;
                convention = value[0] == '4' ? BlockFunction.HoldingRegisters : BlockFunction.InputRegisters;
                offset = number - baseValue;
                if (offset < 0 || offset > 65535)
                {
                    error = "6 位地址超出范围";
                    return false;
                }
                if (convention != function)
                {
                    error = string.Format("{0} 属于「{1}」，与当前功能「{2}」不匹配",
                        value, ShortFunctionLabel(convention), ShortFunctionLabel(function));
                    return false;
                }
                address = (ushort)offset;
                return true;
            }

            if (number > 65535)
            {
                error = "地址超出 0..65535；若是 4xxxx 编号请写成 5 位，例如 40001";
                return false;
            }

            address = (ushort)number;
            return true;
        }

        private static bool TryDecodeFiveDigit(string value, out BlockFunction function, out int offset)
        {
            function = BlockFunction.HoldingRegisters;
            offset = 0;
            int number = int.Parse(value, CultureInfo.InvariantCulture);
            switch (value[0])
            {
                case '0':
                    function = BlockFunction.Coils;
                    offset = number - 1;
                    break;
                case '1':
                    function = BlockFunction.DiscreteInputs;
                    offset = number - 10001;
                    break;
                case '3':
                    function = BlockFunction.InputRegisters;
                    offset = number - 30001;
                    break;
                case '4':
                    function = BlockFunction.HoldingRegisters;
                    offset = number - 40001;
                    break;
                default:
                    return false;
            }
            return offset >= 0 && offset <= 65535;
        }

        /// <summary>解析一串寄存器值：十进制、0x 十六进制，空格/逗号/分号分隔。</summary>
        public static bool TryParseRegisterValues(string text, out ushort[] values, out string error)
        {
            values = null;
            error = null;
            List<ushort> list = new List<ushort>();
            if (text == null || text.Trim().Length == 0)
            {
                error = "请输入要写入的数值";
                return false;
            }

            string[] parts = text.Split(new char[] { ' ', ',', ';', '\t', '\r', '\n' },
                StringSplitOptions.RemoveEmptyEntries);
            foreach (string raw in parts)
            {
                string token = raw.Trim();
                if (token.Length == 0) continue;
                int parsed;
                if (token.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                {
                    if (!int.TryParse(token.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out parsed))
                    {
                        error = "无法解析数值：" + token;
                        return false;
                    }
                }
                else if (!int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
                {
                    error = "无法解析数值：" + token;
                    return false;
                }

                if (parsed < -32768 || parsed > 65535)
                {
                    error = "寄存器值必须在 0..65535（或 -32768..32767）之间：" + token;
                    return false;
                }
                list.Add(unchecked((ushort)parsed));
            }

            if (list.Count == 0)
            {
                error = "请输入要写入的数值";
                return false;
            }
            if (list.Count > 123)
            {
                error = "单次最多写入 123 个寄存器";
                return false;
            }
            values = list.ToArray();
            return true;
        }

        public static bool TryParseBitValues(string text, out bool[] values, out string error)
        {
            values = null;
            error = null;
            List<bool> list = new List<bool>();
            if (text == null || text.Trim().Length == 0)
            {
                error = "请输入要写入的线圈值（1/0）";
                return false;
            }

            string[] parts = text.Split(new char[] { ' ', ',', ';', '\t', '\r', '\n' },
                StringSplitOptions.RemoveEmptyEntries);
            foreach (string raw in parts)
            {
                string token = raw.Trim();
                if (token.Length == 0) continue;
                if (token == "1" || token.Equals("on", StringComparison.OrdinalIgnoreCase) ||
                    token.Equals("true", StringComparison.OrdinalIgnoreCase))
                    list.Add(true);
                else if (token == "0" || token.Equals("off", StringComparison.OrdinalIgnoreCase) ||
                         token.Equals("false", StringComparison.OrdinalIgnoreCase))
                    list.Add(false);
                else
                {
                    error = "线圈值只能是 1/0：" + token;
                    return false;
                }
            }

            if (list.Count == 0 || list.Count > 1968)
            {
                error = "线圈数量必须在 1..1968 之间";
                return false;
            }
            values = list.ToArray();
            return true;
        }

        public static string FormatBinary(ushort value)
        {
            char[] buffer = new char[19];
            int index = 0;
            for (int bit = 15; bit >= 0; bit--)
            {
                buffer[index++] = ((value >> bit) & 1) == 1 ? '1' : '0';
                if (bit > 0 && bit % 4 == 0) buffer[index++] = ' ';
            }
            return new string(buffer, 0, index);
        }

        public static string FormatFloat(ushort high, ushort low, bool cdab)
        {
            uint bits = cdab
                ? ((uint)low << 16) | high
                : ((uint)high << 16) | low;
            float value = BitConverter.ToSingle(BitConverter.GetBytes(bits), 0);
            if (float.IsNaN(value) || float.IsInfinity(value)) return "";
            if (Math.Abs(value) >= 1e7 || (value != 0 && Math.Abs(value) < 1e-4))
                return value.ToString("0.#######E+0", CultureInfo.InvariantCulture);
            return value.ToString("0.#######", CultureInfo.InvariantCulture);
        }

        public static ushort[] ParseFloatPair(float value, bool cdab)
        {
            uint bits = BitConverter.ToUInt32(BitConverter.GetBytes(value), 0);
            ushort high = (ushort)(bits >> 16);
            ushort low = (ushort)(bits & 0xFFFF);
            return cdab
                ? new ushort[] { low, high }
                : new ushort[] { high, low };
        }
    }
}
