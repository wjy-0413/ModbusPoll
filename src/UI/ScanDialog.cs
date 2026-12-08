using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;

namespace ModbusPoll
{
    /// <summary>站号扫描：逐个站号发送读取请求，找出总线上的从站。</summary>
    public sealed class ScanDialog : Form
    {
        private readonly ModbusMaster _master;
        private readonly int _defaultTimeout;

        private NumericUpDown _numStart;
        private NumericUpDown _numEnd;
        private ComboBox _cboFunction;
        private TextBox _txtAddress;
        private NumericUpDown _numQuantity;
        private NumericUpDown _numTimeout;
        private Button _btnStart;
        private Button _btnStop;
        private Button _btnClose;
        private ProgressBar _progress;
        private Label _lblStatus;
        private DataGridView _grid;
        private Thread _worker;
        private volatile bool _stopRequested;
        private volatile bool _scanning;
        private int _onlineCount;
        private int _scannedCount;

        public ScanDialog(ModbusMaster master, int defaultTimeout, PollBlock selectedBlock)
        {
            _master = master;
            _defaultTimeout = Math.Max(200, defaultTimeout);
            _onlineCount = 0;
            _scannedCount = 0;

            Text = "站号扫描";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            BackColor = Color.White;
            Font = new Font("Microsoft YaHei UI", 9F);
            ClientSize = new Size(720, 508);

            Label title = UiTheme.MakeLabel("扫描在线从站", new Font("Microsoft YaHei UI", 13F, FontStyle.Bold), UiTheme.TextStrong);
            title.Location = new Point(22, 16);
            Controls.Add(title);

            Label sub = UiTheme.MakeLabel("逐个站号发送一次读取请求，有响应的站即为在线。", UiTheme.FontSmall, UiTheme.TextMuted);
            sub.Location = new Point(24, 46);
            Controls.Add(sub);

            _numStart = UiTheme.MakeNumeric(1, 1, 247, 66);
            _numEnd = UiTheme.MakeNumeric(32, 1, 247, 66);
            _cboFunction = UiTheme.MakeCombo(150);
            _cboFunction.Items.AddRange(new object[]
            {
                "03 读保持寄存器", "04 读输入寄存器", "01 读线圈", "02 读离散输入"
            });
            _cboFunction.SelectedIndex = 0;
            _txtAddress = UiTheme.StyleTextBox(null, "40001", 96);
            _numQuantity = UiTheme.MakeNumeric(10, 1, 125, 60);
            _numTimeout = UiTheme.MakeNumeric(_defaultTimeout, 100, 5000, 76);

            if (selectedBlock != null)
            {
                int unit = selectedBlock.UnitId;
                _numStart.Value = Math.Min(Math.Max(unit, 1), 247);
                _numEnd.Value = Math.Min(Math.Max(unit + 15, 1), 247);
                _cboFunction.SelectedIndex = Math.Max(0, (int)selectedBlock.Function - 1);
                _txtAddress.Text = selectedBlock.AddressText;
                _numQuantity.Value = Math.Min(Math.Max((int)selectedBlock.Quantity, 1), 125);
            }

            AddField(this, "起始站号", 24, 78, _numStart);
            AddField(this, "结束站号", 104, 78, _numEnd);
            AddField(this, "功能码", 184, 78, _cboFunction);
            AddField(this, "起始地址", 348, 78, _txtAddress);
            AddField(this, "数量", 458, 78, _numQuantity);
            AddField(this, "超时(ms)", 532, 78, _numTimeout);

            _btnStart = UiTheme.MakeButton("开始扫描", true, 104, 34);
            _btnStart.Location = new Point(392, 128);
            _btnStart.Click += OnStartClick;
            Controls.Add(_btnStart);

            _btnStop = UiTheme.MakeButton("停止", false, 84, 34);
            _btnStop.Location = new Point(504, 128);
            _btnStop.Enabled = false;
            _btnStop.Click += OnStopClick;
            Controls.Add(_btnStop);

            _btnClose = UiTheme.MakeButton("关闭", false, 88, 34);
            _btnClose.Location = new Point(596, 128);
            _btnClose.Click += delegate { Close(); };
            CancelButton = _btnClose;
            Controls.Add(_btnClose);

            _progress = new ProgressBar();
            _progress.Location = new Point(24, 138);
            _progress.Size = new Size(352, 14);
            _progress.Style = ProgressBarStyle.Continuous;
            Controls.Add(_progress);

            _lblStatus = UiTheme.MakeLabel("待扫描", UiTheme.FontSmall, UiTheme.TextMuted);
            _lblStatus.AutoSize = false;
            _lblStatus.Location = new Point(24, 160);
            _lblStatus.Size = new Size(660, 20);
            Controls.Add(_lblStatus);

            _grid = new DataGridView();
            _grid.Location = new Point(22, 188);
            _grid.Size = new Size(676, 296);
            _grid.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
            UiTheme.StyleGrid(_grid, true);
            AddColumn("站号", 70);
            AddColumn("结果", 110);
            AddColumn("耗时ms", 90);
            AddColumn("说明", 380);
            _grid.Columns[3].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            Controls.Add(_grid);

            FormClosing += OnFormClosing;
            I18n.ApplyTo(this);
        }

