using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace ModbusPoll
{
    /// <summary>
    /// 极简双语支持：界面文字以中文为键，英文模式按字典替换。
    /// 静态控件在窗体构建完成后由 ApplyTo 遍历翻译；动态文本（状态、日志）用 Dyn 做短语替换。
    /// </summary>
    public static class I18n
    {
        public const string Chinese = "zh";
        public const string English = "en";

        public static string Language { get; private set; }

        public static bool IsEnglish
        {
            get { return string.Equals(Language, English, StringComparison.OrdinalIgnoreCase); }
        }

        public static void SetLanguage(string language)
        {
            Language = string.Equals(language, English, StringComparison.OrdinalIgnoreCase) ? English : Chinese;
        }

        // ---------------------------------------------------------------- 静态界面文字

        private static readonly Dictionary<string, string> Texts = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "Modbus Poll · 主站调试工具", "Modbus Poll · Master Test Tool" },
            { "Modbus Poll · 主站调试工具 · 演示模式", "Modbus Poll · Master Test Tool · Demo" },
            { "主站轮询与调试工具 · TCP · RTU · ASCII · UDP · 支持 01/02/03/04/05/06/0F/10", "Master polling & debugging · TCP · RTU · ASCII · UDP · FC 01/02/03/04/05/06/0F/10" },
            { "新建窗口", "New Window" },
            { "使用说明", "Help" },
            { "通信方式", "Transport" },
            { "目标 IP / 主机", "Target IP / Host" },
            { "端口", "Port" },
            { "串口", "Serial Port" },
            { "波特率", "Baud Rate" },
            { "数据位", "Data Bits" },
            { "校验", "Parity" },
            { "停止位", "Stop Bits" },
            { "超时(ms)", "Timeout (ms)" },
            { "站号扫描", "Scan Units" },
            { "● 未连接", "● Disconnected" },
            { "● 已连接", "● Connected" },
            { "连接", "Connect" },
            { "断开", "Disconnect" },
            { "无(None)", "None" },
            { "偶(Even)", "Even" },
            { "奇(Odd)", "Odd" },
            { "标记(Mark)", "Mark" },
            { "空格(Space)", "Space" },
            { "1 位", "1 bit" },
            { "1.5 位", "1.5 bits" },
            { "2 位", "2 bits" },
            { "轮询块", "Poll Blocks" },
            { "每行定义一个定时读取任务，双击可编辑", "Each row is a timed read task; double-click to edit" },
            { "＋ 添加", "+ Add" },
            { "编辑", "Edit" },
            { "删除", "Delete" },
            { "复制", "Copy" },
            { "提示：周期越小刷新越快，设备响应慢时请适当加大超时与周期。", "Tip: shorter periods refresh faster; increase timeout/period for slow devices." },
            { "轮询", "On" },
            { "名称", "Name" },
            { "站号", "Unit" },
            { "功能码", "Func" },
            { "地址", "Addr" },
            { "数量", "Qty" },
            { "周期", "Period" },
            { "站 {0} · {1} · 起始 {2} · {3} 点 · {4} ms{5}", "Unit {0} · {1} · start {2} · {3} pts · {4} ms{5}" },
            { "数值监视", "Values" },
            { "未选择轮询块", "No block selected" },
            { "复制数值", "Copy" },
            { "快捷写入", "Quick Write" },
            { "数据宽度", "Data Width" },
            { "16 位寄存器", "16-bit registers" },
            { "32 位", "32-bit" },
            { "64 位", "64-bit" },
            { "字序", "Word Order" },
            { "16 位视图下字序不影响整数显示", "Word order: 32/64-bit only" },
            { "切换字序只影响 32/64 位解读", "Word order affects 32/64-bit only" },
            { "写入该地址…", "Write this address…" },
            { "复制该行", "Copy row" },
            { "写入测试", "Write Test" },
            { "原始报文", "Raw Frame" },
            { "报文日志", "Frame Log" },
            { "单寄存器 (06)", "Single register (06)" },
            { "多寄存器 (10)", "Multiple registers (10)" },
            { "单线圈 (05)", "Single coil (05)" },
            { "多线圈 (0F)", "Multiple coils (0F)" },
            { "浮点32·2寄存器 (10)", "Float32 · 2 registers (10)" },
            { "写入类型", "Write Type" },
            { "写入值（多值用空格分隔，支持 0x 十六进制）", "Value (space-separated, 0x hex supported)" },
            { "执行写入", "Write" },
            { "地址写法：40001 / 30001 / 00001 / 10001，也可用 0x10 或 &16 表示 0 基偏移。\r\n浮点写入按 ABCD 顺序，输入十进制小数，如 3.14159。", "Address: 40001 / 30001 / 00001 / 10001, or 0x10 / &16 for zero-based offset.\r\nFloat is written in ABCD order, e.g. 3.14159." },
            { "自动滚动", "Auto-scroll" },
            { "记录到 CSV", "Log to CSV" },
            { "清空", "Clear" },
            { "导出日志", "Export Log" },
            { "发送报文（十六进制，可含空格，例如：01 03 00 00 00 02）", "Send frame (hex, spaces allowed, e.g. 01 03 00 00 00 02)" },
            { "RTU 模式自动追加 CRC16（低位在前）", "Append CRC16 automatically in RTU mode (low byte first)" },
            { "发送报文", "Send Frame" },
            { "响应报文（原始字节，不校验帧结构）", "Response (raw bytes, frame structure not validated)" },
            { "就绪", "Ready" },
            { "请求 0 · 错误 0 · 成功率 --", "Requests 0 · Errors 0 · Success --" },
            { "添加轮询块", "Add Poll Block" },
            { "编辑轮询块", "Edit Poll Block" },
            { "新增轮询任务", "New Poll Task" },
            { "修改轮询任务", "Edit Poll Task" },
            { "定义站号、功能码与数据范围，工具会按周期自动读取。", "Define unit, function and data range; the tool reads it periodically." },
            { "01  读线圈", "01  Read Coils" },
            { "02  读离散输入", "02  Read Discrete Inputs" },
            { "03  读保持寄存器", "03  Read Holding Registers" },
            { "04  读输入寄存器", "04  Read Input Registers" },
            { "启用此轮询块", "Enable this block" },
            { "起始地址", "Start Address" },
            { "周期(ms)", "Period (ms)" },
            { "确定", "OK" },
            { "取消", "Cancel" },
            { "例：", "e.g. " },
            { "，也可填 0x10 或 &16（0 基偏移）", ", or 0x10 / &16 (zero-based)" },
            { "起始地址 + 数量超出 65535 上限", "Start address + quantity exceeds 65535" },
            { "向指定寄存器发送数值（支持重复发送，F4 快速打开）", "Send values to specific registers (repeat supported, F4 to open)" },
            { "浮点32 (10×2)", "Float32 (10×2)" },
            { "写入地址", "Write address" },
            { "写入数值", "Write value" },
            { "发送次数", "Repeat" },
            { "间隔(ms)", "Interval (ms)" },
            { "地址示例：40001 / 0x10；多寄存器与多线圈可填多个值，用空格分隔，支持 0x 十六进制。", "Address example: 40001 / 0x10; multiple values for multi-register/coil, space separated, 0x hex supported." },
            { "填写地址与数值后点击发送。", "Fill address and value, then click Send." },
            { "发送", "Send" },
            { "关闭", "Close" },
            { "停止", "Stop" },
            { "发送中…", "Sending…" },
            { "停止中…", "Stopping…" },
            { "扫描在线从站", "Scan online slaves" },
            { "逐个站号发送一次读取请求，有响应的站即为在线。", "Send one read request per unit; units that respond are online." },
            { "03 读保持寄存器", "03 Read Holding Registers" },
            { "04 读输入寄存器", "04 Read Input Registers" },
            { "01 读线圈", "01 Read Coils" },
            { "02 读离散输入", "02 Read Discrete Inputs" },
            { "起始站号", "Start Unit" },
            { "结束站号", "End Unit" },
            { "开始扫描", "Start Scan" },
            { "待扫描", "Idle" },
            { "结果", "Result" },
            { "耗时ms", "Elapsed ms" },
            { "说明", "Detail" },
            { "地址无效", "Invalid address" },
            { "结束站号不能小于起始站号。", "End unit must not be smaller than start unit." },
            { "提示", "Notice" },
            { "起始地址 + 数量超出 65535。", "Start address + quantity exceeds 65535." },
            { "在线(异常)", "Online (exception)" },
            { "无响应", "No response" },
            { "读线圈 (01)", "Read Coils (01)" },
            { "读离散输入 (02)", "Read Discrete Inputs (02)" },
            { "读保持寄存器 (03)", "Read Holding Registers (03)" },
            { "读输入寄存器 (04)", "Read Input Registers (04)" },
            { "未知", "Unknown" },
            { "01 线圈", "01 Coils" },
            { "02 离散输入", "02 Discrete" },
            { "03 保持寄存器", "03 Holding" },
            { "04 输入寄存器", "04 Input" },
            { "地址不能为空", "Address must not be empty" },
            { "十六进制地址无效（范围 0x0000..0xFFFF）", "Invalid hex address (0x0000..0xFFFF)" },
            { "地址必须是数字，例如 40001、0x10 或 &100", "Address must be a number, e.g. 40001, 0x10 or &100" },
            { "地址超出 0..65535", "Address out of range 0..65535" },
            { "6 位地址超出范围", "6-digit address out of range" },
            { "地址超出 0..65535；若是 4xxxx 编号请写成 5 位，例如 40001", "Address out of 0..65535; for 4xxxx write 5 digits, e.g. 40001" },
            { "请输入要写入的数值", "Enter a value to write" },
            { "单次最多写入 123 个寄存器", "At most 123 registers per write" },
            { "请输入要写入的线圈值（1/0）", "Enter coil value (1/0)" },
            { "线圈数量必须在 1..1968 之间", "Coil count must be within 1..1968" },
            { "ABCD 大端", "ABCD big-endian" },
            { "CDAB 字交换", "CDAB word swap" },
            { "BADC 字节交换", "BADC byte swap" },
            { "DCBA 小端", "DCBA little-endian" },
            { "ABCDEFGH 大端", "ABCDEFGH big-endian" },
            { "GHEFCDAB 字倒序", "GHEFCDAB reversed words" },
            { "BADCFEHG 字节交换", "BADCFEHG byte swap" },
            { "HGFEDCBA 小端", "HGFEDCBA little-endian" },
            { "保持寄存器", "Holding regs" },
            { "输出线圈状态", "Output coils" },
            { "输入寄存器", "Input regs" },
            { "离散输入", "Discrete in" },
        };

        private static readonly string[] PhraseKeys;
        private static readonly string[] PhraseValues;
        private static readonly Dictionary<string, string> Phrases;

        static I18n()
        {
            Language = Chinese;
            Phrases = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                { "占位-不会出现", "" },
                { "请求 ", "Requests " },
                { "错误 ", "Errors " },
                { "成功率 ", "Success rate " },
            };
            // 动态短语：用于状态栏、日志、错误消息等拼接文本
            Add("已断开连接", "Disconnected");
            Add("通信中断，连接已关闭", "Communication lost; connection closed");
            Add("连接已断开，等待自动重连", "Connection lost; waiting to reconnect");
            Add("原始报文接收失败：", "Raw receive failed: ");
            Add("已连接 · ", "Connected · ");
                Add("未连接 · 就绪", "Disconnected · Ready");
                Add("未连接 · ", "Disconnected · ");
            Add("未连接", "Disconnected");
            Add("已连接 ", "Connected ");
            Add("连接中…", "Connecting…");
            Add("连接失败", "Connection failed");
            Add("保存配置失败：", "Failed to save config: ");
            Add("切换语言失败：", "Failed to switch language: ");
            Add("请先连接设备再扫描", "Connect first before scanning");
            Add("请先连接设备（F5）", "Connect first (F5)");
            Add("请先连接设备", "Connect first");
            Add("写入中…", "Writing…");
            Add("单寄存器写入只能填 1 个值", "Single-register write accepts exactly one value");
            Add("单线圈写入只能填 1 个值", "Single-coil write accepts exactly one value");
            Add("请输入有效的十进制小数，例如 3.14159", "Enter a valid decimal number, e.g. 3.14159");
            Add("已停止：完成 ", "Stopped: ");
            Add("第 ", "Attempt ");
            Add(" 次失败：", " failed: ");
            Add("全部发送完成", "All sends completed");
            Add("离散输入为只读，不能写入", "Discrete inputs are read-only");
            Add("已复制该行数值", "Row values copied");
            Add("已复制 ", "Copied ");
            Add(" 行数值到剪贴板", " rows to clipboard");
            Add("复制失败：", "Copy failed: ");
            Add("已打开新窗口，配置文件：", "New window opened, config: ");
            Add("打开新窗口失败：", "Failed to open new window: ");
            Add("(未收到响应字节)", "(no response bytes)");
            Add("已收到 ", "Received ");
            Add(" 字节", " bytes");
            Add("报文含非十六进制字符：", "Frame contains non-hex characters: ");
            Add("请先输入十六进制报文，例如：01 03 00 00 00 02", "Enter a hex frame first, e.g. 01 03 00 00 00 02");
            Add("十六进制位数必须成对（当前 ", "Hex digits must be in pairs (current ");
            Add("正在记录报文 → ", "Logging frames → ");
            Add("已停止记录：", "Logging stopped: ");
            Add("日志已保存", "Log saved");
            Add("保存日志失败：", "Failed to save log: ");
            Add("创建记录文件失败：", "Failed to create log file: ");
            Add("尚未读取", "not read yet");
            Add("最近刷新 ", "last refresh ");
            Add("站 {0} · {1} · 起始 {2} · {3} 点 · {4} ms", "Unit {0} · {1} · start {2} · {3} pts · {4} ms");
            Add(" · 已停用", " · disabled");
            Add("请求 {0} · 错误 {1} · 成功率 {2}", "Requests {0} · Errors {1} · Success {2}");
            Add("站 ", "Unit ");
            Add(" · 起始 ", " · start ");
            Add(" 点 · ", " pts · ");
            Add("已写入 ", "Written ");
            Add(" 个寄存器（起始 ", " registers (start ");
            Add(" 个线圈（起始 ", " coils (start ");
            Add(" 个离散输入", " discrete inputs");
            Add(" 个寄存器", " registers");
            Add(" 个线圈", " coils");
            Add(" 站", " unit");
            Add(" 地址 ", " address ");
            Add(" 线圈 ", " coil ");
            Add("已按 ", "Float written as ");
            Add(" 写入浮点 ", " float ");
            Add("（", " (");
            Add("）", ")");
            Add("正在扫描 站 ", "Scanning units ");
            Add("已扫描 ", "Scanned ");
            Add(" 个站，在线 ", " units, online ");
            Add(" 个 · 当前站 ", " · current ");
            Add("扫描结束：共扫描 ", "Scan finished: ");
            Add("正在停止…", "Stopping…");
            Add("读到 ", "Read ");
            Add("在线", "online");
            Add("无法解析数值：", "Cannot parse value: ");
            Add("线圈值只能是 1/0：", "Coil value must be 1/0: ");
            Add("属于「", " belongs to \"");
            Add("」，与当前功能「", "\", but current function is \"");
            Add("」不匹配；如确需 0 基偏移请写成 &", "\" does not match; for zero-based offset write &");
            Add("」不匹配", "\" does not match");
            Add("确定删除轮询块「", "Delete poll block \"");
            Add("」？", "\"?");
            Add(" 副本", " copy");
            PhraseKeys = new string[Phrases.Count];
            PhraseValues = new string[Phrases.Count];
            int i = 0;
            foreach (KeyValuePair<string, string> pair in Phrases)
            {
                PhraseKeys[i] = pair.Key;
                PhraseValues[i] = pair.Value;
                i++;
            }
            Array.Sort(PhraseKeys, PhraseValues, StringComparer.Ordinal);
            Array.Reverse(PhraseKeys);
            Array.Reverse(PhraseValues);
        }

        // 静态构造里使用的辅助，避免集合初始化表达式里直接引用局部函数
        private static void Add(string chinese, string english)
        {
            Phrases[chinese] = english;
        }

        public static string T(string chinese)
        {
            if (string.IsNullOrEmpty(chinese) || !IsEnglish) return chinese;
            string english;
            return Texts.TryGetValue(chinese, out english) ? english : chinese;
        }

        public static string F(string chineseFormat, params object[] args)
        {
            return string.Format(T(chineseFormat), args);
        }

        /// <summary>翻译动态拼接文本（状态、日志、错误）。按最长短语优先替换。</summary>
        public static string Dyn(string text)
        {
            if (!IsEnglish || string.IsNullOrEmpty(text)) return text;
            string result = text;
            for (int i = 0; i < PhraseKeys.Length; i++)
            {
                if (result.IndexOf(PhraseKeys[i], StringComparison.Ordinal) < 0) continue;
                if (string.IsNullOrEmpty(PhraseValues[i])) continue;
                result = result.Replace(PhraseKeys[i], PhraseValues[i]);
            }
            return result;
        }

        // ---------------------------------------------------------------- 遍历翻译

        public static void ApplyTo(Control root)
        {
            if (root == null || !IsEnglish) return;
            ApplyControl(root);

            TabControl tabs = root as TabControl;
            if (tabs != null)
            {
                foreach (TabPage page in tabs.TabPages) ApplyControl(page);
            }

            ComboBox combo = root as ComboBox;
            if (combo != null) TranslateCombo(combo);

            DataGridView grid = root as DataGridView;
            if (grid != null)
            {
                foreach (DataGridViewColumn column in grid.Columns)
                    column.HeaderText = T(column.HeaderText);
            }

            ContextMenuStrip menu = root.ContextMenuStrip;
            if (menu != null) TranslateMenu(menu);

            foreach (Control child in root.Controls) ApplyTo(child);
        }

        private static void ApplyControl(Control control)
        {
            if (control == null) return;
            if (!string.IsNullOrEmpty(control.Text)) control.Text = T(control.Text);
        }

        private static void TranslateCombo(ComboBox combo)
        {
            if (combo.Items.Count == 0) return;
            int selected = combo.SelectedIndex;
            object[] items = new object[combo.Items.Count];
            combo.Items.CopyTo(items, 0);
            combo.BeginUpdate();
            combo.Items.Clear();
            foreach (object item in items)
            {
                string text = item as string;
                combo.Items.Add(text == null ? item : T(text));
            }
            combo.EndUpdate();
            if (selected >= 0 && selected < combo.Items.Count) combo.SelectedIndex = selected;
        }

        private static void TranslateMenu(ToolStrip strip)
        {
            foreach (ToolStripItem item in strip.Items)
            {
                ToolStripMenuItem menuItem = item as ToolStripMenuItem;
                if (menuItem != null)
                {
                    menuItem.Text = T(menuItem.Text);
                    if (menuItem.DropDownItems.Count > 0) TranslateMenu(menuItem.DropDown);
                }
            }
        }
    }
}
