using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace ModbusPoll
{
    /// <summary>添加 / 编辑轮询块。</summary>
    public sealed class BlockDialog : Form
    {
        private readonly TextBox _txtName;
        private readonly NumericUpDown _numUnit;
        private readonly ComboBox _cboFunction;
        private readonly TextBox _txtAddress;
        private readonly Label _lblAddressHint;
        private readonly NumericUpDown _numQuantity;
        private readonly NumericUpDown _numPeriod;
        private readonly CheckBox _chkEnabled;
        private readonly Label _lblError;
        private PollBlock _result;

        public BlockDialog(PollBlock block)
        {
            Text = block == null ? "添加轮询块" : "编辑轮询块";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            BackColor = Color.White;
            Font = new Font("Microsoft YaHei UI", 9F);
            ClientSize = new Size(468, 372);

            Label header = new Label();
            header.Text = block == null ? "新增轮询任务" : "修改轮询任务";
            header.Font = new Font("Microsoft YaHei UI", 13F, FontStyle.Bold);
            header.ForeColor = UiTheme.TextStrong;
            header.AutoSize = true;
            header.Location = new Point(26, 18);
            Controls.Add(header);

            Label sub = new Label();
            sub.Text = "定义站号、功能码与数据范围，工具会按周期自动读取。";
            sub.ForeColor = UiTheme.TextMuted;
            sub.AutoSize = true;
            sub.Location = new Point(28, 50);
            Controls.Add(sub);

            PollBlock source = block ?? new PollBlock();
            _txtName = UiTheme.StyleTextBox(null, source.Name, 120);
            _numUnit = UiTheme.MakeNumeric(source.UnitId, 1, 247, 60);
            _cboFunction = UiTheme.MakeCombo(150);
            _cboFunction.Items.AddRange(new object[] { "01  读线圈", "02  读离散输入", "03  读保持寄存器", "04  读输入寄存器" });
            _cboFunction.SelectedIndex = (int)source.Function - 1;
            _txtAddress = UiTheme.StyleTextBox(null, AddressCodec.ToDisplayAddress(source.Function, source.StartAddress), 120);
            _lblAddressHint = new Label();
            _lblAddressHint.ForeColor = UiTheme.TextMuted;
            _lblAddressHint.Font = new Font("Microsoft YaHei UI", 8F);
            _lblAddressHint.AutoSize = true;
            _numQuantity = UiTheme.MakeNumeric(source.Quantity, 1, 125, 80);
            _numPeriod = UiTheme.MakeNumeric(source.PeriodMs, 100, 60000, 100);
            _chkEnabled = new CheckBox();
            _chkEnabled.Text = "启用此轮询块";
            _chkEnabled.Checked = source.Enabled;
            _chkEnabled.ForeColor = UiTheme.TextNormal;
            _chkEnabled.AutoSize = true;
            _chkEnabled.Location = new Point(120, 268);
            Controls.Add(_chkEnabled);

            AddRow(this, 26, 86, "名称", _txtName);
            AddRow(this, 26, 130, "站号", _numUnit);
            AddRow(this, 26, 174, "功能码", _cboFunction);
            AddRow(this, 26, 218, "起始地址", _txtAddress);
            _lblAddressHint.Location = new Point(146, 246);
            Controls.Add(_lblAddressHint);
            AddRow(this, 240, 130, "数量", _numQuantity);
            AddRow(this, 240, 174, "周期(ms)", _numPeriod);

            _lblError = new Label();
            _lblError.ForeColor = Color.FromArgb(220, 38, 38);
            _lblError.AutoSize = false;
            _lblError.Location = new Point(26, 296);
            _lblError.Size = new Size(410, 34);
            Controls.Add(_lblError);

            Button ok = UiTheme.MakeButton("确定", true, 96, 32);
            ok.Location = new Point(238, 330);
            ok.Click += OnOk;
            AcceptButton = ok;
            Controls.Add(ok);

            Button cancel = UiTheme.MakeButton("取消", false, 96, 32);
            cancel.Location = new Point(344, 330);
            cancel.DialogResult = DialogResult.Cancel;
            CancelButton = cancel;
            Controls.Add(cancel);

            _cboFunction.SelectedIndexChanged += OnFunctionChanged;
            UpdateAddressHint();
            I18n.ApplyTo(this);
            _txtAddress.Select();
        }

        public PollBlock Result
        {
            get { return _result; }
        }

        private void OnFunctionChanged(object sender, EventArgs e)
        {
            BlockFunction function = SelectedFunction();
            bool register = function == BlockFunction.HoldingRegisters || function == BlockFunction.InputRegisters;
            _numQuantity.Maximum = register ? 125 : 2000;

            // 功能码切换时，把已有地址换算成新编号体系，方便对照手册
            ushort address;
            string error;
            if (AddressCodec.TryParseAddress(_txtAddress.Text, function, out address, out error))
                _txtAddress.Text = AddressCodec.ToDisplayAddress(function, address);
            UpdateAddressHint();
        }

        private void UpdateAddressHint()
        {
            BlockFunction function = SelectedFunction();
            _lblAddressHint.Text = I18n.T("例：") + AddressCodec.ToDisplayAddress(function, 0) +
                I18n.T("，也可填 0x10 或 &16（0 基偏移）");
        }

        private BlockFunction SelectedFunction()
        {
            int index = _cboFunction.SelectedIndex;
            if (index < 0) index = 2;
            return (BlockFunction)(index + 1);
        }

        private void OnOk(object sender, EventArgs e)
        {
            string name = _txtName.Text.Trim();
            if (name.Length == 0) name = I18n.T("轮询块");

            BlockFunction function = SelectedFunction();
            ushort address;
            string error;
            if (!AddressCodec.TryParseAddress(_txtAddress.Text, function, out address, out error))
            {
                _lblError.Text = I18n.Dyn(error);
                _txtAddress.Focus();
                _txtAddress.SelectAll();
                return;
            }

            int quantity = (int)_numQuantity.Value;
            if ((long)address + quantity > 65536)
            {
                _lblError.Text = I18n.T("起始地址 + 数量超出 65535 上限");
                return;
            }

            PollBlock block = new PollBlock();
            block.Name = name;
            block.Enabled = _chkEnabled.Checked;
            block.UnitId = (byte)_numUnit.Value;
            block.Function = function;
            block.StartAddress = address;
            block.Quantity = (ushort)quantity;
            block.PeriodMs = (int)_numPeriod.Value;
            block.NextDue = DateTime.Now;

            _result = block;
            DialogResult = DialogResult.OK;
            Close();
        }

        private static void AddRow(Control parent, int labelX, int top, string label, Control control)
        {
            Label caption = new Label();
            caption.Text = label;
            caption.ForeColor = UiTheme.TextNormal;
            caption.AutoSize = true;
            caption.Location = new Point(labelX, top + 6);
            parent.Controls.Add(caption);

            control.Location = new Point(labelX + 74, top);
            parent.Controls.Add(control);
        }
    }
}
