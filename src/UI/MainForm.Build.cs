using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ModbusPoll
{
    public sealed partial class MainForm
    {
        private Button _btnAdd;
        private Button _btnEdit;
        private Button _btnDelete;
        private Button _btnCopy;
        private Button _btnUp;
        private Button _btnDown;
        private Button _btnConnect;
        private Button _btnScan;
        private Button _btnWrite;
        private Button _btnClearLog;
        private Button _btnSaveLog;
        private Button _btnHelp;
        private Button _btnCopyValues;
        private Button _btnQuickWrite;

        private ComboBox _cboMode;
        private Panel _pnlTcp;
        private Panel _pnlRtu;
        private TextBox _txtHost;
        private NumericUpDown _numPort;
        private ComboBox _cboSerial;
        private ComboBox _cboBaud;
        private ComboBox _cboDataBits;
        private ComboBox _cboParity;
        private ComboBox _cboStopBits;
        private NumericUpDown _numTimeout;

        private Label _lblConnStatus;
        private Label _lblSelected;
        private Label _lblWriteResult;
        private ToolStripStatusLabel _lblStats;
        private Label _lblLastError;

        private DataGridView _gridBlocks;
        private DataGridView _gridValues;
        private TabControl _tabs;
        private ComboBox _cboFloatOrder;
        private ComboBox _cboViewMode;
        private Label _lblViewHint;
        private Button _btnNewWindow;
        private ComboBox _cboLanguage;
        private TextBox _txtRawInput;
        private TextBox _txtRawOutput;
        private CheckBox _chkRawCrc;
        private Button _btnRawSend;
        private Label _lblRawStatus;

        private NumericUpDown _numWriteUnit;
        private ComboBox _cboWriteType;
        private TextBox _txtWriteAddress;
        private TextBox _txtWriteValue;

        private RichTextBox _rtbLog;
        private CheckBox _chkAutoScroll;
        private CheckBox _chkRecord;
        private StatusStrip _statusStrip;

        private void BuildUi()
        {
            SuspendLayout();

            Text = "Modbus Poll · 主站调试工具";
            BackColor = UiTheme.Background;
            Font = UiTheme.FontBase;
            MinimumSize = new Size(1120, 680);
            ClientSize = new Size(1280, 780);
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            StartPosition = FormStartPosition.CenterScreen;
            DoubleBuffered = true;
            KeyPreview = true;

            Controls.Add(BuildMainArea());
            Controls.Add(BuildConnectionArea());
            Controls.Add(BuildHeader());
            Controls.Add(BuildStatusStrip());

            ResumeLayout(true);
        }

        // ------------------------------------------------------------------ 顶部标题

        private Panel BuildHeader()
        {
            Panel header = new Panel();
            header.Dock = DockStyle.Top;
            header.Height = 68;
            header.BackColor = UiTheme.HeaderStart;
            header.Paint += delegate (object sender, PaintEventArgs e)
            {
                Panel panel = (Panel)sender;
                using (LinearGradientBrush brush = new LinearGradientBrush(
                    new Rectangle(0, 0, panel.Width + 1, panel.Height + 1),
                    UiTheme.HeaderStart, UiTheme.HeaderEnd, LinearGradientMode.Horizontal))
                {
                    e.Graphics.FillRectangle(brush, panel.ClientRectangle);
                }

                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (SolidBrush glow = new SolidBrush(Color.FromArgb(26, 255, 255, 255)))
                {
                    e.Graphics.FillEllipse(glow, panel.Width - 260, -70, 220, 220);
                    e.Graphics.FillEllipse(glow, panel.Width - 130, 10, 90, 90);
                }

                using (SolidBrush accent = new SolidBrush(Color.FromArgb(96, 165, 250)))
                {
                    e.Graphics.FillRectangle(accent, 0, panel.Height - 3, 118, 3);
                }
            };

            Label title = UiTheme.MakeLabel("MODBUS POLL", UiTheme.FontBigTitle, Color.White);
            title.Location = new Point(22, 10);
            header.Controls.Add(title);

            Label subtitle = UiTheme.MakeLabel("主站轮询与调试工具 · TCP · RTU · ASCII · UDP · 支持 01/02/03/04/05/06/0F/10",
                UiTheme.FontSmall, Color.FromArgb(191, 211, 247));
            subtitle.Location = new Point(24, 42);
            header.Controls.Add(subtitle);

            Panel helpHost = new Panel();
            helpHost.Dock = DockStyle.Right;
            helpHost.Width = 360;
            helpHost.BackColor = Color.Transparent;
            header.Controls.Add(helpHost);

            _cboLanguage = UiTheme.MakeCombo(96);
            _cboLanguage.Items.AddRange(new object[] { "中文", "English" });
            _cboLanguage.SelectedIndex = I18n.IsEnglish ? 1 : 0;
            _cboLanguage.Location = new Point(16, 18);
            _cboLanguage.SelectedIndexChanged += OnLanguageChanged;
            helpHost.Controls.Add(_cboLanguage);

            _btnNewWindow = UiTheme.MakeButton("新建窗口", false, 96, 32);
            _btnNewWindow.BackColor = Color.FromArgb(30, 64, 175);
            _btnNewWindow.ForeColor = Color.White;
            _btnNewWindow.FlatAppearance.BorderColor = Color.FromArgb(96, 165, 250);
            _btnNewWindow.FlatAppearance.MouseOverBackColor = Color.FromArgb(37, 99, 235);
            _btnNewWindow.Location = new Point(128, 18);
            _btnNewWindow.Click += OnNewWindowClick;
            helpHost.Controls.Add(_btnNewWindow);

            _btnHelp = UiTheme.MakeButton("使用说明", false, 96, 32);
            _btnHelp.BackColor = Color.FromArgb(30, 64, 175);
            _btnHelp.ForeColor = Color.White;
            _btnHelp.FlatAppearance.BorderColor = Color.FromArgb(96, 165, 250);
            _btnHelp.FlatAppearance.MouseOverBackColor = Color.FromArgb(37, 99, 235);
            _btnHelp.Location = new Point(244, 18);
            _btnHelp.Click += OnHelpClick;
            helpHost.Controls.Add(_btnHelp);

            return header;
        }

        // ------------------------------------------------------------------ 连接区

        private Panel BuildConnectionArea()
        {
            Panel area = new Panel();
            area.Dock = DockStyle.Top;
            area.Height = 112;
            area.BackColor = UiTheme.Background;
            area.Padding = new Padding(14, 8, 14, 4);

            Panel card = UiTheme.MakeCard();
            card.Dock = DockStyle.Fill;
            area.Controls.Add(card);

            Label modeCaption = UiTheme.MakeLabel("通信方式", UiTheme.FontSmall, UiTheme.TextMuted);
            modeCaption.Location = new Point(18, 10);
            card.Controls.Add(modeCaption);

            _cboMode = UiTheme.MakeCombo(126);
            _cboMode.Items.AddRange(new object[] { "Modbus TCP", "Modbus RTU", "Modbus ASCII", "Modbus UDP" });
            _cboMode.SelectedIndex = 0;
            _cboMode.Location = new Point(18, 30);
            _cboMode.SelectedIndexChanged += OnModeChanged;
            card.Controls.Add(_cboMode);

            _pnlTcp = new Panel();
            _pnlTcp.Location = new Point(150, 4);
            _pnlTcp.Size = new Size(300, 84);
            card.Controls.Add(_pnlTcp);

            AddField(_pnlTcp, "目标 IP / 主机", 0, 6, 150);
            _txtHost = (TextBox)_pnlTcp.Controls[_pnlTcp.Controls.Count - 1];
            AddField(_pnlTcp, "端口", 166, 6, 74, true);
            _numPort = (NumericUpDown)_pnlTcp.Controls[_pnlTcp.Controls.Count - 1];
            _numPort.Minimum = 1;
            _numPort.Maximum = 65535;
            _numPort.Value = 502;

            _pnlRtu = new Panel();
            _pnlRtu.Location = new Point(150, 4);
            _pnlRtu.Size = new Size(500, 84);
            _pnlRtu.Visible = false;
            card.Controls.Add(_pnlRtu);

            AddField(_pnlRtu, "串口", 0, 6, 96, false, true);
            _cboSerial = (ComboBox)_pnlRtu.Controls[_pnlRtu.Controls.Count - 1];
            AddField(_pnlRtu, "波特率", 106, 6, 92, false, true);
            _cboBaud = (ComboBox)_pnlRtu.Controls[_pnlRtu.Controls.Count - 1];
            AddField(_pnlRtu, "数据位", 208, 6, 62, false, true);
            _cboDataBits = (ComboBox)_pnlRtu.Controls[_pnlRtu.Controls.Count - 1];
            AddField(_pnlRtu, "校验", 280, 6, 82, false, true);
            _cboParity = (ComboBox)_pnlRtu.Controls[_pnlRtu.Controls.Count - 1];
            AddField(_pnlRtu, "停止位", 372, 6, 78, false, true);
            _cboStopBits = (ComboBox)_pnlRtu.Controls[_pnlRtu.Controls.Count - 1];

            Label timeoutCaption = UiTheme.MakeLabel("超时(ms)", UiTheme.FontSmall, UiTheme.TextMuted);
            timeoutCaption.Location = new Point(660, 10);
            card.Controls.Add(timeoutCaption);

            _numTimeout = UiTheme.MakeNumeric(1000, 100, 60000, 76);
            _numTimeout.Location = new Point(660, 30);
            _numTimeout.Increment = 100;
            card.Controls.Add(_numTimeout);

            _btnScan = UiTheme.MakeButton("站号扫描", false, 96, 34);
            _btnScan.Location = new Point(748, 28);
            _btnScan.Click += OnScanClick;
            card.Controls.Add(_btnScan);

            Panel rightSide = new Panel();
            rightSide.Dock = DockStyle.Right;
            rightSide.Width = 300;
            rightSide.BackColor = Color.White;
            card.Controls.Add(rightSide);

            _lblConnStatus = UiTheme.MakeLabel("● 未连接", UiTheme.FontBold, UiTheme.TextMuted);
            _lblConnStatus.AutoSize = false;
            _lblConnStatus.Size = new Size(286, 22);
            _lblConnStatus.TextAlign = ContentAlignment.MiddleRight;
            _lblConnStatus.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _lblConnStatus.Location = new Point(0, 8);
            rightSide.Controls.Add(_lblConnStatus);

            _lblLastError = UiTheme.MakeLabel("", UiTheme.FontSmall, UiTheme.Danger);
            _lblLastError.AutoSize = false;
            _lblLastError.Size = new Size(286, 18);
            _lblLastError.TextAlign = ContentAlignment.MiddleRight;
            _lblLastError.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _lblLastError.Location = new Point(0, 30);
            rightSide.Controls.Add(_lblLastError);

            _btnConnect = UiTheme.MakeButton("连接", true, 112, 38);
            _btnConnect.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnConnect.Location = new Point(174, 50);
            _btnConnect.Click += OnConnectClick;
            rightSide.Controls.Add(_btnConnect);


            // 串口下拉框内容
            foreach (string portName in System.IO.Ports.SerialPort.GetPortNames())
                _cboSerial.Items.Add(portName);
            if (_cboSerial.Items.Count == 0) _cboSerial.Items.Add("COM1");
            _cboSerial.SelectedIndex = 0;
            _cboSerial.DropDownStyle = ComboBoxStyle.DropDown;

            foreach (object rate in new object[] { 1200, 2400, 4800, 9600, 19200, 38400, 57600, 115200 })
                _cboBaud.Items.Add(rate);
            _cboBaud.SelectedItem = 9600;

            foreach (object bits in new object[] { 5, 6, 7, 8 })
                _cboDataBits.Items.Add(bits);
            _cboDataBits.SelectedItem = 8;

            _cboParity.Items.AddRange(new object[] { "无(None)", "偶(Even)", "奇(Odd)", "标记(Mark)", "空格(Space)" });
            _cboParity.SelectedIndex = 0;

            _cboStopBits.Items.AddRange(new object[] { "1 位", "1.5 位", "2 位" });
            _cboStopBits.SelectedIndex = 0;

            return area;
        }

        private static void AddField(Control parent, string caption, int left, int top, int width)
        {
            Label label = UiTheme.MakeLabel(caption, UiTheme.FontSmall, UiTheme.TextMuted);
            label.Location = new Point(left, top);
            parent.Controls.Add(label);

            Control control = UiTheme.StyleTextBox(null, "", width);
            control.Location = new Point(left, top + 20);
            parent.Controls.Add(control);
        }

        private static void AddField(Control parent, string caption, int left, int top, int width, bool numeric)
        {
            AddField(parent, caption, left, top, width, numeric, false);
        }

        private static void AddField(Control parent, string caption, int left, int top, int width, bool numeric, bool combo)
        {
            Label label = UiTheme.MakeLabel(caption, UiTheme.FontSmall, UiTheme.TextMuted);
            label.Location = new Point(left, top);
            parent.Controls.Add(label);

            Control control;
            if (combo)
                control = UiTheme.MakeCombo(width);
            else if (numeric)
                control = UiTheme.MakeNumeric(0, 0, 65535, width);
            else
                control = UiTheme.StyleTextBox(null, "", width);
            control.Location = new Point(left, top + 20);
            parent.Controls.Add(control);
        }

        // ------------------------------------------------------------------ 主体

        private Control BuildMainArea()
        {
            SplitContainer split = new SplitContainer();
            split.Dock = DockStyle.Fill;
            split.BackColor = UiTheme.Background;
            split.FixedPanel = FixedPanel.Panel1;
            split.SplitterWidth = 6;
            split.Panel1.Padding = new Padding(14, 6, 4, 12);
            split.Panel2.Padding = new Padding(4, 6, 14, 12);

            split.Panel1.Controls.Add(BuildBlocksCard());
            split.Panel2.Controls.Add(BuildRightArea());

            try { split.SplitterDistance = 486; }
            catch (Exception) { }
            split.Resize += delegate (object sender, EventArgs e)
            {
                // 限制左侧面板宽度，保持右侧数值区足够宽
                int max = split.Width - 560;
                if (max < 460) max = 460;
                int target = split.Width * 40 / 100;
                if (target < 460) target = 460;
                if (target > max) target = max;
                if (split.SplitterDistance != target)
                {
                    try { split.SplitterDistance = target; }
                    catch (Exception) { }
                }
            };

            return split;
        }

        private Control BuildBlocksCard()
        {
            Panel card = UiTheme.MakeCard();
            card.Dock = DockStyle.Fill;

            Panel head = new Panel();
            head.Dock = DockStyle.Top;
            head.Height = 96;
            head.BackColor = Color.White;
            card.Controls.Add(head);
            Label title = UiTheme.MakeLabel("轮询块", UiTheme.FontBold, UiTheme.TextStrong);
            title.Font = new Font("Microsoft YaHei UI", 11F, FontStyle.Bold);
            title.Location = new Point(16, 12);
            head.Controls.Add(title);

            Label subtitle = UiTheme.MakeLabel("每行定义一个定时读取任务，双击可编辑", UiTheme.FontSmall, UiTheme.TextMuted);
            subtitle.Location = new Point(16, 37);
            head.Controls.Add(subtitle);

            _btnAdd = MakeToolButton("＋ 添加", 78, 16);
            _btnAdd.Click += OnAddBlockClick;
            head.Controls.Add(_btnAdd);

            _btnEdit = MakeToolButton("编辑", 58, 100);
            _btnEdit.Click += OnEditBlockClick;
            head.Controls.Add(_btnEdit);

            _btnDelete = MakeToolButton("删除", 58, 164);
            _btnDelete.Click += OnDeleteBlockClick;
            head.Controls.Add(_btnDelete);

            _btnCopy = MakeToolButton("复制", 58, 228);
            _btnCopy.Click += OnCopyBlockClick;
            head.Controls.Add(_btnCopy);

            _btnUp = MakeToolButton("↑", 34, 292);
            _btnUp.Click += OnMoveUpClick;
            head.Controls.Add(_btnUp);

            _btnDown = MakeToolButton("↓", 34, 332);
            _btnDown.Click += OnMoveDownClick;
            head.Controls.Add(_btnDown);

            Panel foot = new Panel();
            foot.Dock = DockStyle.Bottom;
            foot.Height = 30;
            foot.BackColor = Color.White;
            card.Controls.Add(foot);

            Label hint = UiTheme.MakeLabel("提示：周期越小刷新越快，设备响应慢时请适当加大超时与周期。",
                UiTheme.FontSmall, UiTheme.TextMuted);
            hint.Location = new Point(16, 6);
            foot.Controls.Add(hint);

            Panel body = new Panel();
            body.Dock = DockStyle.Fill;
            body.BackColor = Color.White;
            body.Padding = new Padding(14, 0, 14, 8);
            card.Controls.Add(body);
            body.BringToFront();

            _gridBlocks = new DataGridView();
            _gridBlocks.Dock = DockStyle.Fill;
            UiTheme.StyleGrid(_gridBlocks, false);
            BuildBlockColumns();
            _gridBlocks.CellDoubleClick += OnBlockGridDoubleClick;
            _gridBlocks.CellValueChanged += OnBlockGridCellValueChanged;
            _gridBlocks.CurrentCellDirtyStateChanged += OnBlockGridDirtyState;
            _gridBlocks.SelectionChanged += OnBlockSelectionChanged;
            _gridBlocks.CellMouseDown += OnBlockGridCellMouseDown;
            body.Controls.Add(_gridBlocks);

            return card;
        }

        private Button MakeToolButton(string text, int width, int left)
        {
            Button button = UiTheme.MakeButton(text, false, width, 30);
            button.Location = new Point(left, 58);
            button.Font = UiTheme.FontSmall;
            return button;
        }

        private void BuildBlockColumns()
        {
            bool en = I18n.IsEnglish;
            int enabledWidth = en ? 36 : 40;
            int nameMinWidth = en ? 80 : 88;
            int unitWidth = en ? 44 : 42;
            int functionWidth = en ? 92 : 100;
            int addressWidth = en ? 50 : 52;
            int quantityWidth = 42;
            int periodWidth = 56;

            DataGridViewCheckBoxColumn enabled = new DataGridViewCheckBoxColumn();
            enabled.HeaderText = "轮询";
            enabled.Width = enabledWidth;
            enabled.Tag = enabledWidth;
            enabled.ReadOnly = false;
            enabled.SortMode = DataGridViewColumnSortMode.NotSortable;
            _gridBlocks.Columns.Add(enabled);

            DataGridViewTextBoxColumn name = new DataGridViewTextBoxColumn();
            name.HeaderText = "名称";
            name.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            name.MinimumWidth = nameMinWidth;
            name.Tag = nameMinWidth;
            name.ReadOnly = true;
            name.SortMode = DataGridViewColumnSortMode.NotSortable;
            _gridBlocks.Columns.Add(name);

            DataGridViewTextBoxColumn unit = new DataGridViewTextBoxColumn();
            unit.HeaderText = "站号";
            unit.Width = unitWidth;
            unit.Tag = unitWidth;
            unit.ReadOnly = true;
            unit.SortMode = DataGridViewColumnSortMode.NotSortable;
            _gridBlocks.Columns.Add(unit);

            DataGridViewTextBoxColumn function = new DataGridViewTextBoxColumn();
            function.HeaderText = "功能码";
            function.Width = functionWidth;
            function.Tag = functionWidth;
            function.ReadOnly = true;
            function.SortMode = DataGridViewColumnSortMode.NotSortable;
            _gridBlocks.Columns.Add(function);

            DataGridViewTextBoxColumn address = new DataGridViewTextBoxColumn();
            address.HeaderText = "地址";
            address.Width = addressWidth;
            address.Tag = addressWidth;
            address.ReadOnly = true;
            address.SortMode = DataGridViewColumnSortMode.NotSortable;
            _gridBlocks.Columns.Add(address);

            DataGridViewTextBoxColumn quantity = new DataGridViewTextBoxColumn();
            quantity.HeaderText = "数量";
            quantity.Width = quantityWidth;
            quantity.Tag = quantityWidth;
            quantity.ReadOnly = true;
            quantity.SortMode = DataGridViewColumnSortMode.NotSortable;
            _gridBlocks.Columns.Add(quantity);

            DataGridViewTextBoxColumn period = new DataGridViewTextBoxColumn();
            period.HeaderText = "周期";
            period.Width = periodWidth;
            period.Tag = periodWidth;
            period.ReadOnly = true;
            period.SortMode = DataGridViewColumnSortMode.NotSortable;
            _gridBlocks.Columns.Add(period);
        }

        private Control BuildRightArea()
        {
            SplitContainer vertical = new SplitContainer();
            vertical.Dock = DockStyle.Fill;
            vertical.Orientation = Orientation.Horizontal;
            vertical.SplitterWidth = 6;
            vertical.BackColor = UiTheme.Background;

            vertical.Panel1.Controls.Add(BuildValuesCard());
            vertical.Panel2.Controls.Add(BuildTabsCard());

            vertical.Resize += delegate (object sender, EventArgs e)
            {
                try
                {
                    if (vertical.Height > 460)
                    {
                        vertical.Panel1MinSize = 240;
                        vertical.Panel2MinSize = 190;
                    }
                }
                catch (Exception) { }

                int target = vertical.Height * 56 / 100;
                int min = 250;
                int max = vertical.Height - 210;
                if (max < min) max = min;
                if (target < min) target = min;
                if (target > max) target = max;
                try
                {
                    if (vertical.SplitterDistance != target && target > 0)
                        vertical.SplitterDistance = target;
                }
                catch (Exception) { }
            };

            return vertical;
        }

        private Control BuildValuesCard()
        {
            Panel card = UiTheme.MakeCard();
            card.Dock = DockStyle.Fill;

            Panel head = new Panel();
            head.Dock = DockStyle.Top;
            head.Height = 58;
            head.BackColor = Color.White;
            card.Controls.Add(head);

            Label title = UiTheme.MakeLabel("数值监视", UiTheme.FontBold, UiTheme.TextStrong);
            title.Font = new Font("Microsoft YaHei UI", 11F, FontStyle.Bold);
            title.Location = new Point(16, 12);
            head.Controls.Add(title);

            _lblSelected = UiTheme.MakeLabel("未选择轮询块", UiTheme.FontSmall, UiTheme.TextMuted);
            _lblSelected.Location = new Point(16, 35);
            head.Controls.Add(_lblSelected);

            FlowLayoutPanel actions = new FlowLayoutPanel();
            actions.Dock = DockStyle.Right;
            actions.Width = 214;
            actions.FlowDirection = FlowDirection.RightToLeft;
            actions.WrapContents = false;
            actions.Padding = new Padding(0, 6, 12, 0);
            actions.BackColor = Color.White;
            head.Controls.Add(actions);

            _btnCopyValues = UiTheme.MakeButton("复制数值", false, 92, 30);
            _btnCopyValues.Font = UiTheme.FontSmall;
            _btnCopyValues.Margin = new Padding(8, 0, 0, 0);
            _btnCopyValues.Click += OnCopyValuesClick;
            actions.Controls.Add(_btnCopyValues);

            _btnQuickWrite = UiTheme.MakeButton("快捷写入", false, 92, 30);
            _btnQuickWrite.Font = UiTheme.FontSmall;
            _btnQuickWrite.Margin = new Padding(8, 0, 0, 0);
            _btnQuickWrite.Click += OnQuickWriteClick;
            actions.Controls.Add(_btnQuickWrite);

            Panel body = new Panel();
            body.Dock = DockStyle.Fill;
            body.BackColor = Color.White;
            body.Padding = new Padding(14, 0, 14, 12);
            card.Controls.Add(body);
            body.BringToFront();

            Panel toolbar = new Panel();
            toolbar.Dock = DockStyle.Top;
            toolbar.Height = 34;
            toolbar.BackColor = Color.White;
            body.Controls.Add(toolbar);

            Label viewCaption = UiTheme.MakeLabel("数据宽度", UiTheme.FontSmall, UiTheme.TextMuted);
            viewCaption.Location = new Point(0, 9);
            toolbar.Controls.Add(viewCaption);

            _cboViewMode = UiTheme.MakeCombo(150);
            _cboViewMode.Items.AddRange(new object[] { "16 位寄存器", "32 位", "64 位" });
            _cboViewMode.SelectedIndex = 0;
            _cboViewMode.Location = new Point(74, 4);
            _cboViewMode.SelectedIndexChanged += delegate { OnViewModeChanged(); };
            toolbar.Controls.Add(_cboViewMode);

            Label orderCaption = UiTheme.MakeLabel("字序", UiTheme.FontSmall, UiTheme.TextMuted);
            orderCaption.Location = new Point(238, 9);
            toolbar.Controls.Add(orderCaption);

            _cboFloatOrder = UiTheme.MakeCombo(176);
            _cboFloatOrder.Items.AddRange(WordOrders.GetLabels(4));
            _cboFloatOrder.SelectedIndex = 0;
            _cboFloatOrder.Location = new Point(272, 4);
            _cboFloatOrder.SelectedIndexChanged += delegate { RefreshValues(); };
            toolbar.Controls.Add(_cboFloatOrder);

            _lblViewHint = UiTheme.MakeLabel("16 位视图下字序不影响整数显示", UiTheme.FontSmall, UiTheme.TextFaint);
            _lblViewHint.Location = new Point(460, 9);
            toolbar.Controls.Add(_lblViewHint);

            // 语言不同标签宽度不同；缩放在窗口显示后才完成，因此在显示/尺寸变化时按实际宽度重排
            EventHandler relayout = delegate
            {
                int x = viewCaption.Right + 8;
                _cboViewMode.Left = x;
                x = _cboViewMode.Right + 18;
                orderCaption.Left = x;
                _cboFloatOrder.Left = orderCaption.Right + 6;
                _lblViewHint.Left = _cboFloatOrder.Right + 12;
            };
            toolbar.Resize += relayout;
            Shown += delegate { relayout(toolbar, EventArgs.Empty); };

            _gridValues = new DataGridView();
            _gridValues.Dock = DockStyle.Fill;
            UiTheme.StyleGrid(_gridValues, true);
            _gridValues.CellDoubleClick += OnValuesGridDoubleClick;
            _gridValues.CellMouseDown += OnValuesCellMouseDown;

            ContextMenuStrip valuesMenu = new ContextMenuStrip();
            valuesMenu.Font = UiTheme.FontBase;
            valuesMenu.ShowImageMargin = false;
            ToolStripMenuItem writeItem = new ToolStripMenuItem("写入该地址…");
            writeItem.Click += OnWriteSelectedValue;
            ToolStripMenuItem copyItem = new ToolStripMenuItem("复制该行");
            copyItem.Click += OnCopySelectedRow;
            valuesMenu.Items.Add(writeItem);
            valuesMenu.Items.Add(copyItem);
            _gridValues.ContextMenuStrip = valuesMenu;

            body.Controls.Add(_gridValues);

            return card;
        }

        private Control BuildTabsCard()
        {
            Panel card = UiTheme.MakeCard();
            card.Dock = DockStyle.Fill;
            Panel body = new Panel();
            body.Dock = DockStyle.Fill;
            body.Padding = new Padding(12, 8, 12, 10);
            body.BackColor = Color.White;
            card.Controls.Add(body);

            _tabs = new TabControl();
            _tabs.Dock = DockStyle.Fill;
            _tabs.Font = UiTheme.FontBase;
            _tabs.DrawMode = TabDrawMode.OwnerDrawFixed;
            _tabs.ItemSize = new Size(120, 32);
            _tabs.SizeMode = TabSizeMode.Fixed;
            _tabs.Padding = new Point(12, 4);
            _tabs.DrawItem += OnDrawTab;
            body.Controls.Add(_tabs);

            TabPage writePage = new TabPage("写入测试");
            writePage.BackColor = Color.White;
            writePage.Padding = new Padding(4);
            _tabs.TabPages.Add(writePage);
            BuildWritePage(writePage);

            TabPage rawPage = new TabPage("原始报文");
            rawPage.BackColor = Color.White;
            rawPage.Padding = new Padding(4);
            _tabs.TabPages.Add(rawPage);
            BuildRawPage(rawPage);

            TabPage logPage = new TabPage("报文日志");
            logPage.BackColor = Color.White;
            logPage.Padding = new Padding(4);
            _tabs.TabPages.Add(logPage);
            BuildLogPage(logPage);

            return card;
        }

        private void BuildWritePage(TabPage page)
        {
            _cboWriteType = UiTheme.MakeCombo(174);
            _cboWriteType.Items.AddRange(new object[]
            {
                "单寄存器 (06)",
                "多寄存器 (10)",
                "单线圈 (05)",
                "多线圈 (0F)",
                "浮点32·2寄存器 (10)"
            });
            _cboWriteType.SelectedIndex = 0;
            _cboWriteType.SelectedIndexChanged += OnWriteTypeChanged;

            _numWriteUnit = UiTheme.MakeNumeric(1, 1, 247, 64);
            _txtWriteAddress = UiTheme.StyleTextBox(null, "40001", 96);
            _txtWriteValue = UiTheme.StyleTextBox(null, "", 200);

            AddWriteField(page, "站号", _numWriteUnit, 8, 8);
            AddWriteField(page, "写入类型", _cboWriteType, 96, 8);
            AddWriteField(page, "地址", _txtWriteAddress, 296, 8);
            AddWriteField(page, "写入值（多值用空格分隔，支持 0x 十六进制）", _txtWriteValue, 8, 74);

            _btnWrite = UiTheme.MakeButton("执行写入", true, 108, 34);
            _btnWrite.Location = new Point(230, 100);
            _btnWrite.Click += OnWriteClick;
            page.Controls.Add(_btnWrite);

            _lblWriteResult = UiTheme.MakeLabel("", UiTheme.FontSmall, UiTheme.TextMuted);
            _lblWriteResult.AutoSize = false;
            _lblWriteResult.Location = new Point(360, 92);
            _lblWriteResult.Size = new Size(340, 50);
            page.Controls.Add(_lblWriteResult);

            Label hint = UiTheme.MakeLabel(
                "地址写法：40001 / 30001 / 00001 / 10001，也可用 0x10 或 &16 表示 0 基偏移。\r\n浮点写入按 ABCD 顺序，输入十进制小数，如 3.14159。",
                UiTheme.FontSmall, UiTheme.TextMuted);
            hint.AutoSize = false;
            hint.Location = new Point(8, 146);
            hint.Size = new Size(620, 40);
            page.Controls.Add(hint);
        }

        private void AddWriteField(TabPage page, string caption, Control control, int left, int top)
        {
            Label label = UiTheme.MakeLabel(caption, UiTheme.FontSmall, UiTheme.TextMuted);
            label.Location = new Point(left, top);
            page.Controls.Add(label);
            control.Location = new Point(left, top + 20);
            page.Controls.Add(control);
        }

        private void BuildLogPage(TabPage page)
        {
            Panel toolbar = new Panel();
            toolbar.Dock = DockStyle.Top;
            toolbar.Height = 38;
            toolbar.BackColor = Color.White;
            page.Controls.Add(toolbar);

            _chkAutoScroll = new CheckBox();
            _chkAutoScroll.Text = "自动滚动";
            _chkAutoScroll.Checked = true;
            _chkAutoScroll.AutoSize = true;
            _chkAutoScroll.ForeColor = UiTheme.TextNormal;
            _chkAutoScroll.Font = UiTheme.FontSmall;
            _chkAutoScroll.Location = new Point(4, 10);
            toolbar.Controls.Add(_chkAutoScroll);

            _chkRecord = new CheckBox();
            _chkRecord.Text = "记录到 CSV";
            _chkRecord.AutoSize = true;
            _chkRecord.ForeColor = UiTheme.TextNormal;
            _chkRecord.Font = UiTheme.FontSmall;
            _chkRecord.Location = new Point(104, 10);
            _chkRecord.CheckedChanged += OnRecordChanged;
            toolbar.Controls.Add(_chkRecord);

            _btnClearLog = UiTheme.MakeButton("清空", false, 60, 26);
            _btnClearLog.Font = UiTheme.FontSmall;
            _btnClearLog.Location = new Point(224, 6);
            _btnClearLog.Click += delegate { _rtbLog.Clear(); };
            toolbar.Controls.Add(_btnClearLog);

            _btnSaveLog = UiTheme.MakeButton("导出日志", false, 84, 26);
            _btnSaveLog.Font = UiTheme.FontSmall;
            _btnSaveLog.Location = new Point(292, 6);
            _btnSaveLog.Click += OnSaveLogClick;
            toolbar.Controls.Add(_btnSaveLog);

            _rtbLog = new RichTextBox();
            _rtbLog.Dock = DockStyle.Fill;
            _rtbLog.BorderStyle = BorderStyle.None;
            _rtbLog.BackColor = Color.FromArgb(15, 23, 42);
            _rtbLog.ForeColor = Color.FromArgb(203, 213, 225);
            _rtbLog.Font = new Font("Consolas", 9F);
            _rtbLog.ReadOnly = true;
            _rtbLog.WordWrap = false;
            _rtbLog.DetectUrls = false;
            page.Controls.Add(_rtbLog);
            _rtbLog.BringToFront();
        }

        private void BuildRawPage(TabPage page)
        {
            Panel top = new Panel();
            top.Dock = DockStyle.Top;
            top.Height = 82;
            top.BackColor = Color.White;
            page.Controls.Add(top);

            Label inputCaption = UiTheme.MakeLabel("发送报文（十六进制，可含空格，例如：01 03 00 00 00 02）",
                UiTheme.FontSmall, UiTheme.TextMuted);
            inputCaption.Location = new Point(6, 2);
            top.Controls.Add(inputCaption);

            _txtRawInput = new TextBox();
            _txtRawInput.Multiline = true;
            _txtRawInput.ScrollBars = ScrollBars.Vertical;
            _txtRawInput.Font = new Font("Consolas", 9F);
            _txtRawInput.AccessibleName = "原始报文输入";
            _txtRawInput.Location = new Point(6, 18);
            _txtRawInput.Size = new Size(620, 28);
            _txtRawInput.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            top.Controls.Add(_txtRawInput);

            _chkRawCrc = new CheckBox();
            _chkRawCrc.Text = "RTU 模式自动追加 CRC16（低位在前）";
            _chkRawCrc.AutoSize = true;
            _chkRawCrc.Checked = true;
            _chkRawCrc.ForeColor = UiTheme.TextNormal;
            _chkRawCrc.Font = UiTheme.FontSmall;
            _chkRawCrc.Location = new Point(6, 52);
            top.Controls.Add(_chkRawCrc);

            _btnRawSend = UiTheme.MakeButton("发送报文", true, 100, 28);
            _btnRawSend.Font = UiTheme.FontSmall;
            _btnRawSend.Location = new Point(600, 46);
            _btnRawSend.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnRawSend.Click += OnRawSendClick;
            top.Controls.Add(_btnRawSend);

            _lblRawStatus = UiTheme.MakeLabel("", UiTheme.FontSmall, UiTheme.TextMuted);
            _lblRawStatus.AutoSize = false;
            _lblRawStatus.Location = new Point(304, 54);
            _lblRawStatus.Size = new Size(280, 18);
            _lblRawStatus.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            top.Controls.Add(_lblRawStatus);

            Label responseCaption = UiTheme.MakeLabel("响应报文（原始字节，不校验帧结构）",
                UiTheme.FontSmall, UiTheme.TextMuted);
            responseCaption.Location = new Point(6, 86);
            responseCaption.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            page.Controls.Add(responseCaption);

            _txtRawOutput = new TextBox();
            _txtRawOutput.Multiline = true;
            _txtRawOutput.ReadOnly = true;
            _txtRawOutput.ScrollBars = ScrollBars.Both;
            _txtRawOutput.WordWrap = false;
            _txtRawOutput.Font = new Font("Consolas", 9F);
            _txtRawOutput.AccessibleName = "原始报文响应";
            _txtRawOutput.BackColor = Color.FromArgb(248, 250, 252);
            _txtRawOutput.Location = new Point(6, 104);
            _txtRawOutput.Size = new Size(620, 42);
            _txtRawOutput.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            page.Controls.Add(_txtRawOutput);

            page.Resize += delegate
            {
                int width = page.ClientSize.Width;
                int height = page.ClientSize.Height;
                if (width < 160) return;
                _txtRawInput.Width = Math.Max(120, width - 18);
                _btnRawSend.Left = Math.Max(6, width - _btnRawSend.Width - 14);
                _txtRawOutput.Width = Math.Max(120, width - 18);
                _txtRawOutput.Height = Math.Max(20, height - 110);
            };
        }

        private StatusStrip BuildStatusStrip()
        {
            _statusStrip = new StatusStrip();
            _statusStrip.SizingGrip = false;
            _statusStrip.BackColor = Color.White;
            _statusStrip.ForeColor = UiTheme.TextMuted;
            _statusStrip.Font = UiTheme.FontSmall;
            _statusStrip.Padding = new Padding(12, 2, 12, 2);

            ToolStripStatusLabel state = new ToolStripStatusLabel();
            state.Text = "就绪";
            state.ForeColor = UiTheme.TextMuted;
            _statusStrip.Items.Add(state);
            _lblState = state;

            ToolStripStatusLabel spring = new ToolStripStatusLabel();
            spring.Spring = true;
            _statusStrip.Items.Add(spring);

            _lblStats = new ToolStripStatusLabel();
            _lblStats.Text = "请求 0 · 错误 0 · 成功率 --";
            _lblStats.ForeColor = UiTheme.TextMuted;
            _statusStrip.Items.Add(_lblStats);

            return _statusStrip;
        }

        private void OnDrawTab(object sender, DrawItemEventArgs e)
        {
            TabControl tabs = (TabControl)sender;
            if (e.Index < 0 || e.Index >= tabs.TabPages.Count) return;

            Rectangle bounds = e.Bounds;
            bool selected = tabs.SelectedIndex == e.Index;

            using (SolidBrush background = new SolidBrush(selected ? Color.White : Color.FromArgb(248, 250, 252)))
                e.Graphics.FillRectangle(background, bounds);

            using (Pen border = new Pen(UiTheme.Border))
                e.Graphics.DrawLine(border, bounds.Left, bounds.Bottom - 1, bounds.Right, bounds.Bottom - 1);

            if (selected)
            {
                using (SolidBrush accent = new SolidBrush(UiTheme.Accent))
                    e.Graphics.FillRectangle(accent, bounds.Left + 18, bounds.Bottom - 3, bounds.Width - 36, 3);
            }

            TextRenderer.DrawText(e.Graphics, tabs.TabPages[e.Index].Text,
                selected ? UiTheme.FontBold : UiTheme.FontBase, bounds,
                selected ? UiTheme.Accent : UiTheme.TextMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }
}