        private void AddColumn(string header, int width)
        {
            DataGridViewTextBoxColumn column = new DataGridViewTextBoxColumn();
            column.HeaderText = I18n.T(header);
            column.Width = width;
            column.ReadOnly = true;
            column.SortMode = DataGridViewColumnSortMode.NotSortable;
            _grid.Columns.Add(column);
        }

        private static void AddField(Control parent, string caption, int left, int top, Control control)
        {
            Label label = UiTheme.MakeLabel(caption, UiTheme.FontSmall, UiTheme.TextMuted);
            label.Location = new Point(left, top);
            parent.Controls.Add(label);
            control.Location = new Point(left, top + 20);
            parent.Controls.Add(control);
        }

        private BlockFunction SelectedFunction()
        {
            int index = _cboFunction.SelectedIndex;
            if (index == 1) return BlockFunction.InputRegisters;
            if (index == 2) return BlockFunction.Coils;
            if (index == 3) return BlockFunction.DiscreteInputs;
            return BlockFunction.HoldingRegisters;
        }

        private void OnStartClick(object sender, EventArgs e)
        {
            if (_scanning) return;

            ushort address;
            string error;
            BlockFunction function = SelectedFunction();
            if (!AddressCodec.TryParseAddress(_txtAddress.Text, function, out address, out error))
            {
                MessageBox.Show(this, I18n.Dyn(error), I18n.T("地址无效"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            int start = (int)_numStart.Value;
            int end = (int)_numEnd.Value;
            if (end < start)
            {
                MessageBox.Show(this, I18n.T("结束站号不能小于起始站号。"), I18n.T("提示"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            int quantity = (int)_numQuantity.Value;
            if ((long)address + quantity > 65536)
            {
                MessageBox.Show(this, I18n.T("起始地址 + 数量超出 65535。"), I18n.T("提示"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _grid.Rows.Clear();
            _onlineCount = 0;
            _scannedCount = 0;
            _progress.Minimum = 0;
            _progress.Maximum = end - start + 1;
            _progress.Value = 0;
            _stopRequested = false;
            _scanning = true;
            _btnStart.Enabled = false;
            _btnStop.Enabled = true;
            _btnClose.Enabled = false;
            _lblStatus.Text = I18n.F("正在扫描 站 {0} ~ {1} …", start, end);

            _worker = new Thread(delegate () { Scan(start, end, function, address, quantity); });
            _worker.IsBackground = true;
            _worker.Name = "StationScan";
            _worker.Start();
        }

        private void Scan(int start, int end, BlockFunction function, ushort address, int quantity)
        {
            int originalTimeout = _master.TimeoutMs;
            bool originalClose = _master.CloseOnError;
            _master.CloseOnError = false;
            _master.TimeoutMs = (int)Math.Min(_numTimeout.Value, 60000);

            try
            {
                for (int unit = start; unit <= end; unit++)
                {
                    if (_stopRequested) break;
                    int current = unit;
                    Stopwatch watch = Stopwatch.StartNew();
                    string result;
                    string note;
                    Color color;
                    bool online = false;

                    try
                    {
                        if (function == BlockFunction.HoldingRegisters)
                        {
                            ushort[] values = _master.ReadHoldingRegisters((byte)unit, address, (ushort)quantity);
                            note = "读到 " + values.Length + " 个寄存器";
                            online = true;
                            result = "在线";
                            color = UiTheme.Success;
                        }
                        else if (function == BlockFunction.InputRegisters)
                        {
                            ushort[] values = _master.ReadInputRegisters((byte)unit, address, (ushort)quantity);
                            note = "读到 " + values.Length + " 个寄存器";
                            online = true;
                            result = "在线";
                            color = UiTheme.Success;
                        }
                        else if (function == BlockFunction.Coils)
                        {
                            bool[] bits = _master.ReadCoils((byte)unit, address, (ushort)quantity);
                            note = "读到 " + bits.Length + " 个线圈";
                            online = true;
                            result = "在线";
                            color = UiTheme.Success;
                        }
                        else
                        {
                            bool[] bits = _master.ReadDiscreteInputs((byte)unit, address, (ushort)quantity);
                            note = "读到 " + bits.Length + " 个离散输入";
                            online = true;
                            result = "在线";
                            color = UiTheme.Success;
                        }
                    }
                    catch (ModbusSlaveException ex)
                    {
                        online = true;
                        result = "在线(异常)";
                        note = ex.Message;
                        color = UiTheme.Warning;
                    }
                    catch (Exception ex)
                    {
                        result = "无响应";
                        note = ex.Message;
                        color = UiTheme.TextMuted;
                    }

                    watch.Stop();
                    if (online) Interlocked.Increment(ref _onlineCount);
                    int scanned = Interlocked.Increment(ref _scannedCount);
                    long elapsed = watch.ElapsedMilliseconds;

                    Post(delegate
                    {
                        int index = _grid.Rows.Add(current.ToString(), result,
                            elapsed.ToString(CultureInfo.InvariantCulture), note);
                        DataGridViewRow row = _grid.Rows[index];
                        row.Cells[1].Style.ForeColor = color;
                        row.Cells[2].Style.ForeColor = UiTheme.TextMuted;
                        row.Cells[3].Style.ForeColor = online ? UiTheme.TextNormal : UiTheme.TextMuted;
                        if (_progress.Value < _progress.Maximum)
                            _progress.Value = Math.Min(scanned, _progress.Maximum);
                        _lblStatus.Text = I18n.F("已扫描 {0} 个站，在线 {1} 个 · 当前站 {2}",
                            scanned, _onlineCount, current);
                        _grid.FirstDisplayedScrollingRowIndex = index;
                    });

                    Thread.Sleep(10);
                }
            }
            finally
            {
                _master.TimeoutMs = originalTimeout;
                _master.CloseOnError = originalClose;
                Post(FinishScan);
            }
        }

        private void FinishScan()
        {
            _scanning = false;
            _btnStart.Enabled = true;
            _btnStop.Enabled = false;
            _btnClose.Enabled = true;
            _lblStatus.Text = I18n.F("扫描结束：共扫描 {0} 个站，在线 {1} 个。", _scannedCount, _onlineCount);
        }

        private void OnStopClick(object sender, EventArgs e)
        {
            _stopRequested = true;
            _btnStop.Enabled = false;
            _lblStatus.Text = I18n.T("正在停止…");
        }

        private void Post(Action action)
        {
            if (IsDisposed || Disposing) return;
            try
            {
                if (IsHandleCreated && InvokeRequired)
                    BeginInvoke(action);
                else if (IsHandleCreated)
                    action();
            }
            catch (Exception) { }
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            _stopRequested = true;
            if (_worker != null && _worker.IsAlive)
            {
                try { _worker.Join(400); }
                catch (Exception) { }
            }
        }
    }
}
