using System;
using System.Drawing;
using System.Windows.Forms;

namespace ModbusPoll
{
    /// <summary>一次「快捷写入」请求：站号、写入类型、地址、数值、重复次数与间隔。</summary>
    internal sealed class QuickWriteRequest
    {
        public byte UnitId;
        public int Type;
        public string AddressText;
        public string ValueText;
        public int Repeat;
        public int IntervalMs;
    }

    /// <summary>快捷写入对话框：向指定寄存器/线圈发送数值，支持重复发送与停止。</summary>
    internal sealed class QuickWriteDialog : Form
    {
        private const int ContentWidth = 468;

        private readonly MainForm _owner;
        private readonly NumericUpDown _numUnit;
        private readonly ComboBox _cboType;
        private readonly TextBox _txtAddress;
        private readonly TextBox _txtValue;
        private readonly NumericUpDown _numRepeat;
        private readonly NumericUpDown _numInterval;
        private readonly TextBox _txtLog;
        private readonly Label _lblResult;
        private readonly Button _btnSend;
        private readonly Button _btnCancel;

        private bool _running;
        private volatile bool _cancelRequested;

        public QuickWriteDialog(MainForm owner, byte unitId, int type, string address, string value)
        {
            _owner = owner;

            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(508, 404);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = UiTheme.Background;
            Font = UiTheme.FontBase;
            Text = "快捷写入";
            KeyPreview = true;

            Label caption = UiTheme.MakeLabel("向指定寄存器发送数值（支持重复发送，F4 快速打开）",
                UiTheme.FontSmall, UiTheme.TextMuted);
            caption.Location = new Point(20, 14);
            Controls.Add(caption);

            Label unitLabel = UiTheme.MakeLabel("站号", UiTheme.FontBase, UiTheme.TextNormal);
            unitLabel.Location = new Point(20, 56);
            Controls.Add(unitLabel);

            _numUnit = UiTheme.MakeNumeric(unitId < 1 ? 1 : unitId, 1, 247, 64);
            _numUnit.Location = new Point(70, 52);
            Controls.Add(_numUnit);

            Label typeLabel = UiTheme.MakeLabel("写入类型", UiTheme.FontBase, UiTheme.TextNormal);
            typeLabel.Location = new Point(160, 56);
            Controls.Add(typeLabel);

            _cboType = UiTheme.MakeCombo(180);
            _cboType.Items.AddRange(new object[]
            {
                "单寄存器 (06)", "多寄存器 (10)", "单线圈 (05)", "多线圈 (0F)", "浮点32 (10×2)"
            });
            _cboType.SelectedIndex = Math.Min(Math.Max(type, 0), 4);
            _cboType.Location = new Point(240, 52);
            _cboType.SelectedIndexChanged += OnTypeChanged;
            Controls.Add(_cboType);

            Label addressLabel = UiTheme.MakeLabel("地址", UiTheme.FontBase, UiTheme.TextNormal);
            addressLabel.Location = new Point(20, 104);
            Controls.Add(addressLabel);

            _txtAddress = UiTheme.StyleTextBox(null, address ?? "", 160);
            _txtAddress.AccessibleName = "写入地址";
            _txtAddress.Location = new Point(70, 100);
            Controls.Add(_txtAddress);

            Label valueLabel = UiTheme.MakeLabel("数值", UiTheme.FontBase, UiTheme.TextNormal);
            valueLabel.Location = new Point(250, 104);
            Controls.Add(valueLabel);

            _txtValue = UiTheme.StyleTextBox(null, value ?? "", 168);
            _txtValue.AccessibleName = "写入数值";
            _txtValue.Location = new Point(300, 100);
            Controls.Add(_txtValue);

            Label repeatLabel = UiTheme.MakeLabel("发送次数", UiTheme.FontBase, UiTheme.TextNormal);
            repeatLabel.Location = new Point(20, 152);
            Controls.Add(repeatLabel);

            _numRepeat = UiTheme.MakeNumeric(1, 1, 1000, 60);
            _numRepeat.Location = new Point(100, 148);
            Controls.Add(_numRepeat);

            Label intervalLabel = UiTheme.MakeLabel("间隔(ms)", UiTheme.FontBase, UiTheme.TextNormal);
            intervalLabel.Location = new Point(180, 152);
            Controls.Add(intervalLabel);

            _numInterval = UiTheme.MakeNumeric(200, 0, 60000, 70);
            _numInterval.Increment = 50;
            _numInterval.Location = new Point(260, 148);
            Controls.Add(_numInterval);

            Label hint = UiTheme.MakeLabel("地址示例：40001 / 0x10；多寄存器与多线圈可填多个值，用空格分隔，支持 0x 十六进制。",
                UiTheme.FontSmall, UiTheme.TextMuted);
            hint.Location = new Point(20, 184);
            Controls.Add(hint);

            _txtLog = new TextBox();
            _txtLog.Multiline = true;
            _txtLog.ReadOnly = true;
            _txtLog.ScrollBars = ScrollBars.Vertical;
            _txtLog.Font = UiTheme.FontSmall;
            _txtLog.BorderStyle = BorderStyle.FixedSingle;
            _txtLog.BackColor = Color.White;
            _txtLog.ForeColor = UiTheme.TextNormal;
            _txtLog.Location = new Point(20, 208);
            _txtLog.Size = new Size(ContentWidth, 100);
            Controls.Add(_txtLog);

            _lblResult = new Label();
            _lblResult.AutoSize = false;
            _lblResult.Location = new Point(20, 314);
            _lblResult.Size = new Size(ContentWidth, 20);
            _lblResult.Font = UiTheme.FontSmall;
            _lblResult.ForeColor = UiTheme.TextMuted;
            _lblResult.Text = "填写地址与数值后点击发送。";
            Controls.Add(_lblResult);

            _btnSend = UiTheme.MakeButton("发送", true, 92, 34);
            _btnSend.Location = new Point(296, 344);
            _btnSend.Click += OnSendClick;
            Controls.Add(_btnSend);

            _btnCancel = UiTheme.MakeButton("关闭", false, 92, 34);
            _btnCancel.Location = new Point(396, 344);
            _btnCancel.Click += OnCancelClick;
            Controls.Add(_btnCancel);

            _txtValue.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    OnSendClick(sender, EventArgs.Empty);
                }
            };

