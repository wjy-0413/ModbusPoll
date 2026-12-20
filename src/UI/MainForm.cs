using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Ports;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ModbusPoll
{
    public sealed partial class MainForm : Form
    {
        private readonly bool _demoMode;
        private readonly ModbusMaster _master;
        private readonly List<PollBlock> _blocks;
        private readonly object _blocksLock;
        private readonly Queue<Action> _commands;
        private readonly object _commandLock;
        private readonly StringBuilder _logBuffer;
        private readonly object _logLock;

        private Thread _pumpThread;
        private volatile bool _running;
        private volatile bool _paused;
        private PollBlock _selectedBlock;
        private string _lastError;
        private bool _blocksDirty;
        private bool _valuesDirty;
        private bool _refreshingGrid;
        private bool _connecting;
        private System.Windows.Forms.Timer _uiTimer;
        private long _successCount;
        private long _errorCount;
        private StreamWriter _csvWriter;
        private string _csvPath;
        private AppConfig _config;
        private float _uiScale = 1F;
        private ushort _rawTransactionId;
        private string _valuesLayoutKey;
        private string _configPath;

        private ToolStripStatusLabel _lblState;

        public MainForm(bool demoMode, string configPath, string language)
        {
            _demoMode = demoMode;
            _configPath = string.IsNullOrEmpty(configPath)
                ? Path.Combine(BaseDirectory, "config.xml")
                : configPath;
            _master = new ModbusMaster();
            _blocks = new List<PollBlock>();
            _blocksLock = new object();
            _commands = new Queue<Action>();
            _commandLock = new object();
            _logBuffer = new StringBuilder();
            _logLock = new object();

            AppConfig config = null;
            if (!_demoMode) config = AppConfig.Load(ConfigPath);
            if (config == null)
            {
                config = new AppConfig();
                config.TcpHost = "127.0.0.1";
                config.TcpPort = _demoMode ? 15020 : 502;
                config.TimeoutMs = 1000;
            }
            if (string.IsNullOrEmpty(language)) language = config.Language;
            I18n.SetLanguage(language);

            BuildUi();
            I18n.ApplyTo(this);
            _master.FrameLogged += OnFrameLogged;

            if (_demoMode)
            {
                _config = config;
                Text = I18n.T("Modbus Poll · 主站调试工具 · 演示模式");
                PrepareDemo();
            }
            else
            {
                _config = config;
                ApplyConfig(config);
            }

            _uiTimer = new System.Windows.Forms.Timer();
            _uiTimer.Interval = 120;
            _uiTimer.Tick += OnUiTick;
            _uiTimer.Start();

            _running = true;
            _pumpThread = new Thread(PumpLoop);
            _pumpThread.IsBackground = true;
            _pumpThread.Name = "ModbusPump";
            _pumpThread.Start();

            Shown += OnFormShown;
            FormClosing += OnFormClosing;
            KeyPreview = true;
            KeyDown += OnFormKeyDown;
        }

        // ------------------------------------------------------------------ 启动与配置

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyGridMetrics();
        }

        protected override void OnDpiChanged(DpiChangedEventArgs e)
        {
            base.OnDpiChanged(e);
            ApplyGridMetrics();
        }

        private static string BaseDirectory
        {
            get { return Path.GetDirectoryName(Application.ExecutablePath); }
        }

        private string ConfigPath
        {
            get { return _configPath; }
        }

        private void LoadConfiguration()
        {
            AppConfig config = AppConfig.Load(ConfigPath);
            if (config == null)
            {
                config = new AppConfig();
                config.TcpHost = "127.0.0.1";
                config.TcpPort = _demoMode ? 15020 : 502;
                config.TimeoutMs = 1000;
            }
            ApplyConfig(config);
        }

        private void ApplyConfig(AppConfig config)
        {
            _config = config;
            int modeIndex = 0;
            if (string.Equals(config.Mode, "RTU", StringComparison.OrdinalIgnoreCase)) modeIndex = 1;
            else if (string.Equals(config.Mode, "ASCII", StringComparison.OrdinalIgnoreCase)) modeIndex = 2;
            else if (string.Equals(config.Mode, "UDP", StringComparison.OrdinalIgnoreCase)) modeIndex = 3;
            _cboMode.SelectedIndex = modeIndex;
            _txtHost.Text = config.TcpHost;
            _numPort.Value = Math.Min(Math.Max(config.TcpPort, 1), 65535);
            _numTimeout.Value = Math.Min(Math.Max(config.TimeoutMs, 100), 60000);

            if (!string.IsNullOrEmpty(config.SerialPortName))
            {
                if (!_cboSerial.Items.Contains(config.SerialPortName))
                    _cboSerial.Items.Add(config.SerialPortName);
                _cboSerial.SelectedItem = config.SerialPortName;
            }
            if (!_cboBaud.Items.Contains(config.BaudRate)) _cboBaud.Items.Add(config.BaudRate);
            _cboBaud.SelectedItem = config.BaudRate;
            if (!_cboDataBits.Items.Contains(config.DataBits)) _cboDataBits.Items.Add(config.DataBits);
            _cboDataBits.SelectedItem = config.DataBits;

            int parityIndex = 0;
            if (string.Equals(config.Parity, "Even", StringComparison.OrdinalIgnoreCase)) parityIndex = 1;
            else if (string.Equals(config.Parity, "Odd", StringComparison.OrdinalIgnoreCase)) parityIndex = 2;
            else if (string.Equals(config.Parity, "Mark", StringComparison.OrdinalIgnoreCase)) parityIndex = 3;
            else if (string.Equals(config.Parity, "Space", StringComparison.OrdinalIgnoreCase)) parityIndex = 4;
            _cboParity.SelectedIndex = parityIndex;

            int stopIndex = 0;
            if (string.Equals(config.StopBits, "OnePointFive", StringComparison.OrdinalIgnoreCase)) stopIndex = 1;
            else if (string.Equals(config.StopBits, "Two", StringComparison.OrdinalIgnoreCase)) stopIndex = 2;
            _cboStopBits.SelectedIndex = stopIndex;

            lock (_blocksLock)
            {
                _blocks.Clear();
                if (config.Blocks != null)
                    _blocks.AddRange(config.Blocks);
            }
            _selectedBlock = null;
            _blocksDirty = true;
            _valuesDirty = true;
        }

        private void PrepareDemo()
        {
            lock (_blocksLock)
            {
                if (_blocks.Count > 0) return;
                _blocks.Add(new PollBlock
                {
                    Name = I18n.T("保持寄存器"),
                    UnitId = 1,
                    Function = BlockFunction.HoldingRegisters,
                    StartAddress = 0,
                    Quantity = 8,
                    PeriodMs = 500,
                    Enabled = true,
                    NextDue = DateTime.Now
                });
                _blocks.Add(new PollBlock
                {
                    Name = I18n.T("输出线圈状态"),
                    UnitId = 1,
                    Function = BlockFunction.Coils,
                    StartAddress = 0,
                    Quantity = 8,
                    PeriodMs = 1000,
                    Enabled = true,
                    NextDue = DateTime.Now
                });
                _blocks.Add(new PollBlock
                {
                    Name = I18n.T("输入寄存器"),
                    UnitId = 1,
                    Function = BlockFunction.InputRegisters,
                    StartAddress = 0,
                    Quantity = 4,
                    PeriodMs = 1000,
                    Enabled = true,
                    NextDue = DateTime.Now
                });
                _blocks.Add(new PollBlock
                {
                    Name = I18n.T("离散输入"),
                    UnitId = 1,
                    Function = BlockFunction.DiscreteInputs,
                    StartAddress = 0,
                    Quantity = 8,
                    PeriodMs = 1000,
                    Enabled = true,
                    NextDue = DateTime.Now
                });
            }
            _blocksDirty = true;
        }

        private void OnFormShown(object sender, EventArgs e)
        {
            // 小屏幕（如 1366×768）上自动收窄窗口，避免超出工作区
            Rectangle work = Screen.FromControl(this).WorkingArea;
            int width = Math.Min(ClientSize.Width, work.Width - 40);
            int height = Math.Min(ClientSize.Height, work.Height - 80);
            if (width != ClientSize.Width || height != ClientSize.Height)
                ClientSize = new Size(width, height);

            if (_demoMode)
            {
                _cboMode.SelectedIndex = 0;
                _txtHost.Text = "127.0.0.1";
                _numPort.Value = 15020;
                _numTimeout.Value = 800;
                BeginConnect();
                RefreshBlocksGrid();
                if (_gridBlocks.Rows.Count > 0)
                {
                    _gridBlocks.ClearSelection();
                    _gridBlocks.CurrentCell = _gridBlocks.Rows[0].Cells[1];
                }
            }
        }

        private void SaveConfiguration()
        {
            if (_demoMode) return;
            try
            {
                AppConfig config = new AppConfig();
                config.Mode = TransportModeName(_cboMode.SelectedIndex);
                config.TcpHost = _txtHost.Text.Trim();
                config.TcpPort = (int)_numPort.Value;
                config.SerialPortName = Convert.ToString(_cboSerial.SelectedItem);
                config.BaudRate = Convert.ToInt32(_cboBaud.SelectedItem);
                config.DataBits = Convert.ToInt32(_cboDataBits.SelectedItem);
                config.Parity = ParityText();
                config.StopBits = StopBitsText();
                config.TimeoutMs = (int)_numTimeout.Value;
                config.CloseOnError = false;
                config.Language = I18n.Language;
                lock (_blocksLock)
                {
                    foreach (PollBlock block in _blocks)
                        config.Blocks.Add(block.Clone());
                }
                config.Save(ConfigPath);
                _config = config;
            }
            catch (Exception ex)
            {
                SetLastError("保存配置失败：" + ex.Message);
            }
        }

        // ------------------------------------------------------------------ 轮询线程

        private void PumpLoop()
        {
            while (_running)
            {
                Action command = null;
                lock (_commandLock)
                {
                    if (_commands.Count > 0) command = _commands.Dequeue();
                }

                if (command != null)
                {
                    try
                    {
                        command();
                    }
                    catch (Exception ex)
                    {
                        string message = ex.Message;
                        Post(delegate { SetLastError(message); });
                    }
                    continue;
                }

                if (!_paused && _master.IsOpen)
                {
                    PollBlock block = TakeDueBlock();
                    if (block != null)
                    {
                        PollBlockOnce(block);
                        continue;
                    }
                }

                Thread.Sleep(10);
            }
        }

        private PollBlock TakeDueBlock()
        {
            DateTime now = DateTime.Now;
            PollBlock chosen = null;
            lock (_blocksLock)
            {
                foreach (PollBlock block in _blocks)
                {
                    if (!block.Enabled) continue;
                    if (block.NextDue > now) continue;
                    if (chosen == null || block.NextDue < chosen.NextDue)
                        chosen = block;
                }
            }
            return chosen;
        }

        private void PollBlockOnce(PollBlock block)
        {
            bool hadError = block.LastError != null;
            string error = null;
            try
            {
                if (block.IsRegisterBlock)
                {
                    ushort[] values = block.Function == BlockFunction.HoldingRegisters
                        ? _master.ReadHoldingRegisters(block.UnitId, block.StartAddress, block.Quantity)
                        : _master.ReadInputRegisters(block.UnitId, block.StartAddress, block.Quantity);
                    block.LastRegisters = values;
                    block.LastBits = null;
                }
                else
                {
                    bool[] bits = block.Function == BlockFunction.Coils
                        ? _master.ReadCoils(block.UnitId, block.StartAddress, block.Quantity)
                        : _master.ReadDiscreteInputs(block.UnitId, block.StartAddress, block.Quantity);
                    block.LastBits = bits;
                    block.LastRegisters = null;
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }

            block.LastPoll = DateTime.Now;
            block.NextDue = DateTime.Now.AddMilliseconds(Math.Max(50, block.PeriodMs));

            if (error == null)
            {
                Interlocked.Increment(ref _successCount);
                if (hadError)
                {
                    block.LastError = null;
                    _blocksDirty = true;
                }
            }
            else
            {
                Interlocked.Increment(ref _errorCount);
                block.LastError = error;
                _lastError = error;
                _blocksDirty = true;
                if (!_master.IsOpen)
                {
                    Post(OnConnectionLost);
                }
            }

            PollBlock selected = _selectedBlock;
            if (selected == block)
                _valuesDirty = true;
        }

        private void EnqueueComm(Action action)
        {
            lock (_commandLock)
            {
                _commands.Enqueue(action);
            }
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

        // ------------------------------------------------------------------ 连接

        private void OnConnectClick(object sender, EventArgs e)
        {
            if (_master.IsOpen)
            {
                _btnConnect.Enabled = false;
                EnqueueComm(delegate
                {
                    _master.Close();
                    Post(delegate
                    {
                        UpdateConnectionUi(false);
                        SetStatus("已断开连接");
                    });
                });
                return;
            }
            BeginConnect();
        }

        private void BeginConnect()
        {
            if (_connecting) return;
            _connecting = true;
            _btnConnect.Enabled = false;
            _btnConnect.Text = "连接中…";
            SetLastError("");

            ConnectionSettings settings = ReadConnectionSettings();
            SaveConfiguration();

            EnqueueComm(delegate
            {
                try
                {
                    switch (settings.Mode)
                    {
                        case TransportMode.Udp:
                            _master.ConnectUdp(settings.Host, settings.Port, settings.TimeoutMs);
                            break;
                        case TransportMode.Ascii:
                            _master.ConnectAscii(settings.SerialPort, settings.BaudRate, settings.Parity,
                                settings.DataBits, settings.StopBits, settings.TimeoutMs);
                            break;
                        case TransportMode.Rtu:
                            _master.ConnectRtu(settings.SerialPort, settings.BaudRate, settings.Parity,
                                settings.DataBits, settings.StopBits, settings.TimeoutMs);
                            break;
                        default:
                            _master.ConnectTcp(settings.Host, settings.Port, settings.TimeoutMs);
                            break;
                    }

                    lock (_blocksLock)
                    {
                        foreach (PollBlock block in _blocks)
                            block.NextDue = DateTime.Now;
                    }
                    Post(delegate
                    {
                        _connecting = false;
                        UpdateConnectionUi(true);
                        SetStatus("已连接 " + _master.EndpointDescription);
                    });
                }
                catch (Exception ex)
                {
                    string message = ex.Message;
                    Post(delegate
                    {
                        _connecting = false;
                        UpdateConnectionUi(false);
                        SetLastError(message);
                        SetStatus("连接失败");
                    });
                }
            });
        }

        private void OnConnectionLost()
        {
            UpdateConnectionUi(false);
            SetStatus("通信中断，连接已关闭");
        }

        private void UpdateConnectionUi(bool connected)
        {
            _btnConnect.Enabled = true;
            _btnConnect.Text = I18n.T(connected ? "断开" : "连接");
            if (connected)
            {
                _lblConnStatus.Text = I18n.T("● 已连接");
                _lblConnStatus.ForeColor = UiTheme.Success;
                if (_lblState != null) _lblState.Text = I18n.T("已连接 · ") + _master.EndpointDescription;
            }
            else
            {
                _lblConnStatus.Text = I18n.T("● 未连接");
                _lblConnStatus.ForeColor = UiTheme.TextMuted;
                if (_lblState != null) _lblState.Text = I18n.T("未连接 · 就绪");
            }
        }

        private sealed class ConnectionSettings
        {
            public TransportMode Mode;
            public string Host;
            public int Port;
            public string SerialPort;
            public int BaudRate;
            public Parity Parity;
            public int DataBits;
            public StopBits StopBits;
            public int TimeoutMs;
        }

        private ConnectionSettings ReadConnectionSettings()
        {
            ConnectionSettings settings = new ConnectionSettings();
            switch (_cboMode.SelectedIndex)
            {
                case 1: settings.Mode = TransportMode.Rtu; break;
                case 2: settings.Mode = TransportMode.Ascii; break;
                case 3: settings.Mode = TransportMode.Udp; break;
                default: settings.Mode = TransportMode.Tcp; break;
            }
            settings.Host = _txtHost.Text.Trim();
            settings.Port = (int)_numPort.Value;
            settings.SerialPort = Convert.ToString(_cboSerial.SelectedItem);
            settings.BaudRate = Convert.ToInt32(_cboBaud.SelectedItem);
            settings.DataBits = Convert.ToInt32(_cboDataBits.SelectedItem);
            settings.Parity = SelectedParity();
            settings.StopBits = SelectedStopBits();
            settings.TimeoutMs = (int)_numTimeout.Value;
            return settings;
        }

        private Parity SelectedParity()
        {
            switch (_cboParity.SelectedIndex)
            {
                case 1: return Parity.Even;
                case 2: return Parity.Odd;
                case 3: return Parity.Mark;
                case 4: return Parity.Space;
                default: return Parity.None;
            }
        }

        private StopBits SelectedStopBits()
        {
            switch (_cboStopBits.SelectedIndex)
            {
                case 1: return StopBits.OnePointFive;
                case 2: return StopBits.Two;
                default: return StopBits.One;
            }
        }

        private string ParityText()
        {
            return SelectedParity().ToString();
        }

        private string StopBitsText()
        {
            return SelectedStopBits().ToString();
        }

        private void OnModeChanged(object sender, EventArgs e)
        {
            bool tcp = _cboMode.SelectedIndex == 0 || _cboMode.SelectedIndex == 3;
            if (_pnlTcp != null) _pnlTcp.Visible = tcp;
            if (_pnlRtu != null) _pnlRtu.Visible = !tcp;
        }

        private static string TransportModeName(int modeIndex)
        {
            switch (modeIndex)
            {
                case 1: return "RTU";
                case 2: return "ASCII";
                case 3: return "UDP";
                default: return "TCP";
            }
        }

        // ------------------------------------------------------------------ 轮询块管理

        private void OnAddBlockClick(object sender, EventArgs e)
        {
            using (BlockDialog dialog = new BlockDialog(null))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                int index;
                lock (_blocksLock)
                {
                    index = _blocks.IndexOf(_selectedBlock);
                    if (index < 0) index = _blocks.Count - 1;
                    _blocks.Insert(index + 1, dialog.Result);
                }
                _selectedBlock = dialog.Result;
                _blocksDirty = true;
                _valuesDirty = true;
                SaveConfiguration();
            }
        }

        private void OnEditBlockClick(object sender, EventArgs e)
        {
            PollBlock current = _selectedBlock;
            if (current == null) return;
            using (BlockDialog dialog = new BlockDialog(current))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                PollBlock edited = dialog.Result;
                lock (_blocksLock)
                {
                    int index = _blocks.IndexOf(current);
                    if (index < 0) return;
                    edited.LastPoll = current.LastPoll;
                    edited.LastError = current.LastError;
                    edited.LastRegisters = current.LastRegisters;
                    edited.LastBits = current.LastBits;
                    edited.NextDue = DateTime.Now;
                    _blocks[index] = edited;
                }
                _selectedBlock = edited;
                _blocksDirty = true;
                _valuesDirty = true;
                SaveConfiguration();
            }
        }

        private void OnDeleteBlockClick(object sender, EventArgs e)
        {
            PollBlock current = _selectedBlock;
            if (current == null) return;
            if (MessageBox.Show(this, "确定删除轮询块「" + current.Name + "」？", "删除确认",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            lock (_blocksLock)
            {
                _blocks.Remove(current);
            }
            _selectedBlock = null;
            _blocksDirty = true;
            _valuesDirty = true;
            SaveConfiguration();
        }

        private void OnCopyBlockClick(object sender, EventArgs e)
        {
            PollBlock current = _selectedBlock;
            if (current == null) return;
            PollBlock copy = current.Clone();
            copy.Name = current.Name + " 副本";
            lock (_blocksLock)
            {
                int index = _blocks.IndexOf(current);
                if (index < 0) index = _blocks.Count - 1;
                _blocks.Insert(index + 1, copy);
            }
            _selectedBlock = copy;
            _blocksDirty = true;
            _valuesDirty = true;
            SaveConfiguration();
        }

        private void OnMoveUpClick(object sender, EventArgs e)
        {
            MoveSelected(-1);
        }

        private void OnMoveDownClick(object sender, EventArgs e)
        {
            MoveSelected(1);
        }

        private void MoveSelected(int delta)
        {
            PollBlock current = _selectedBlock;
            if (current == null) return;
            lock (_blocksLock)
            {
                int index = _blocks.IndexOf(current);
                int target = index + delta;
                if (index < 0 || target < 0 || target >= _blocks.Count) return;
                _blocks.RemoveAt(index);
                _blocks.Insert(target, current);
            }
            _blocksDirty = true;
            SaveConfiguration();
        }

        private void OnBlockGridDoubleClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0) return;
            OnEditBlockClick(sender, EventArgs.Empty);
        }

        private void OnBlockGridCellMouseDown(object sender, DataGridViewCellMouseEventArgs e)
        {
            if (e.RowIndex >= 0 && e.Button == MouseButtons.Right)
            {
                _gridBlocks.CurrentCell = _gridBlocks.Rows[e.RowIndex].Cells[1];
            }
        }

        private void OnBlockGridDirtyState(object sender, EventArgs e)
        {
            if (_gridBlocks.IsCurrentCellDirty)
                _gridBlocks.CommitEdit(DataGridViewDataErrorContexts.Commit);
        }

        private void OnBlockGridCellValueChanged(object sender, DataGridViewCellEventArgs e)
        {
            if (_refreshingGrid || e.RowIndex < 0 || e.ColumnIndex != 0) return;
            DataGridViewRow row = _gridBlocks.Rows[e.RowIndex];
            PollBlock block = row.Tag as PollBlock;
            if (block == null) return;
            object value = row.Cells[0].Value;
            block.Enabled = value is bool && (bool)value;
            block.NextDue = DateTime.Now;
            SaveConfiguration();
        }

        private void OnBlockSelectionChanged(object sender, EventArgs e)
        {
            if (_refreshingGrid) return;
            PollBlock block = null;
            if (_gridBlocks.CurrentRow != null)
                block = _gridBlocks.CurrentRow.Tag as PollBlock;
            _selectedBlock = block;
            _valuesDirty = true;
            UpdateSelectedLabel();
        }

        private void UpdateSelectedLabel()
        {
            PollBlock block = _selectedBlock;
            if (block == null)
            {
                _lblSelected.Text = "未选择轮询块";
                return;
            }
            _lblSelected.Text = I18n.F("站 {0} · {1} · 起始 {2} · {3} 点 · {4} ms{5}",
                block.UnitId, I18n.T(AddressCodec.ShortFunctionLabel(block.Function)), block.AddressText,
                block.Quantity, block.PeriodMs, block.Enabled ? "" : I18n.T(" · 已停用"));
        }

        // ------------------------------------------------------------------ 刷新界面

        private void RefreshBlocksGrid()
        {
            _refreshingGrid = true;
            _gridBlocks.SuspendLayout();
            try
            {
                _gridBlocks.Rows.Clear();
                List<PollBlock> snapshot;
                lock (_blocksLock)
                {
                    snapshot = new List<PollBlock>(_blocks);
                }

                foreach (PollBlock block in snapshot)
                {
                    int index = _gridBlocks.Rows.Add(
                        block.Enabled,
                        block.Name,
                        block.UnitId.ToString(),
                        I18n.T(AddressCodec.ShortFunctionLabel(block.Function)),
                        block.AddressText,
                        block.Quantity.ToString(),
                        block.PeriodMs.ToString());
                    DataGridViewRow row = _gridBlocks.Rows[index];
                    row.Tag = block;
                    DataGridViewCell nameCell = row.Cells[1];
                    if (block.LastError != null)
                    {
                        nameCell.Style.ForeColor = UiTheme.Danger;
                        nameCell.ToolTipText = block.LastError;
                    }
                    else
                    {
                        nameCell.Style.ForeColor = UiTheme.TextStrong;
                        nameCell.ToolTipText = block.LastPoll == DateTime.MinValue
                            ? I18n.T("尚未读取")
                            : I18n.Dyn("最近刷新 ") + block.LastPoll.ToString("HH:mm:ss.fff");
                    }
                }

                if (_selectedBlock != null)
                {
                    int index = snapshot.IndexOf(_selectedBlock);
                    if (index >= 0 && index < _gridBlocks.Rows.Count)
                        _gridBlocks.CurrentCell = _gridBlocks.Rows[index].Cells[1];
                }
                if (_gridBlocks.CurrentRow == null && _gridBlocks.Rows.Count > 0)
                    _gridBlocks.CurrentCell = _gridBlocks.Rows[0].Cells[1];
            }
            finally
            {
                _refreshingGrid = false;
                _gridBlocks.ResumeLayout();
            }
            UpdateSelectedLabel();
        }

        private int ValueWordsPerRow
        {
            get
            {
                if (_selectedBlock == null || !_selectedBlock.IsRegisterBlock) return 1;
                switch (_cboViewMode == null ? 0 : _cboViewMode.SelectedIndex)
                {
                    case 1: return 2;
                    case 2: return 4;
                    default: return 1;
                }
            }
        }

        private void OnViewModeChanged()
        {
            int index = _cboViewMode == null ? 0 : _cboViewMode.SelectedIndex;
            int widthBytes = index == 1 ? 4 : (index == 2 ? 8 : 2);
            if (_cboFloatOrder != null)
            {
                _cboFloatOrder.Items.Clear();
                _cboFloatOrder.Items.AddRange(WordOrders.GetLabels(widthBytes));
                _cboFloatOrder.SelectedIndex = 0;
            }
            if (_lblViewHint != null)
            {
                _lblViewHint.Text = I18n.T(widthBytes <= 2
                    ? "16 位视图下字序不影响整数显示"
                    : "切换字序只影响 32/64 位解读");
            }
            RefreshValues();
        }

        private void RefreshValues()
        {
            PollBlock block = _selectedBlock;
            if (block == null)
            {
                _gridValues.Rows.Clear();
                _gridValues.Columns.Clear();
                _valuesLayoutKey = null;
                return;
            }

            bool registerBlock = block.IsRegisterBlock;
            int words = registerBlock ? ValueWordsPerRow : 1;
            string key = registerBlock ? "R" + words : "B";
            bool rebuilt = false;

            if (_valuesLayoutKey != key || _gridValues.Columns.Count == 0)
            {
                _gridValues.Rows.Clear();
                _gridValues.Columns.Clear();
                if (registerBlock)
                    BuildRegisterColumns(words * 16);
                else
                    BuildBitColumns();
                _valuesLayoutKey = key;
                rebuilt = true;
            }

            ushort[] registers = block.LastRegisters;
            bool[] bits = block.LastBits;
            int order = _cboFloatOrder == null ? 0 : Math.Max(0, _cboFloatOrder.SelectedIndex);
            int rowCount = registerBlock
                ? (block.Quantity + words - 1) / words
                : block.Quantity;

            _gridValues.SuspendLayout();
            try
            {
                if (_gridValues.Rows.Count != rowCount || rebuilt)
                {
                    _gridValues.Rows.Clear();
                    int columnCount = registerBlock ? (words == 4 ? 6 : 7) : 4;
                    for (int i = 0; i < rowCount; i++)
                        _gridValues.Rows.Add(new string[columnCount]);
                }

                if (registerBlock)
                    FillRegisterRows(block, registers, words, order, rowCount);
                else
                    FillBitRows(block, bits, rowCount);

                if (rebuilt)
                    ApplyGridMetrics(_gridValues, _uiScale);
            }
            finally
            {
                _gridValues.ResumeLayout();
            }
        }

        private void BuildRegisterColumns(int bits)
        {
            if (bits == 64)
            {
                AddValueColumn("偏移", 56);
                AddValueColumn("地址", 70);
                AddValueColumn("UINT64", 146);
                AddValueColumn("INT64", 138);
                AddValueColumn("十六进制", 150);
                AddValueColumn("FLOAT64", 120);
                _gridValues.Columns[5].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            }
            else if (bits == 32)
            {
                AddValueColumn("偏移", 58);
                AddValueColumn("地址", 74);
                AddValueColumn("UINT32", 100);
                AddValueColumn("INT32", 92);
                AddValueColumn("十六进制", 100);
                AddValueColumn("二进制", 124);
                AddValueColumn("FLOAT32", 92);
                _gridValues.Columns[6].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            }
            else
            {
                AddValueColumn("偏移", 58);
                AddValueColumn("地址", 80);
                AddValueColumn("UINT16", 92);
                AddValueColumn("INT16", 88);
                AddValueColumn("十六进制", 96);
                AddValueColumn("二进制", 150);
                AddValueColumn("FLOAT32", 110);
                _gridValues.Columns[6].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            }
        }

        private void BuildBitColumns()
        {
            AddValueColumn("偏移", 58);
            AddValueColumn("地址", 92);
            AddValueColumn("状态", 96);
            AddValueColumn("数值", 60);
            _gridValues.Columns[3].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
        }

        private void FillRegisterRows(PollBlock block, ushort[] registers, int words, int order, int rowCount)
        {
            for (int row = 0; row < rowCount; row++)
            {
                int baseIndex = row * words;
                int address = block.StartAddress + baseIndex;
                DataGridViewRow gridRow = _gridValues.Rows[row];
                gridRow.Cells[0].Value = "D" + address;
                gridRow.Cells[1].Value = AddressCodec.ToDisplayAddress(block.Function, (ushort)address);
                gridRow.Cells[0].Style.ForeColor = UiTheme.TextMuted;

                bool complete = registers != null && baseIndex + words <= registers.Length;
                if (!complete)
                {
                    for (int c = 2; c <= (words == 4 ? 5 : 6); c++) gridRow.Cells[c].Value = "";
                    continue;
                }

                if (words == 1)
                {
                    ushort value = registers[baseIndex];
                    gridRow.Cells[2].Value = value.ToString();
                    gridRow.Cells[3].Value = ((short)value).ToString();
                    gridRow.Cells[4].Value = "0x" + value.ToString("X4");
                    gridRow.Cells[5].Value = AddressCodec.FormatBinary(value);
                    gridRow.Cells[6].Value = (baseIndex + 1 < registers.Length)
                        ? WordOrders.FormatFloat32(value, registers[baseIndex + 1], order)
                        : "";
                }
                else if (words == 2)
                {
                    uint value = WordOrders.Decode32(registers[baseIndex], registers[baseIndex + 1], order);
                    gridRow.Cells[2].Value = value.ToString();
                    gridRow.Cells[3].Value = ((int)value).ToString();
                    gridRow.Cells[4].Value = "0x" + value.ToString("X8");
                    gridRow.Cells[5].Value = FormatBits(value, 32);
                    gridRow.Cells[6].Value = WordOrders.FormatFloat32(registers[baseIndex], registers[baseIndex + 1], order);
                }
                else
                {
                    ulong value = WordOrders.Decode64(registers[baseIndex], registers[baseIndex + 1],
                        registers[baseIndex + 2], registers[baseIndex + 3], order);
                    gridRow.Cells[2].Value = value.ToString();
                    gridRow.Cells[3].Value = ((long)value).ToString();
                    gridRow.Cells[4].Value = "0x" + value.ToString("X16");
                    gridRow.Cells[5].Value = WordOrders.FormatFloat64(registers[baseIndex], registers[baseIndex + 1],
                        registers[baseIndex + 2], registers[baseIndex + 3], order);
                }
            }
        }

        private void FillBitRows(PollBlock block, bool[] bits, int rowCount)
        {
            for (int i = 0; i < rowCount; i++)
            {
                int offset = block.StartAddress + i;
                DataGridViewRow row = _gridValues.Rows[i];
                row.Cells[0].Value = "M" + offset;
                row.Cells[1].Value = AddressCodec.ToDisplayAddress(block.Function, (ushort)offset);
                if (bits != null && i < bits.Length)
                {
                    row.Cells[2].Value = bits[i] ? "ON" : "OFF";
                    row.Cells[3].Value = bits[i] ? "1" : "0";
                    row.Cells[2].Style.ForeColor = bits[i] ? UiTheme.Success : UiTheme.TextMuted;
                }
                else
                {
                    row.Cells[2].Value = "";
                    row.Cells[3].Value = "";
                }
                row.Cells[0].Style.ForeColor = UiTheme.TextMuted;
                row.Cells[0].Style.BackColor = Color.White;
            }
        }

        private static string FormatBits(ulong value, int bits)
        {
            char[] chars = new char[bits];
            for (int i = bits - 1; i >= 0; i--)
            {
                chars[bits - 1 - i] = (value & 1UL) == 1UL ? '1' : '0';
                value >>= 1;
            }
            return new string(chars);
        }

        private void AddValueColumn(string header, int width)
        {
            DataGridViewTextBoxColumn column = new DataGridViewTextBoxColumn();
            column.HeaderText = I18n.T(header);
            column.Width = (int)Math.Round(width * _uiScale);
            column.Tag = width;
            column.ReadOnly = true;
            column.SortMode = DataGridViewColumnSortMode.NotSortable;
            _gridValues.Columns.Add(column);
        }

        // 让表格的行高、表头高、列宽随系统 DPI 缩放，避免 175% 下文字被截断
        private void ApplyGridMetrics()
        {
            float scale = 1F;
            try
            {
                using (Graphics g = CreateGraphics())
                    scale = g.DpiX / 96F;
            }
            catch (Exception) { }
            _uiScale = scale;
            ApplyGridMetrics(_gridBlocks, scale);
            ApplyGridMetrics(_gridValues, scale);
        }

        private static void ApplyGridMetrics(DataGridView grid, float scale)
        {
            if (grid == null) return;
            grid.ColumnHeadersHeight = (int)Math.Round(32 * scale);
            grid.RowTemplate.Height = (int)Math.Round(24 * scale);
            foreach (DataGridViewRow row in grid.Rows)
                row.Height = (int)Math.Round(24 * scale);
            foreach (DataGridViewColumn column in grid.Columns)
            {
                int baseWidth;
                if (!(column.Tag is int) || (baseWidth = (int)column.Tag) <= 0) continue;
                if (column.AutoSizeMode == DataGridViewAutoSizeColumnMode.Fill)
                    column.MinimumWidth = (int)Math.Round(baseWidth * scale);
                else
                    column.Width = (int)Math.Round(baseWidth * scale);
            }
        }

        private void OnUiTick(object sender, EventArgs e)
        {
            if (_blocksDirty)
            {
                _blocksDirty = false;
                RefreshBlocksGrid();
            }
            if (_valuesDirty)
            {
                _valuesDirty = false;
                RefreshValues();
            }

            long success = Interlocked.Read(ref _successCount);
            long error = Interlocked.Read(ref _errorCount);
            long total = success + error;
            string rate = total == 0 ? "--" : ((success * 100.0 / total).ToString("0.0") + "%");
            _lblStats.Text = I18n.Dyn(string.Format("请求 {0} · 错误 {1} · 成功率 {2}", total, error, rate));
            if (_lblState != null && !_master.IsOpen && !_connecting)
                _lblState.Text = _lastError == null ? I18n.T("未连接 · 就绪") : I18n.T("未连接 · ") + I18n.Dyn(Shorten(_lastError, 80));

            FlushLog();
        }

        private static string Shorten(string text, int max)
        {
            if (string.IsNullOrEmpty(text)) return "";
            return text.Length <= max ? text : text.Substring(0, max) + "…";
        }

        // ------------------------------------------------------------------ 日志

        private void OnFrameLogged(object sender, FrameEventArgs e)
        {
            string line = string.Format("{0}  {1}  {2}{3}",
                e.Time.ToString("HH:mm:ss.fff"),
                e.Direction == "TX" ? "TX ▸" : "RX ◂",
                e.Hex,
                string.IsNullOrEmpty(e.Note) ? "" : "    " + e.Note);

            lock (_logLock)
            {
                _logBuffer.Append(e.Direction); _logBuffer.Append('\t');
                _logBuffer.Append(e.Time.ToString("yyyy-MM-dd HH:mm:ss.fff")); _logBuffer.Append('\t');
                _logBuffer.Append(e.Hex); _logBuffer.Append('\t'); _logBuffer.Append(e.Note ?? "");
                _logBuffer.Append('\n');
            }

            StreamWriter writer;
            lock (_logLock)
            {
                writer = _csvWriter;
            }
            if (writer != null)
            {
                try
                {
                    lock (writer)
                    {
                        writer.WriteLine(string.Format("{0},{1},\"{2}\",\"{3}\"",
                            e.Time.ToString("yyyy-MM-dd HH:mm:ss.fff"), e.Direction, e.Hex,
                            (e.Note ?? "").Replace("\"", "'")));
                        writer.Flush();
                    }
                }
                catch (Exception) { }
            }
        }

        private void FlushLog()
        {
            string text;
            lock (_logLock)
            {
                if (_logBuffer.Length == 0) return;
                text = _logBuffer.ToString();
                _logBuffer.Length = 0;
            }

            if (_rtbLog == null) return;
            _rtbLog.SuspendLayout();
            try
            {
                string[] lines = text.Split(new char[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (string raw in lines)
                {
                    string[] parts = raw.Split(new char[] { '\t' });
                    if (parts.Length < 4) continue;
                    _rtbLog.SelectionStart = _rtbLog.TextLength;
                    _rtbLog.SelectionColor = parts[0] == "TX" ? Color.FromArgb(147, 197, 253) : Color.FromArgb(110, 231, 183);
                    _rtbLog.AppendText(string.Format("{0}  {1}  {2}{3}{4}",
                        parts[1].Substring(11),
                        parts[0] == "TX" ? "TX ▸" : "RX ◂",
                        parts[2],
                        string.IsNullOrEmpty(parts[3]) ? "" : "    " + parts[3],
                        Environment.NewLine));
                }

                if (_rtbLog.TextLength > 200000)
                    _rtbLog.Select(0, _rtbLog.TextLength - 150000);
                if (_rtbLog.TextLength > 200000)
                    _rtbLog.SelectedText = "";

                if (_chkAutoScroll.Checked)
                {
                    _rtbLog.SelectionStart = _rtbLog.TextLength;
                    _rtbLog.ScrollToCaret();
                }
            }
            catch (Exception) { }
            finally
            {
                _rtbLog.ResumeLayout();
            }
        }

        private void OnRecordChanged(object sender, EventArgs e)
        {
            lock (_logLock)
            {
                if (_chkRecord.Checked)
                {
                    try
                    {
                        string directory = Path.Combine(BaseDirectory, "logs");
                        if (!Directory.Exists(directory)) Directory.CreateDirectory(directory);
                        string name = "frames_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv";
                        _csvPath = Path.Combine(directory, name);
                        _csvWriter = new StreamWriter(_csvPath, false, new UTF8Encoding(true));
                        _csvWriter.WriteLine("time,direction,frame,note");
                        SetLastError("");
                        SetStatus("正在记录报文 → " + name);
                    }
                    catch (Exception ex)
                    {
                        _csvWriter = null;
                        _chkRecord.Checked = false;
                        SetLastError("创建记录文件失败：" + ex.Message);
                    }
                }
                else
                {
                    if (_csvWriter != null)
                    {
                        try { _csvWriter.Dispose(); } catch (Exception) { }
                        _csvWriter = null;
                        SetStatus("已停止记录：" + Path.GetFileName(_csvPath));
                    }
                }
            }
        }

        private void OnSaveLogClick(object sender, EventArgs e)
        {
            using (SaveFileDialog dialog = new SaveFileDialog())
            {
                dialog.Filter = "文本文件 (*.txt)|*.txt|所有文件 (*.*)|*.*";
                dialog.FileName = "modbus_log_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    File.WriteAllText(dialog.FileName, _rtbLog.Text, Encoding.UTF8);
                    SetStatus("日志已保存");
                }
                catch (Exception ex)
                {
                    SetLastError("保存日志失败：" + ex.Message);
                }
            }
        }

        // ------------------------------------------------------------------ 写入

        private void OnWriteTypeChanged(object sender, EventArgs e)
        {
            int index = _cboWriteType.SelectedIndex;
            bool coil = index == 2 || index == 3;
            if (_txtWriteAddress.Text.Trim().Length == 0)
                _txtWriteAddress.Text = coil ? "00001" : "40001";
        }

        private void OnWriteClick(object sender, EventArgs e)
        {
            if (!_master.IsOpen)
            {
                SetLastError("请先连接设备");
                return;
            }

            byte unitId = (byte)_numWriteUnit.Value;
            int type = Math.Max(0, _cboWriteType.SelectedIndex);
            BlockFunction function = (type == 2 || type == 3) ? BlockFunction.Coils : BlockFunction.HoldingRegisters;

            ushort address;
            string error;
            if (!AddressCodec.TryParseAddress(_txtWriteAddress.Text, function, out address, out error))
            {
                _lblWriteResult.ForeColor = UiTheme.Danger;
                _lblWriteResult.Text = error;
                return;
            }

            string valueText = _txtWriteValue.Text.Trim();
            _btnWrite.Enabled = false;
            _lblWriteResult.ForeColor = UiTheme.TextMuted;
            _lblWriteResult.Text = "写入中…";

            EnqueueComm(delegate
            {
                string result;
                bool ok = true;
                try
                {
                    result = ExecuteWriteCommand(unitId, type, address, valueText);
                    Interlocked.Increment(ref _successCount);
                }
                catch (Exception ex)
                {
                    ok = false;
                    result = ex.Message;
                    Interlocked.Increment(ref _errorCount);
                }

                string captured = result;
                bool capturedOk = ok;
                bool lost = !capturedOk && !_master.IsOpen;
                Post(delegate
                {
                    _btnWrite.Enabled = true;
                    _lblWriteResult.ForeColor = capturedOk ? UiTheme.Success : UiTheme.Danger;
                    _lblWriteResult.Text = captured;
                    if (!capturedOk) SetLastError(captured);
                    if (lost) OnConnectionLost();
                });
            });
        }

        /// <summary>按写入类型执行一次写入，成功返回说明文字，失败抛出异常（在通信线程上调用）。</summary>
        private string ExecuteWriteCommand(byte unitId, int type, ushort address, string valueText)
        {
            string error;
            BlockFunction function = (type == 2 || type == 3) ? BlockFunction.Coils : BlockFunction.HoldingRegisters;
            string result;

            switch (type)
            {
                case 0:
                {
                    ushort[] values;
                    if (!AddressCodec.TryParseRegisterValues(valueText, out values, out error) || values.Length != 1)
                    {
                        throw new ApplicationException(values != null && values.Length != 1
                            ? I18n.T("单寄存器写入只能填 1 个值") : I18n.Dyn(error));
                    }
                    _master.WriteSingleRegister(unitId, address, values[0]);
                    result = I18n.F("已写入 站{0} 地址 {1} = {2}", unitId,
                        AddressCodec.ToDisplayAddress(function, address), values[0]);
                    break;
                }
                case 1:
                {
                    ushort[] values;
                    if (!AddressCodec.TryParseRegisterValues(valueText, out values, out error))
                        throw new ApplicationException(I18n.Dyn(error));
                    _master.WriteMultipleRegisters(unitId, address, values);
                    result = I18n.F("已写入 {0} 个寄存器（起始 {1}）", values.Length,
                        AddressCodec.ToDisplayAddress(function, address));
                    break;
                }
                case 2:
                {
                    bool[] bits;
                    if (!AddressCodec.TryParseBitValues(valueText, out bits, out error) || bits.Length != 1)
                        throw new ApplicationException(bits != null && bits.Length != 1
                            ? I18n.T("单线圈写入只能填 1 个值") : I18n.Dyn(error));
                    _master.WriteSingleCoil(unitId, address, bits[0]);
                    result = I18n.F("已写入 站{0} 线圈 {1} = {2}", unitId,
                        AddressCodec.ToDisplayAddress(function, address), bits[0] ? 1 : 0);
                    break;
                }
                case 3:
                {
                    bool[] bits;
                    if (!AddressCodec.TryParseBitValues(valueText, out bits, out error))
                        throw new ApplicationException(I18n.Dyn(error));
                    _master.WriteMultipleCoils(unitId, address, bits);
                    result = I18n.F("已写入 {0} 个线圈（起始 {1}）", bits.Length,
                        AddressCodec.ToDisplayAddress(function, address));
                    break;
                }
                default:
                {
                    float floatValue;
                    if (!float.TryParse(valueText, NumberStyles.Float, CultureInfo.CurrentCulture, out floatValue))
                        throw new ApplicationException(I18n.T("请输入有效的十进制小数，例如 3.14159"));
                    uint raw = BitConverter.ToUInt32(BitConverter.GetBytes(floatValue), 0);
                    int orderIndex = _cboFloatOrder == null ? 0 : Math.Max(0, _cboFloatOrder.SelectedIndex);
                    ushort[] pair = WordOrders.Encode32(raw, orderIndex);
                    _master.WriteMultipleRegisters(unitId, address, pair);
                    result = I18n.F("已按 {0} 写入浮点 {1}（{2}、{3}）",
                        WordOrders.Label(4, orderIndex), valueText,
                        "0x" + pair[0].ToString("X4"), "0x" + pair[1].ToString("X4"));
                    break;
                }
            }

            return result;
        }

        /// <summary>供快捷写入对话框调用：入队一次或多次写入，进度与结果通过回调送回 UI 线程。</summary>
        internal void SubmitQuickWrite(QuickWriteRequest request, Func<bool> isCancelled,
            Action<int, int, bool, string> progress, Action<bool, string> finished)
        {
            if (!_master.IsOpen)
            {
                finished(false, I18n.T("请先连接设备（F5）"));
                return;
            }

            BlockFunction function = (request.Type == 2 || request.Type == 3)
                ? BlockFunction.Coils : BlockFunction.HoldingRegisters;

            ushort address;
            string error;
            if (!AddressCodec.TryParseAddress(request.AddressText, function, out address, out error))
            {
                finished(false, I18n.Dyn(error));
                return;
            }

            int total = Math.Max(1, request.Repeat);
            int interval = Math.Max(0, request.IntervalMs);

            EnqueueComm(delegate
            {
                for (int i = 0; i < total; i++)
                {
                    if (isCancelled())
                    {
                        int done = i;
                        Post(delegate { finished(false, I18n.F("已停止：完成 {0}/{1}", done, total)); });
                        return;
                    }

                    bool ok;
                    string message;
                    try
                    {
                        message = ExecuteWriteCommand(request.UnitId, request.Type, address, request.ValueText);
                        Interlocked.Increment(ref _successCount);
                        ok = true;
                    }
                    catch (Exception ex)
                    {
                        message = ex.Message;
                        Interlocked.Increment(ref _errorCount);
                        ok = false;
                    }

                    int index = i + 1;
                    bool capturedOk = ok;
                    string capturedMessage = message;
                    Post(delegate { progress(index, total, capturedOk, capturedMessage); });

                    if (!ok)
                    {
                        bool lost = !_master.IsOpen;
                        Post(delegate
                        {
                            finished(false, I18n.F("第 {0} 次失败：{1}", index, I18n.Dyn(capturedMessage)));
                            if (lost) OnConnectionLost();
                        });
                        return;
                    }

                    if (i < total - 1 && interval > 0)
                    {
                        int remaining = interval;
                        while (remaining > 0 && !isCancelled())
                        {
                            int slice = Math.Min(remaining, 50);
                            Thread.Sleep(slice);
                            remaining -= slice;
                        }
                    }
                }

                Post(delegate { finished(true, I18n.T("全部发送完成")); });
            });
        }

        private void OnQuickWriteClick(object sender, EventArgs e)
        {
            byte unitId = (byte)_numWriteUnit.Value;
            int type = Math.Max(0, _cboWriteType.SelectedIndex);
            string address = _txtWriteAddress.Text.Trim();
            if (address.Length == 0)
                address = (type == 2 || type == 3) ? "00001" : "40001";
            ShowQuickWriteDialog(unitId, type, address, _txtWriteValue.Text.Trim());
        }

        private void ShowQuickWriteDialog(byte unitId, int type, string address, string value)
        {
            using (QuickWriteDialog dialog = new QuickWriteDialog(this, unitId, type, address, value))
            {
                dialog.ShowDialog(this);
            }
        }

        private void OnValuesCellMouseDown(object sender, DataGridViewCellMouseEventArgs e)
        {
            if (e.Button != MouseButtons.Right || e.RowIndex < 0) return;
            _gridValues.ClearSelection();
            _gridValues.Rows[e.RowIndex].Selected = true;
            _gridValues.CurrentCell = _gridValues.Rows[e.RowIndex].Cells[0];
        }

        private void OnWriteSelectedValue(object sender, EventArgs e)
        {
            PollBlock block = _selectedBlock;
            if (block == null || _gridValues.CurrentRow == null) return;

            int row = _gridValues.CurrentRow.Index;
            if (row < 0) return;
            ushort address = (ushort)(block.StartAddress + row * ValueWordsPerRow);

            if (block.IsRegisterBlock)
            {
                ShowQuickWriteDialog(block.UnitId, 0,
                    AddressCodec.ToDisplayAddress(BlockFunction.HoldingRegisters, address),
                    RowFirstRegisterText(block, row));
            }
            else
            {
                if (block.Function != BlockFunction.Coils)
                {
                    SetStatus("离散输入为只读，不能写入");
                    return;
                }
                bool on = block.LastBits != null && row < block.LastBits.Length && block.LastBits[row];
                ShowQuickWriteDialog(block.UnitId, 2,
                    AddressCodec.ToDisplayAddress(BlockFunction.Coils, address), on ? "1" : "0");
            }
        }

        private void OnCopySelectedRow(object sender, EventArgs e)
        {
            if (_gridValues.CurrentRow == null) return;
            try
            {
                StringBuilder builder = new StringBuilder();
                foreach (DataGridViewCell cell in _gridValues.CurrentRow.Cells)
                    builder.Append(cell.Value ?? "").Append('\t');
                Clipboard.SetText(builder.ToString());
                SetStatus("已复制该行数值");
            }
            catch (Exception ex)
            {
                SetLastError(ex.Message);
            }
        }

        private void OnValuesGridDoubleClick(object sender, DataGridViewCellEventArgs e)
        {
            PollBlock block = _selectedBlock;
            if (block == null || e.RowIndex < 0) return;

            if (!block.IsRegisterBlock)
            {
                if (block.Function != BlockFunction.Coils)
                {
                    SetStatus("离散输入为只读，不能写入");
                    return;
                }
                if (!_master.IsOpen) return;
                ushort address = (ushort)(block.StartAddress + e.RowIndex);
                bool value = !(block.LastBits != null && e.RowIndex < block.LastBits.Length && block.LastBits[e.RowIndex]);
                EnqueueComm(delegate
                {
                    try
                    {
                        _master.WriteSingleCoil(block.UnitId, address, value);
                        Post(delegate
                        {
                            SetStatus(string.Format("线圈 {0} = {1} 写入成功",
                                AddressCodec.ToDisplayAddress(BlockFunction.Coils, address), value ? 1 : 0));
                        });
                    }
                    catch (Exception ex)
                    {
                        string message = ex.Message;
                        Post(delegate { SetLastError(message); });
                    }
                });
                return;
            }

            _cboWriteType.SelectedIndex = 0;
            _numWriteUnit.Value = Math.Min(Math.Max((int)block.UnitId, 1), 247);
            ushort registerAddress = (ushort)(block.StartAddress + e.RowIndex * ValueWordsPerRow);
            _txtWriteAddress.Text = AddressCodec.ToDisplayAddress(BlockFunction.HoldingRegisters, registerAddress);
            _txtWriteValue.Text = RowFirstRegisterText(block, e.RowIndex);
            _tabs.SelectedIndex = 0;
            _txtWriteValue.Focus();
            _txtWriteValue.SelectAll();
        }

        private void OnCopyValuesClick(object sender, EventArgs e)
        {
            try
            {
                StringBuilder builder = new StringBuilder();
                foreach (DataGridViewColumn column in _gridValues.Columns)
                    builder.Append(column.HeaderText).Append('\t');
                builder.AppendLine();
                foreach (DataGridViewRow row in _gridValues.Rows)
                {
                    foreach (DataGridViewCell cell in row.Cells)
                        builder.Append(cell.Value ?? "").Append('\t');
                    builder.AppendLine();
                }
                if (builder.Length > 0) Clipboard.SetText(builder.ToString());
                SetStatus("已复制 " + _gridValues.Rows.Count + " 行数值到剪贴板");
            }
            catch (Exception ex)
            {
                SetLastError("复制失败：" + ex.Message);
            }
        }

        // ------------------------------------------------------------------ 站号扫描

        private void OnScanClick(object sender, EventArgs e)
        {
            if (!_master.IsOpen)
            {
                SetLastError("请先连接设备再扫描");
                return;
            }
            _paused = true;
            try
            {
                using (ScanDialog dialog = new ScanDialog(_master, (int)_numTimeout.Value, _selectedBlock))
                {
                    dialog.ShowDialog(this);
                }
            }
            finally
            {
                _paused = false;
            }
        }

        // ------------------------------------------------------------------ 状态与帮助

        private void SetStatus(string text)
        {
            if (_lblState != null) _lblState.Text = I18n.Dyn(text);
        }

        private void SetLastError(string text)
        {
            _lastError = text;
            if (_lblLastError != null)
            {
                _lblLastError.Text = I18n.Dyn(Shorten(text, 46));
                _lblLastError.ForeColor = UiTheme.Danger;
                ToolTip tip = new ToolTip();
                tip.SetToolTip(_lblLastError, I18n.Dyn(text ?? ""));
            }
        }

        private string RowFirstRegisterText(PollBlock block, int row)
        {
            if (block != null && block.LastRegisters != null)
            {
                int index = row * ValueWordsPerRow;
                if (index >= 0 && index < block.LastRegisters.Length)
                    return block.LastRegisters[index].ToString();
            }
            object value = _gridValues.Rows[row].Cells[2].Value;
            return value == null ? "" : value.ToString();
        }

        private void OnNewWindowClick(object sender, EventArgs e)
        {
            try
            {
                string path = null;
                for (int i = 2; i < 100; i++)
                {
                    string candidate = Path.Combine(BaseDirectory, "config-" + i + ".xml");
                    if (!File.Exists(candidate))
                    {
                        path = candidate;
                        break;
                    }
                }
                if (path == null)
                    path = Path.Combine(BaseDirectory, "config-" + DateTime.Now.ToString("HHmmss") + ".xml");

                Process.Start(Application.ExecutablePath, "--config \"" + path + "\"");
                SetStatus("已打开新窗口，配置文件：" + Path.GetFileName(path));
            }
            catch (Exception ex)
            {
                SetLastError("打开新窗口失败：" + ex.Message);
            }
        }

        private void OnLanguageChanged(object sender, EventArgs e)
        {
            string language = _cboLanguage.SelectedIndex == 1 ? I18n.English : I18n.Chinese;
            if (string.Equals(language, I18n.Language, StringComparison.OrdinalIgnoreCase)) return;
            try
            {
                I18n.SetLanguage(language);
                SaveConfiguration();

                StringBuilder arguments = new StringBuilder();
                arguments.Append("--lang ").Append(language);
                if (_demoMode) arguments.Append(" --demo");
                else if (!string.Equals(_configPath,
                    Path.Combine(BaseDirectory, "config.xml"), StringComparison.OrdinalIgnoreCase))
                    arguments.Append(" --config \"").Append(_configPath).Append('"');

                Process.Start(Application.ExecutablePath, arguments.ToString());
                Close();
            }
            catch (Exception ex)
            {
                SetLastError("切换语言失败：" + ex.Message);
            }
        }

        private void OnRawSendClick(object sender, EventArgs e)
        {
            byte[] frame;
            string error;
            if (!TryParseHexFrame(_txtRawInput.Text, out frame, out error))
            {
                _lblRawStatus.ForeColor = UiTheme.Danger;
                _lblRawStatus.Text = error;
                return;
            }
            if (!_master.IsOpen)
            {
                _lblRawStatus.ForeColor = UiTheme.Danger;
                _lblRawStatus.Text = "请先连接设备";
                return;
            }

            bool appendCrc = _chkRawCrc.Checked;
            int timeout = (int)_numTimeout.Value;
            byte[] sendFrame = BuildRawTransportFrame(frame, ref appendCrc);
            _lblRawStatus.ForeColor = UiTheme.TextMuted;
            _lblRawStatus.Text = "发送中…";

            EnqueueComm(delegate
            {
                try
                {
                    byte[] response = _master.SendRaw(sendFrame, appendCrc, timeout);
                    if (_master.Mode == TransportMode.Ascii)
                    {
                        byte[] decoded = DecodeAsciiFrame(response);
                        if (decoded != null) response = decoded;
                    }
                    string text = response == null || response.Length == 0
                        ? "(未收到响应字节)"
                        : ModbusFormat.Hex(response);
                    int length = response == null ? 0 : response.Length;
                    Post(delegate
                    {
                        _txtRawOutput.Text = text;
                        _lblRawStatus.ForeColor = UiTheme.Success;
                        _lblRawStatus.Text = string.Format("已收到 {0} 字节", length);
                    });
                }
                catch (Exception ex)
                {
                    string message = ex.Message;
                    bool lost = !_master.IsOpen;
                    Post(delegate
                    {
                        _lblRawStatus.ForeColor = UiTheme.Danger;
                        _lblRawStatus.Text = message;
                        SetLastError(message);
                        if (lost) OnConnectionLost();
                    });
                }
            });
        }

        /// <summary>原始报文输入以「站号 + PDU」为准，按当前链路补上传输层封装。</summary>
        private byte[] BuildRawTransportFrame(byte[] frame, ref bool appendCrc)
        {
            if (_master.Mode == TransportMode.Tcp || _master.Mode == TransportMode.Udp)
            {
                appendCrc = false;
                return ModbusMaster.WrapTcpFrame(frame, ++_rawTransactionId);
            }
            if (_master.Mode == TransportMode.Ascii)
            {
                byte unitId = frame.Length > 0 ? frame[0] : (byte)1;
                byte[] pdu = new byte[Math.Max(0, frame.Length - 1)];
                if (pdu.Length > 0) Array.Copy(frame, 1, pdu, 0, pdu.Length);
                appendCrc = false;
                return ModbusMaster.BuildAsciiFrame(unitId, pdu);
            }
            return frame;
        }

        private static byte[] DecodeAsciiFrame(byte[] raw)
        {
            if (raw == null || raw.Length == 0) return null;
            StringBuilder digits = new StringBuilder();
            for (int i = 0; i < raw.Length; i++)
            {
                char c = (char)raw[i];
                if (c == ':') continue;
                if (c == '\r' || c == '\n') break;
                if (!Uri.IsHexDigit(c)) return null;
                digits.Append(c);
            }
            if (digits.Length == 0 || digits.Length % 2 != 0) return null;
            byte[] result = new byte[digits.Length / 2];
            for (int i = 0; i < result.Length; i++)
                result[i] = Convert.ToByte(digits.ToString(i * 2, 2), 16);
            return result;
        }

        private static bool TryParseHexFrame(string text, out byte[] frame, out string error)
        {
            frame = null;
            error = null;
            StringBuilder digits = new StringBuilder();
            if (!string.IsNullOrEmpty(text))
            {
                for (int i = 0; i < text.Length; i++)
                {
                    char c = text[i];
                    if (c == '0' && i + 1 < text.Length && (text[i + 1] == 'x' || text[i + 1] == 'X'))
                    {
                        i++;
                        continue;
                    }
                    if (c == ',' || c == ';' || c == '-' || c == '_') continue;
                    if (char.IsWhiteSpace(c)) continue;
                    if (!Uri.IsHexDigit(c))
                    {
                        error = "报文含非十六进制字符：" + c;
                        return false;
                    }
                    digits.Append(c);
                }
            }

            if (digits.Length == 0)
            {
                error = "请先输入十六进制报文，例如：01 03 00 00 00 02";
                return false;
            }
            if (digits.Length % 2 != 0)
            {
                error = "十六进制位数必须成对（当前 " + digits.Length + " 位）";
                return false;
            }

            byte[] result = new byte[digits.Length / 2];
            for (int i = 0; i < result.Length; i++)
                result[i] = Convert.ToByte(digits.ToString(i * 2, 2), 16);
            frame = result;
            return true;
        }

        private void OnHelpClick(object sender, EventArgs e)
        {
            string message;
            string title;
            if (I18n.IsEnglish)
            {
                message =
                    "Shortcuts\r\n" +
                    "  F5  Connect / Disconnect\r\n" +
                    "  Ctrl+N  Add poll block\r\n" +
                    "  F2  Edit current block\r\n" +
                    "  F4  Quick write\r\n" +
                    "  Delete  Delete current block\r\n\r\n" +
                    "Quick Write\r\n" +
                    "  Open it from the Quick Write button, the values grid context menu, or F4;\r\n" +
                    "  fill unit, type, address and value; repeat sends and stop are supported.\r\n\r\n" +
                    "Values view\r\n" +
                    "  Data width 16/32/64 bits; for 32/64 bits pick word order ABCD/CDAB/BADC/DCBA\r\n" +
                    "  (64-bit: ABCDEFGH/GHEFCDAB/BADCFEHG/HGFEDCBA).\r\n\r\n" +
                    "Raw frame\r\n" +
                    "  Enter hex 'unit + PDU'; TCP/UDP wraps MBAP, RTU appends CRC16,\r\n" +
                    "  ASCII wraps an LRC frame. Responses are shown as raw bytes (ASCII decoded first).\r\n\r\n" +
                    "Transport\r\n" +
                    "  Modbus TCP / RTU / ASCII / UDP; ASCII and RTU share serial settings.\r\n\r\n" +
                    "Multiple windows\r\n" +
                    "  New Window opens another instance, each with its own config file.\r\n\r\n" +
                    "Addressing\r\n" +
                    "  40001 = holding register 0; 30001 = input register 0\r\n" +
                    "  00001 = coil 0; 10001 = discrete input 0\r\n" +
                    "  0x10 or &16 means zero-based offset 16\r\n\r\n" +
                    "Demo mode\r\n" +
                    "  --demo starts a built-in simulated slave (127.0.0.1:15020).\r\n\r\n" +
                    "Command line\r\n" +
                    "  ModbusPoll.exe --selftest  run protocol self-test, writes selftest.log";
                title = "Help";
            }
            else
            {
                message =
                    "快捷键\r\n" +
                    "  F5  连接 / 断开\r\n" +
                    "  Ctrl+N  添加轮询块\r\n" +
                    "  F2  编辑当前轮询块\r\n" +
                    "  F4  快捷写入\r\n" +
                    "  Delete  删除当前轮询块\r\n\r\n" +
                    "快捷写入\r\n" +
                    "  顶部「快捷写入」按钮、数值表右键「写入该地址…」或 F4 打开；\r\n" +
                    "  可填站号、类型、地址、数值，支持重复发送与随时停止。\r\n\r\n" +
                    "数值视图\r\n" +
                    "  数据宽度 16/32/64 位可切换；32/64 位时用「字序」选择 ABCD/CDAB/BADC/DCBA\r\n" +
                    "  （64 位为 ABCDEFGH/GHEFCDAB/BADCFEHG/HGFEDCBA）。\r\n\r\n" +
                    "原始报文\r\n" +
                    "  输入「站号 + PDU」的十六进制报文；TCP/UDP 自动封装 MBAP，RTU 自动追加 CRC16，\r\n" +
                    "  ASCII 自动封装 LRC 帧。响应按字节显示，ASCII 会先还原为二进制再显示。\r\n\r\n" +
                    "通信方式\r\n" +
                    "  Modbus TCP / RTU / ASCII / UDP；ASCII 与 RTU 共用串口参数。\r\n\r\n" +
                    "多窗口\r\n" +
                    "  顶部「新建窗口」可同时开多个实例，每个实例使用独立配置文件。\r\n\r\n" +
                    "地址写法\r\n" +
                    "  40001 = 保持寄存器 0；30001 = 输入寄存器 0\r\n" +
                    "  00001 = 线圈 0；10001 = 离散输入 0\r\n" +
                    "  0x10 或 &16 表示 0 基偏移 16\r\n\r\n" +
                    "演示模式\r\n" +
                    "  启动参数 --demo 时内置模拟从站（127.0.0.1:15020），无需真实设备即可体验。\r\n\r\n" +
                    "命令行\r\n" +
                    "  ModbusPoll.exe --selftest  运行协议自检，输出 selftest.log";
                title = "使用说明";
            }
            MessageBox.Show(this, message, title, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void OnFormKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.F5)
            {
                OnConnectClick(sender, EventArgs.Empty);
                e.Handled = true;
            }
            else if (e.Control && e.KeyCode == Keys.N)
            {
                OnAddBlockClick(sender, EventArgs.Empty);
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.F2)
            {
                OnEditBlockClick(sender, EventArgs.Empty);
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.F4)
            {
                OnQuickWriteClick(sender, EventArgs.Empty);
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Delete && _gridBlocks.Focused)
            {
                OnDeleteBlockClick(sender, EventArgs.Empty);
                e.Handled = true;
            }
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            SaveConfiguration();
            _running = false;
            _paused = false;

            try { _master.Close(); }
            catch (Exception) { }

            lock (_commandLock)
            {
                _commands.Clear();
            }

            lock (_logLock)
            {
                if (_csvWriter != null)
                {
                    try { _csvWriter.Dispose(); } catch (Exception) { }
                    _csvWriter = null;
                }
            }

            if (_uiTimer != null) _uiTimer.Stop();
            if (_pumpThread != null)
            {
                try { _pumpThread.Join(600); }
                catch (Exception) { }
            }
            _master.Dispose();
        }
    }
}