            if (string.IsNullOrEmpty(_txtAddress.Text))
                _txtAddress.Text = _cboType.SelectedIndex == 2 || _cboType.SelectedIndex == 3 ? "00001" : "40001";
            I18n.ApplyTo(this);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ScaleForCurrentDpi();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _txtAddress.Focus();
            _txtAddress.SelectAll();
        }

        /// <summary>WinForms 在本机高 DPI 下拿不到缩放系数，这里按 GDI DPI 手动放大布局。</summary>
        private void ScaleForCurrentDpi()
        {
            float factor;
            using (Graphics graphics = CreateGraphics())
                factor = graphics.DpiX / 96f;
            if (factor <= 1.01f) return;

            SuspendLayout();
            foreach (Control control in Controls)
            {
                control.Location = new Point((int)Math.Round(control.Left * factor),
                    (int)Math.Round(control.Top * factor));
                control.Size = new Size((int)Math.Round(control.Width * factor),
                    (int)Math.Round(control.Height * factor));
            }
            ClientSize = new Size((int)Math.Round(ClientSize.Width * factor),
                (int)Math.Round(ClientSize.Height * factor));
            ResumeLayout(true);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _cancelRequested = true;
            base.OnFormClosing(e);
        }

        private void OnTypeChanged(object sender, EventArgs e)
        {
            if (_txtAddress.Text.Trim().Length != 0) return;
            _txtAddress.Text = _cboType.SelectedIndex == 2 || _cboType.SelectedIndex == 3 ? "00001" : "40001";
        }

        private void OnSendClick(object sender, EventArgs e)
        {
            if (_running) return;

            QuickWriteRequest request = new QuickWriteRequest();
            request.UnitId = (byte)_numUnit.Value;
            request.Type = _cboType.SelectedIndex;
            request.AddressText = _txtAddress.Text.Trim();
            request.ValueText = _txtValue.Text.Trim();
            request.Repeat = (int)_numRepeat.Value;
            request.IntervalMs = (int)_numInterval.Value;

            _running = true;
            _cancelRequested = false;
            _btnSend.Enabled = false;
            _btnCancel.Text = I18n.T("停止");
            _btnCancel.Enabled = true;
            _txtLog.Clear();
            _lblResult.ForeColor = UiTheme.TextMuted;
            _lblResult.Text = I18n.T("发送中…");

            _owner.SubmitQuickWrite(request, delegate { return _cancelRequested; }, OnProgress, OnFinished);
        }

        private void OnCancelClick(object sender, EventArgs e)
        {
            if (_running)
            {
                _cancelRequested = true;
                _btnCancel.Enabled = false;
                _btnCancel.Text = I18n.T("停止中…");
                return;
            }
            Close();
        }

        private void OnProgress(int index, int total, bool ok, string message)
        {
            if (IsDisposed || Disposing) return;
            message = I18n.Dyn(message);
            _txtLog.AppendText(string.Format("[{0}/{1}] {2}", index, total, message) + Environment.NewLine);
            _lblResult.ForeColor = ok ? UiTheme.Success : UiTheme.Danger;
            _lblResult.Text = message;
        }

        private void OnFinished(bool ok, string message)
        {
            if (IsDisposed || Disposing) return;
            _running = false;
            _btnSend.Enabled = true;
            _btnCancel.Text = I18n.T("关闭");
            _btnCancel.Enabled = true;
            message = I18n.Dyn(message);
            _txtLog.AppendText("—— " + message + Environment.NewLine);
            _lblResult.ForeColor = ok ? UiTheme.Success : UiTheme.Danger;
            _lblResult.Text = message;
        }
    }
}
