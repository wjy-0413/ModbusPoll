using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Ports;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace ModbusPoll
{
    public enum TransportMode
    {
        Tcp = 0,
        Rtu = 1,
        Udp = 2,
        Ascii = 3
    }

    /// <summary>Modbus RTU CRC16（多项式 0xA001，初值 0xFFFF）。</summary>
    public static class ModbusCrc
    {
        public static ushort Compute(byte[] data, int offset, int count)
        {
            ushort crc = 0xFFFF;
            for (int i = offset; i < offset + count; i++)
            {
                crc ^= data[i];
                for (int bit = 0; bit < 8; bit++)
                {
                    if ((crc & 1) != 0)
                        crc = (ushort)((crc >> 1) ^ 0xA001);
                    else
                        crc = (ushort)(crc >> 1);
                }
            }
            return crc;
        }

        public static ushort Compute(byte[] data)
        {
            return Compute(data, 0, data.Length);
        }
    }

    public static class ModbusFormat
    {
        public static string Hex(byte[] data)
        {
            if (data == null || data.Length == 0) return "";
            return BitConverter.ToString(data).Replace("-", " ");
        }

        public static string FunctionName(byte function)
        {
            switch (function)
            {
                case 0x01: return "读线圈";
                case 0x02: return "读离散输入";
                case 0x03: return "读保持寄存器";
                case 0x04: return "读输入寄存器";
                case 0x05: return "写单线圈";
                case 0x06: return "写单寄存器";
                case 0x0F: return "写多线圈";
                case 0x10: return "写多寄存器";
                default: return "FC" + function.ToString("X2");
            }
        }
    }

    public sealed class ModbusCommException : Exception
    {
        public ModbusCommException(string message) : base(message) { }
        public ModbusCommException(string message, Exception innerException) : base(message, innerException) { }
    }

    /// <summary>从站返回的异常响应（功能码最高位置 1）。</summary>
    public sealed class ModbusSlaveException : Exception
    {
        public byte FunctionCode { get; private set; }
        public byte ExceptionCode { get; private set; }

        public ModbusSlaveException(byte functionCode, byte exceptionCode)
            : base(string.Format("从站异常响应：FC{0:X2}，异常码 {1}（{2}）",
                functionCode, exceptionCode, DescribeException(exceptionCode)))
        {
            FunctionCode = functionCode;
            ExceptionCode = exceptionCode;
        }

        public static string DescribeException(byte code)
        {
            switch (code)
            {
                case 0x01: return "非法功能";
                case 0x02: return "非法数据地址";
                case 0x03: return "非法数据值";
                case 0x04: return "从站设备故障";
                case 0x05: return "确认（处理中）";
                case 0x06: return "从站设备忙";
                case 0x08: return "存储奇偶校验差错";
                case 0x0A: return "网关路径不可用";
                case 0x0B: return "网关目标设备无响应";
                default: return "未知异常码";
            }
        }
    }

    public sealed class FrameEventArgs : EventArgs
    {
        public DateTime Time { get; private set; }
        public string Direction { get; private set; }
        public byte[] Data { get; private set; }
        public string Hex { get; private set; }
        public string Note { get; private set; }

        public FrameEventArgs(string direction, byte[] data, string note)
        {
            Time = DateTime.Now;
            Direction = direction;
            Data = data;
            Note = note;
            Hex = ModbusFormat.Hex(data);
        }
    }

    /// <summary>Modbus 主站：支持 Modbus TCP 与 Modbus RTU（串口）。所有调用线程安全。</summary>
    public sealed class ModbusMaster : IDisposable
    {
        private readonly object _sync = new object();

        private TcpClient _tcpClient;
        private NetworkStream _stream;
        private SerialPort _serial;
        private UdpClient _udp;

        private TransportMode _mode = TransportMode.Tcp;
        private ushort _transactionId;
        private int _timeoutMs = 1000;
        private bool _open;
        private bool _closeOnError = false;
        private bool _needsReconnect;
        private DateTime _nextReconnectTime = DateTime.MinValue;
        private bool _lastTransportResetNeeded;

        private string _host = "";
        private int _port = 502;
        private string _serialPortName = "";
        private int _baudRate;
        private int _dataBits;
        private Parity _parity = Parity.None;
        private StopBits _stopBits = StopBits.One;
        private string _parityText = "";
        private string _stopBitsText = "";

        public event EventHandler<FrameEventArgs> FrameLogged;

        public bool IsOpen
        {
            get { lock (_sync) { return _open; } }
        }

        public TransportMode Mode
        {
            get { lock (_sync) { return _mode; } }
        }

        public bool CloseOnError
        {
            get { return _closeOnError; }
            set { _closeOnError = value; }
        }

        public int TimeoutMs
        {
            get { lock (_sync) { return _timeoutMs; } }
            set
            {
                lock (_sync)
                {
                    _timeoutMs = Math.Max(50, value);
                    if (_stream != null)
                    {
                        try { _stream.ReadTimeout = _timeoutMs; } catch (Exception) { }
                        try { _stream.WriteTimeout = _timeoutMs; } catch (Exception) { }
                    }
                    if (_serial != null)
                    {
                        try { _serial.ReadTimeout = _timeoutMs; } catch (Exception) { }
                        try { _serial.WriteTimeout = _timeoutMs; } catch (Exception) { }
                    }
                }
            }
        }

        public string EndpointDescription
        {
            get
            {
                lock (_sync)
                {
                    if (!_open) return "未连接";
                    if (_mode == TransportMode.Tcp)
                        return string.Format("TCP {0}:{1}", _host, _port);
                    if (_mode == TransportMode.Udp)
                        return string.Format("UDP {0}:{1}", _host, _port);
                    if (_mode == TransportMode.Ascii)
                        return string.Format("ASCII {0} {1},{2},{3},{4}",
                            _serialPortName, _baudRate, _dataBits, _parityText, _stopBitsText);
                    return string.Format("RTU {0} {1},{2},{3},{4}",
                        _serialPortName, _baudRate, _dataBits, _parityText, _stopBitsText);
                }
            }
        }

        public void ConnectTcp(string host, int port, int timeoutMs)
        {
            if (host == null) host = "";
            host = host.Trim();
            if (host.Length == 0) throw new ModbusCommException("目标 IP / 主机名为空");
            if (port < 1 || port > 65535) throw new ModbusCommException("端口必须在 1..65535 之间");
            timeoutMs = Math.Max(100, timeoutMs);

            lock (_sync)
            {
                CloseInternal();
                OpenTcpInternal(host, port, timeoutMs);
                _open = true;
            }
        }

        private void OpenTcpInternal(string host, int port, int timeoutMs)
        {
            TcpClient client = new TcpClient();
            client.NoDelay = true;
            try
            {
                IAsyncResult ar = client.BeginConnect(host, port, null, null);
                WaitHandle waitHandle = ar.AsyncWaitHandle;
                try
                {
                    if (!waitHandle.WaitOne(timeoutMs, false))
                    {
                        client.Close();
                        throw new ModbusCommException(string.Format("连接 {0}:{1} 超时（{2} ms）", host, port, timeoutMs));
                    }
                    client.EndConnect(ar);
                }
                finally
                {
                    try { waitHandle.Close(); } catch (Exception) { }
                }
                client.ReceiveTimeout = timeoutMs;
                client.SendTimeout = timeoutMs;
                NetworkStream stream = client.GetStream();
                stream.ReadTimeout = timeoutMs;
                stream.WriteTimeout = timeoutMs;

                _tcpClient = client;
                _stream = stream;
                _mode = TransportMode.Tcp;
                _timeoutMs = timeoutMs;
                _host = host;
                _port = port;
                _transactionId = 0;
            }
            catch (ModbusCommException)
            {
                try { client.Close(); } catch (Exception) { }
                throw;
            }
            catch (Exception ex)
            {
                try { client.Close(); } catch (Exception) { }
                throw new ModbusCommException("TCP 连接失败：" + ex.Message, ex);
            }
        }

        public void ConnectRtu(string portName, int baudRate, Parity parity, int dataBits, StopBits stopBits, int timeoutMs)
        {
            ConnectSerial(portName, baudRate, parity, dataBits, stopBits, timeoutMs, TransportMode.Rtu);
        }

        public void ConnectAscii(string portName, int baudRate, Parity parity, int dataBits, StopBits stopBits, int timeoutMs)
        {
            ConnectSerial(portName, baudRate, parity, dataBits, stopBits, timeoutMs, TransportMode.Ascii);
        }

        private void ConnectSerial(string portName, int baudRate, Parity parity, int dataBits, StopBits stopBits,
            int timeoutMs, TransportMode mode)
        {
            if (portName == null || portName.Trim().Length == 0)
                throw new ModbusCommException("请选择串口");
            timeoutMs = Math.Max(100, timeoutMs);

            lock (_sync)
            {
                CloseInternal();
                OpenSerialInternal(portName, baudRate, parity, dataBits, stopBits, timeoutMs, mode);
                _open = true;
            }
        }

        private void OpenSerialInternal(string portName, int baudRate, Parity parity, int dataBits, StopBits stopBits,
            int timeoutMs, TransportMode mode)
        {
            SerialPort port = new SerialPort(portName.Trim(), baudRate, parity, dataBits, stopBits);
            port.Handshake = Handshake.None;
            port.ReadTimeout = timeoutMs;
            port.WriteTimeout = timeoutMs;
            port.ReadBufferSize = 4096;
            try
            {
                port.Open();
                port.DiscardInBuffer();
                port.DiscardOutBuffer();
            }
            catch (UnauthorizedAccessException ex)
            {
                try { port.Dispose(); } catch (Exception) { }
                throw new ModbusCommException("串口 " + portName + " 被占用或无权限：" + ex.Message, ex);
            }
            catch (Exception ex)
            {
                try { port.Dispose(); } catch (Exception) { }
                throw new ModbusCommException("打开串口失败：" + ex.Message, ex);
            }

            _serial = port;
            _mode = mode;
            _timeoutMs = timeoutMs;
            _serialPortName = portName.Trim();
            _baudRate = baudRate;
            _dataBits = dataBits;
            _parity = parity;
            _stopBits = stopBits;
            _parityText = parity.ToString();
            _stopBitsText = stopBits.ToString();
        }

        public void ConnectUdp(string host, int port, int timeoutMs)
        {
            if (host == null) host = "";
            host = host.Trim();
            if (host.Length == 0) throw new ModbusCommException("目标 IP / 主机名为空");
            if (port < 1 || port > 65535) throw new ModbusCommException("端口必须在 1..65535 之间");
            timeoutMs = Math.Max(100, timeoutMs);

            lock (_sync)
            {
                CloseInternal();
                OpenUdpInternal(host, port, timeoutMs);
                _open = true;
            }
        }

        private void OpenUdpInternal(string host, int port, int timeoutMs)
        {
            IPAddress address;
            if (!IPAddress.TryParse(host, out address))
            {
                try
                {
                    IPAddress[] addresses = Dns.GetHostAddresses(host);
                    address = null;
                    foreach (IPAddress candidate in addresses)
                    {
                        if (candidate.AddressFamily == AddressFamily.InterNetwork)
                        {
                            address = candidate;
                            break;
                        }
                    }
                    if (address == null)
                        throw new ModbusCommException("无法解析主机名：" + host);
                }
                catch (ModbusCommException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    throw new ModbusCommException("无法解析主机名：" + host + "（" + ex.Message + "）", ex);
                }
            }

            UdpClient client = new UdpClient();
            try
            {
                client.Client.ReceiveTimeout = timeoutMs;
                client.Client.SendTimeout = timeoutMs;
                client.Connect(new IPEndPoint(address, port));
            }
            catch (Exception ex)
            {
                try { client.Close(); } catch (Exception) { }
                throw new ModbusCommException("UDP 连接失败：" + ex.Message, ex);
            }

            _udp = client;
            _mode = TransportMode.Udp;
            _timeoutMs = timeoutMs;
            _host = host;
            _port = port;
            _transactionId = 0;
        }

        public void Close()
        {
            lock (_sync)
            {
                CloseInternal();
            }
        }

        private void CloseInternal()
        {
            _open = false;
            _needsReconnect = false;
            _nextReconnectTime = DateTime.MinValue;
            CloseTransportInternal();
        }

        private void CloseTransportInternal()
        {
            if (_stream != null)
            {
                try { _stream.Dispose(); } catch (Exception) { }
                _stream = null;
            }
            if (_tcpClient != null)
            {
                try { _tcpClient.Close(); } catch (Exception) { }
                _tcpClient = null;
            }
            if (_serial != null)
            {
                try { if (_serial.IsOpen) _serial.Close(); } catch (Exception) { }
                try { _serial.Dispose(); } catch (Exception) { }
                _serial = null;
            }
            if (_udp != null)
            {
                try { _udp.Close(); } catch (Exception) { }
                _udp = null;
            }
        }

        private void EnsureTransportConnected()
        {
            bool handleMissing =
                (_mode == TransportMode.Tcp && (_tcpClient == null || _stream == null)) ||
                (_mode == TransportMode.Udp && _udp == null) ||
                ((_mode == TransportMode.Rtu || _mode == TransportMode.Ascii) && (_serial == null || !_serial.IsOpen));

            if (!_needsReconnect && !handleMissing) return;

            if (DateTime.UtcNow < _nextReconnectTime)
                throw new ModbusCommException("连接已断开，等待自动重连");

            CloseTransportInternal();
            try
            {
                if (_mode == TransportMode.Tcp)
                    OpenTcpInternal(_host, _port, _timeoutMs);
                else if (_mode == TransportMode.Udp)
                    OpenUdpInternal(_host, _port, _timeoutMs);
                else
                    OpenSerialInternal(_serialPortName, _baudRate, _parity, _dataBits, _stopBits, _timeoutMs, _mode);

                _needsReconnect = false;
                _nextReconnectTime = DateTime.MinValue;
            }
            catch (Exception)
            {
                _needsReconnect = true;
                _nextReconnectTime = DateTime.UtcNow.AddMilliseconds(1000);
                throw;
            }
        }

        /// <summary>发送一个 PDU 并返回响应 PDU（包含功能码）。</summary>
        public byte[] Execute(byte unitId, byte[] pdu, string description)
        {
            if (pdu == null || pdu.Length < 2) throw new ArgumentException("PDU 长度不足", "pdu");
            if (unitId < 1 || unitId > 247) throw new ArgumentOutOfRangeException("unitId", "站号必须在 1..247 之间");

            lock (_sync)
            {
                if (!_open) throw new ModbusCommException("尚未连接设备");
                _lastTransportResetNeeded = false;
                EnsureTransportConnected();

                byte[] request;
                ushort tid = 0;
                if (_mode == TransportMode.Tcp || _mode == TransportMode.Udp)
                {
                    request = BuildTcpFrame(unitId, pdu);
                    tid = _transactionId;
                }
                else if (_mode == TransportMode.Rtu)
                {
                    request = BuildRtuFrame(unitId, pdu);
                }
                else
                {
                    request = BuildAsciiFrame(unitId, pdu);
                }

                try
                {
                    if (_mode == TransportMode.Tcp)
                    {
                        _stream.Write(request, 0, request.Length);
                    }
                    else if (_mode == TransportMode.Udp)
                    {
                        _udp.Send(request, request.Length);
                    }
                    else
                    {
                        _serial.DiscardInBuffer();
                        _serial.Write(request, 0, request.Length);
                    }
                }
                catch (Exception ex)
                {
                    HandleTransportFailure(IsSendFailureFatal(ex));
                    throw new ModbusCommException("发送失败：" + ex.Message, ex);
                }

                RaiseFrame("TX", request, description);

                byte[] responseFrame;
                try
                {
                    if (_mode == TransportMode.Tcp) responseFrame = ReceiveTcpFrame(unitId, tid);
                    else if (_mode == TransportMode.Udp) responseFrame = ReceiveUdpFrame(unitId, tid);
                    else if (_mode == TransportMode.Rtu) responseFrame = ReceiveRtuFrame(unitId);
                    else responseFrame = ReceiveAsciiFrame(unitId);
                }
                catch (ModbusCommException)
                {
                    HandleTransportFailure(_lastTransportResetNeeded);
                    throw;
                }
                catch (Exception ex)
                {
                    bool reset = _lastTransportResetNeeded || (!IsTimeoutException(ex) && _mode != TransportMode.Udp);
                    HandleTransportFailure(reset);
                    throw new ModbusCommException("接收失败：" + ex.Message, ex);
                }

                RaiseFrame("RX", responseFrame, null);

                byte[] responsePdu;
                if (_mode == TransportMode.Tcp || _mode == TransportMode.Udp) responsePdu = ExtractTcpPdu(responseFrame);
                else if (_mode == TransportMode.Rtu) responsePdu = ExtractRtuPdu(responseFrame);
                else responsePdu = ExtractAsciiPdu(responseFrame, unitId);

                if (responsePdu.Length < 2)
                    throw new ModbusCommException("响应长度不足：" + ModbusFormat.Hex(responseFrame));

                if ((responsePdu[0] & 0x80) != 0)
                    throw new ModbusSlaveException((byte)(responsePdu[0] & 0x7F), responsePdu[1]);

                if (responsePdu[0] != pdu[0])
                    throw new ModbusCommException(string.Format("功能码不匹配：请求 {0:X2}，响应 {1:X2}",
                        pdu[0], responsePdu[0]));

                return responsePdu;
            }
        }

        private static bool IsTimeoutException(Exception ex)
        {
            while (ex != null)
            {
                if (ex is TimeoutException) return true;
                SocketException socketEx = ex as SocketException;
                if (socketEx != null && socketEx.SocketErrorCode == SocketError.TimedOut) return true;
                ex = ex.InnerException;
            }
            return false;
        }

        private bool IsSendFailureFatal(Exception ex)
        {
            if (_mode == TransportMode.Tcp) return true;
            if (_mode == TransportMode.Udp) return ex is ObjectDisposedException || ex is InvalidOperationException;
            return !IsTimeoutException(ex);
        }

        private void HandleTransportFailure(bool resetTransport)
        {
            if (_closeOnError)
            {
                CloseInternal();
                return;
            }

            if (resetTransport)
            {
                CloseTransportInternal();
                _needsReconnect = true;
                _nextReconnectTime = DateTime.MinValue;
                return;
            }

            try
            {
                if (_serial != null && _serial.IsOpen) _serial.DiscardInBuffer();
            }
            catch (Exception) { }

            if (_stream != null)
            {
                int oldTimeout = _stream.ReadTimeout;
                try
                {
                    _stream.ReadTimeout = 60;
                    byte[] scratch = new byte[512];
                    while (_stream.DataAvailable)
                    {
                        int read = _stream.Read(scratch, 0, scratch.Length);
                        if (read <= 0)
                        {
                            CloseTransportInternal();
                            _needsReconnect = true;
                            _nextReconnectTime = DateTime.MinValue;
                            break;
                        }
                    }
                }
                catch (Exception) { }
                finally
                {
                    if (_stream != null)
                    {
                        try { _stream.ReadTimeout = oldTimeout; } catch (Exception) { }
                    }
                }
            }
        }

        private void RaiseFrame(string direction, byte[] data, string note)
        {
            EventHandler<FrameEventArgs> handler = FrameLogged;
            if (handler == null) return;
            try
            {
                handler(this, new FrameEventArgs(direction, data, note));
            }
            catch (Exception) { }
        }

        private byte[] BuildTcpFrame(byte unitId, byte[] pdu)
        {
            _transactionId++;
            if (_transactionId == 0) _transactionId = 1;

            byte[] frame = new byte[7 + pdu.Length];
            frame[0] = (byte)(_transactionId >> 8);
            frame[1] = (byte)(_transactionId & 0xFF);
            frame[2] = 0;
            frame[3] = 0;
            int length = pdu.Length + 1;
            frame[4] = (byte)(length >> 8);
            frame[5] = (byte)(length & 0xFF);
            frame[6] = unitId;
            Array.Copy(pdu, 0, frame, 7, pdu.Length);
            return frame;
        }

        /// <summary>把「站号 + PDU」封装成 Modbus TCP 帧（6 字节 MBAP 头 + 站号 + PDU）。</summary>
        public static byte[] WrapTcpFrame(byte[] frame, ushort transactionId)
        {
            if (frame == null || frame.Length == 0) throw new ArgumentException("报文不能为空", "frame");
            if (frame.Length > 254) throw new ArgumentException("TCP PDU 过长（站号+PDU 最多 254 字节）", "frame");
            byte[] result = new byte[6 + frame.Length];
            result[0] = (byte)(transactionId >> 8);
            result[1] = (byte)transactionId;
            result[4] = (byte)(frame.Length >> 8);
            result[5] = (byte)frame.Length;
            Array.Copy(frame, 0, result, 6, frame.Length);
            return result;
        }

        public static byte[] BuildRtuFrame(byte unitId, byte[] pdu)
        {
            byte[] frame = new byte[1 + pdu.Length + 2];
            frame[0] = unitId;
            Array.Copy(pdu, 0, frame, 1, pdu.Length);
            ushort crc = ModbusCrc.Compute(frame, 0, frame.Length - 2);
            frame[frame.Length - 2] = (byte)(crc & 0xFF);
            frame[frame.Length - 1] = (byte)(crc >> 8);
            return frame;
        }

        /// <summary>Modbus ASCII 帧：":" + 站号/PDU 的十六进制 + LRC 的十六进制 + CRLF。</summary>
        public static byte[] BuildAsciiFrame(byte unitId, byte[] pdu)
        {
            byte[] payload = new byte[1 + pdu.Length];
            payload[0] = unitId;
            Array.Copy(pdu, 0, payload, 1, pdu.Length);
            byte lrc = ComputeLrc(payload, 0, payload.Length);

            StringBuilder builder = new StringBuilder(1 + (payload.Length + 1) * 2 + 2);
            builder.Append(':');
            for (int i = 0; i < payload.Length; i++) builder.Append(payload[i].ToString("X2"));
            builder.Append(lrc.ToString("X2"));
            builder.Append("\r\n");
            return Encoding.ASCII.GetBytes(builder.ToString());
        }

        public static byte ComputeLrc(byte[] data, int offset, int count)
        {
            int sum = 0;
            for (int i = offset; i < offset + count; i++) sum += data[i];
            return (byte)((-sum) & 0xFF);
        }

        private static byte[] ExtractAsciiPdu(byte[] asciiFrame, byte unitId)
        {
            string text = Encoding.ASCII.GetString(asciiFrame).Trim();
            if (!text.StartsWith(":", StringComparison.Ordinal))
                throw new ModbusCommException("ASCII 响应帧不以 ':' 开头：" + text);
            string hex = text.Substring(1);
            if (hex.Length < 6 || (hex.Length % 2) != 0)
                throw new ModbusCommException("ASCII 响应长度异常：" + text);

            byte[] data = new byte[hex.Length / 2];
            try
            {
                for (int i = 0; i < data.Length; i++)
                    data[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
            }
            catch (FormatException)
            {
                throw new ModbusCommException("ASCII 响应包含非法十六进制字符：" + text);
            }

            byte lrc = data[data.Length - 1];
            byte computed = ComputeLrc(data, 0, data.Length - 1);
            if (lrc != computed)
                throw new ModbusCommException(string.Format("ASCII LRC 校验失败：期望 {0:X2}，实际 {1:X2}", computed, lrc));
            if (data[0] != unitId)
                throw new ModbusCommException(string.Format("响应站号不匹配：请求 {0}，响应 {1}", unitId, data[0]));

            byte[] pdu = new byte[data.Length - 2];
            Array.Copy(data, 1, pdu, 0, pdu.Length);
            return pdu;
        }

        private static byte[] ExtractTcpPdu(byte[] frame)
        {
            if (frame.Length < 8) throw new ModbusCommException("TCP 响应帧过短：" + ModbusFormat.Hex(frame));
            byte[] pdu = new byte[frame.Length - 7];
            Array.Copy(frame, 7, pdu, 0, pdu.Length);
            return pdu;
        }

        private static byte[] ExtractRtuPdu(byte[] frame)
        {
            if (frame.Length < 4) throw new ModbusCommException("RTU 响应帧过短：" + ModbusFormat.Hex(frame));
            byte[] pdu = new byte[frame.Length - 3];
            Array.Copy(frame, 1, pdu, 0, pdu.Length);
            return pdu;
        }

        private byte[] ReceiveTcpFrame(byte unitId, ushort transactionId)
        {
            for (int attempt = 0; attempt < 8; attempt++)
            {
                byte[] header = ReadStreamExact(7, true);
                int protocolId = (header[2] << 8) | header[3];
                int length = (header[4] << 8) | header[5];

                if (protocolId != 0)
                {
                    _lastTransportResetNeeded = true;
                    throw new ModbusCommException(string.Format("MBAP 协议标识异常：{0}（应为 0）", protocolId));
                }
                if (length < 2 || length > 260)
                {
                    _lastTransportResetNeeded = true;
                    throw new ModbusCommException("MBAP 长度异常：" + length);
                }

                byte[] body = ReadStreamExact(length - 1, false);
                ushort receivedId = (ushort)((header[0] << 8) | header[1]);
                if (receivedId != transactionId)
                {
                    // 迟到的旧响应（例如超时后对端才回复），丢弃后继续等待本次响应
                    RaiseFrame("RX", Combine(header, body), "丢弃过期事务 " + receivedId);
                    continue;
                }

                byte[] frame = Combine(header, body);
                if (frame[6] != unitId)
                    throw new ModbusCommException(string.Format("响应站号不匹配：请求 {0}，响应 {1}", unitId, frame[6]));
                return frame;
            }
            _lastTransportResetNeeded = true;
            throw new ModbusCommException("连续收到过期事务响应，通信可能错乱");
        }

        private byte[] ReceiveUdpFrame(byte unitId, ushort transactionId)
        {
            for (int attempt = 0; attempt < 4; attempt++)
            {
                byte[] frame;
                try
                {
                    IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                    frame = _udp.Receive(ref remote);
                }
                catch (SocketException ex)
                {
                    if (ex.SocketErrorCode == SocketError.TimedOut)
                        throw new ModbusCommException(string.Format("UDP 等待响应超时（{0} ms）", _timeoutMs));
                    throw new ModbusCommException("UDP 接收失败：" + ex.Message, ex);
                }

                if (frame.Length < 9)
                    throw new ModbusCommException("UDP 响应帧过短：" + ModbusFormat.Hex(frame));
                int protocolId = (frame[2] << 8) | frame[3];
                if (protocolId != 0)
                    throw new ModbusCommException(string.Format("UDP MBAP 协议标识异常：{0}（应为 0）", protocolId));

                ushort receivedId = (ushort)((frame[0] << 8) | frame[1]);
                if (receivedId != transactionId)
                {
                    RaiseFrame("RX", frame, "丢弃过期事务 " + receivedId);
                    continue;
                }
                if (frame[6] != unitId)
                    throw new ModbusCommException(string.Format("响应站号不匹配：请求 {0}，响应 {1}", unitId, frame[6]));
                return frame;
            }
            throw new ModbusCommException("连续收到过期事务响应，通信可能错乱");
        }

        private static byte[] Combine(byte[] header, byte[] body)
        {
            byte[] frame = new byte[header.Length + body.Length];
            Buffer.BlockCopy(header, 0, frame, 0, header.Length);
            Buffer.BlockCopy(body, 0, frame, header.Length, body.Length);
            return frame;
        }

        private byte[] ReadStreamExact(int count, bool allowAlignedTimeout)
        {
            byte[] buffer = new byte[count];
            int offset = 0;
            while (offset < count)
            {
                int read;
                try
                {
                    read = _stream.Read(buffer, offset, count - offset);
                }
                catch (Exception ex)
                {
                    if (!(allowAlignedTimeout && offset == 0 && IsTimeoutException(ex)))
                        _lastTransportResetNeeded = true;
                    throw;
                }
                if (read <= 0)
                {
                    _lastTransportResetNeeded = true;
                    throw new ModbusCommException("连接已被对端关闭");
                }
                offset += read;
            }
            return buffer;
        }

        private byte[] ReceiveRtuFrame(byte unitId)
        {
            List<byte> bytes = new List<byte>(16);
            byte[] head = ReadSerialExact(2);
            bytes.Add(head[0]);
            bytes.Add(head[1]);

            byte function = head[1];
            if (head[0] != unitId)
                throw new ModbusCommException(string.Format("响应站号不匹配：请求 {0}，响应 {1}", unitId, head[0]));

            if ((function & 0x80) != 0)
            {
                bytes.AddRange(ReadSerialExact(3));
            }
            else if (function == 0x01 || function == 0x02 || function == 0x03 || function == 0x04)
            {
                byte[] countBytes = ReadSerialExact(1);
                bytes.Add(countBytes[0]);
                bytes.AddRange(ReadSerialExact(countBytes[0] + 2));
            }
            else if (function == 0x05 || function == 0x06 || function == 0x0F || function == 0x10)
            {
                bytes.AddRange(ReadSerialExact(6));
            }
            else
            {
                throw new ModbusCommException("收到无法识别的功能码：0x" + function.ToString("X2"));
            }

            byte[] frame = bytes.ToArray();
            ushort crc = ModbusCrc.Compute(frame, 0, frame.Length - 2);
            byte crcLow = (byte)(crc & 0xFF);
            byte crcHigh = (byte)(crc >> 8);
            if (crcLow != frame[frame.Length - 2] || crcHigh != frame[frame.Length - 1])
                throw new ModbusCommException("CRC 校验失败，收到：" + ModbusFormat.Hex(frame));

            return frame;
        }

        private byte[] ReceiveAsciiFrame(byte unitId)
        {
            List<byte> bytes = new List<byte>(32);
            for (int guard = 0; guard < 1024; guard++)
            {
                int value;
                try
                {
                    value = _serial.ReadByte();
                }
                catch (TimeoutException)
                {
                    throw new ModbusCommException(string.Format("ASCII 等待响应超时（{0} ms）。请检查站号、串口参数与接线。", _timeoutMs));
                }
                catch (InvalidOperationException ex)
                {
                    _lastTransportResetNeeded = true;
                    throw new ModbusCommException("串口已关闭：" + ex.Message, ex);
                }
                catch (IOException ex)
                {
                    _lastTransportResetNeeded = true;
                    throw new ModbusCommException("串口读取失败：" + ex.Message, ex);
                }
                if (value < 0) throw new ModbusCommException("串口未收到数据");
                bytes.Add((byte)value);
                if (value == '\n') break;
            }
            return bytes.ToArray();
        }

        private byte[] ReadSerialExact(int count)
        {
            byte[] buffer = new byte[count];
            int offset = 0;
            while (offset < count)
            {
                int read;
                try
                {
                    read = _serial.Read(buffer, offset, count - offset);
                }
                catch (TimeoutException)
                {
                    throw new ModbusCommException(string.Format("等待响应超时（{0} ms）。请检查站号、串口参数与接线。", _timeoutMs));
                }
                catch (InvalidOperationException ex)
                {
                    _lastTransportResetNeeded = true;
                    throw new ModbusCommException("串口已关闭：" + ex.Message, ex);
                }
                catch (IOException ex)
                {
                    _lastTransportResetNeeded = true;
                    throw new ModbusCommException("串口读取失败：" + ex.Message, ex);
                }
                if (read <= 0)
                    throw new ModbusCommException("串口未收到数据");
                offset += read;
            }
            return buffer;
        }

        // ---------------------------------------------------------------- 读取

        public bool[] ReadCoils(byte unitId, ushort startAddress, ushort count)
        {
            return ReadBits(unitId, 0x01, startAddress, count);
        }

        public bool[] ReadDiscreteInputs(byte unitId, ushort startAddress, ushort count)
        {
            return ReadBits(unitId, 0x02, startAddress, count);
        }

        public ushort[] ReadHoldingRegisters(byte unitId, ushort startAddress, ushort count)
        {
            return ReadRegisters(unitId, 0x03, startAddress, count);
        }

        public ushort[] ReadInputRegisters(byte unitId, ushort startAddress, ushort count)
        {
            return ReadRegisters(unitId, 0x04, startAddress, count);
        }

        private ushort[] ReadRegisters(byte unitId, byte function, ushort startAddress, ushort count)
        {
            if (count < 1 || count > 125)
                throw new ArgumentOutOfRangeException("count", "寄存器数量必须在 1..125 之间");
            CheckRange(startAddress, count);

            byte[] pdu = new byte[]
            {
                function,
                (byte)(startAddress >> 8), (byte)(startAddress & 0xFF),
                (byte)(count >> 8), (byte)(count & 0xFF)
            };
            string description = string.Format("{0} 站{1} 地址{2} 数量{3}",
                ModbusFormat.FunctionName(function), unitId, startAddress, count);
            byte[] response = Execute(unitId, pdu, description);

            int expectedBytes = count * 2;
            if (response.Length < 2 || response[1] != expectedBytes || response.Length != expectedBytes + 2)
                throw new ModbusCommException(string.Format("响应数据长度不符：期望 {0} 字节，实际 {1}（{2}）",
                    expectedBytes, response.Length >= 2 ? response[1] : -1, ModbusFormat.Hex(response)));

            ushort[] values = new ushort[count];
            for (int i = 0; i < count; i++)
                values[i] = (ushort)((response[2 + i * 2] << 8) | response[3 + i * 2]);
            return values;
        }

        private bool[] ReadBits(byte unitId, byte function, ushort startAddress, ushort count)
        {
            if (count < 1 || count > 2000)
                throw new ArgumentOutOfRangeException("count", "线圈/离散输入数量必须在 1..2000 之间");
            CheckRange(startAddress, count);

            byte[] pdu = new byte[]
            {
                function,
                (byte)(startAddress >> 8), (byte)(startAddress & 0xFF),
                (byte)(count >> 8), (byte)(count & 0xFF)
            };
            string description = string.Format("{0} 站{1} 地址{2} 数量{3}",
                ModbusFormat.FunctionName(function), unitId, startAddress, count);
            byte[] response = Execute(unitId, pdu, description);

            int expectedBytes = (count + 7) / 8;
            if (response.Length < 2 || response[1] != expectedBytes || response.Length != expectedBytes + 2)
                throw new ModbusCommException(string.Format("响应数据长度不符：期望 {0} 字节，实际 {1}（{2}）",
                    expectedBytes, response.Length >= 2 ? response[1] : -1, ModbusFormat.Hex(response)));

            bool[] values = new bool[count];
            for (int i = 0; i < count; i++)
                values[i] = ((response[2 + (i / 8)] >> (i % 8)) & 1) == 1;
            return values;
        }

        // ---------------------------------------------------------------- 写入

        public void WriteSingleCoil(byte unitId, ushort address, bool value)
        {
            CheckRange(address, 1);
            byte[] pdu = new byte[]
            {
                0x05,
                (byte)(address >> 8), (byte)(address & 0xFF),
                value ? (byte)0xFF : (byte)0x00, 0x00
            };
            byte[] response = Execute(unitId, pdu, string.Format("写单线圈 站{0} 地址{1} 值{2}", unitId, address, value ? 1 : 0));
            if (response.Length != 5 ||
                response[1] != pdu[1] || response[2] != pdu[2] ||
                response[3] != pdu[3] || response[4] != pdu[4])
                throw new ModbusCommException("写单线圈响应与请求不一致：" + ModbusFormat.Hex(response));
        }

        public void WriteSingleRegister(byte unitId, ushort address, ushort value)
        {
            CheckRange(address, 1);
            byte[] pdu = new byte[]
            {
                0x06,
                (byte)(address >> 8), (byte)(address & 0xFF),
                (byte)(value >> 8), (byte)(value & 0xFF)
            };
            byte[] response = Execute(unitId, pdu, string.Format("写单寄存器 站{0} 地址{1} 值{2}", unitId, address, value));
            if (response.Length != 5 ||
                response[1] != pdu[1] || response[2] != pdu[2] ||
                response[3] != pdu[3] || response[4] != pdu[4])
                throw new ModbusCommException("写单寄存器响应与请求不一致：" + ModbusFormat.Hex(response));
        }

        public void WriteMultipleRegisters(byte unitId, ushort startAddress, ushort[] values)
        {
            if (values == null) throw new ArgumentNullException("values");
            if (values.Length < 1 || values.Length > 123)
                throw new ArgumentOutOfRangeException("values", "一次写入寄存器数量必须在 1..123 之间");
            CheckRange(startAddress, values.Length);

            int byteCount = values.Length * 2;
            byte[] pdu = new byte[6 + byteCount];
            pdu[0] = 0x10;
            pdu[1] = (byte)(startAddress >> 8);
            pdu[2] = (byte)(startAddress & 0xFF);
            pdu[3] = (byte)(values.Length >> 8);
            pdu[4] = (byte)(values.Length & 0xFF);
            pdu[5] = (byte)byteCount;
            for (int i = 0; i < values.Length; i++)
            {
                pdu[6 + i * 2] = (byte)(values[i] >> 8);
                pdu[7 + i * 2] = (byte)(values[i] & 0xFF);
            }

            byte[] response = Execute(unitId, pdu, string.Format("写多寄存器 站{0} 地址{1} 数量{2}",
                unitId, startAddress, values.Length));
            if (response.Length != 5 ||
                response[1] != pdu[1] || response[2] != pdu[2] ||
                response[3] != pdu[3] || response[4] != pdu[4])
                throw new ModbusCommException("写多寄存器响应与请求不一致：" + ModbusFormat.Hex(response));
        }

        public void WriteMultipleCoils(byte unitId, ushort startAddress, bool[] values)
        {
            if (values == null) throw new ArgumentNullException("values");
            if (values.Length < 1 || values.Length > 1968)
                throw new ArgumentOutOfRangeException("values", "一次写入线圈数量必须在 1..1968 之间");
            CheckRange(startAddress, values.Length);

            int byteCount = (values.Length + 7) / 8;
            byte[] pdu = new byte[6 + byteCount];
            pdu[0] = 0x0F;
            pdu[1] = (byte)(startAddress >> 8);
            pdu[2] = (byte)(startAddress & 0xFF);
            pdu[3] = (byte)(values.Length >> 8);
            pdu[4] = (byte)(values.Length & 0xFF);
            pdu[5] = (byte)byteCount;
            for (int i = 0; i < values.Length; i++)
            {
                if (values[i])
                    pdu[6 + (i / 8)] |= (byte)(1 << (i % 8));
            }

            byte[] response = Execute(unitId, pdu, string.Format("写多线圈 站{0} 地址{1} 数量{2}",
                unitId, startAddress, values.Length));
            if (response.Length != 5 ||
                response[1] != pdu[1] || response[2] != pdu[2] ||
                response[3] != pdu[3] || response[4] != pdu[4])
                throw new ModbusCommException("写多线圈响应与请求不一致：" + ModbusFormat.Hex(response));
        }

        /// <summary>发送一帧原始字节并读取响应。appendCrc 仅在 RTU 模式下为报文追加 CRC16。</summary>
        public byte[] SendRaw(byte[] frame, bool appendCrc, int timeoutMs)
        {
            if (frame == null || frame.Length == 0) throw new ArgumentException("报文不能为空", "frame");
            if (frame.Length > 512) throw new ModbusCommException("报文过长（最多 512 字节）");
            timeoutMs = Math.Max(100, timeoutMs);

            lock (_sync)
            {
                if (!_open) throw new ModbusCommException("尚未连接设备");
                _lastTransportResetNeeded = false;
                EnsureTransportConnected();

                byte[] payload = frame;
                if (appendCrc && _mode == TransportMode.Rtu)
                {
                    payload = new byte[frame.Length + 2];
                    Array.Copy(frame, payload, frame.Length);
                    ushort crc = ModbusCrc.Compute(payload, 0, frame.Length);
                    payload[frame.Length] = (byte)(crc & 0xFF);
                    payload[frame.Length + 1] = (byte)(crc >> 8);
                }

                try
                {
                    if (_mode == TransportMode.Tcp) _stream.Write(payload, 0, payload.Length);
                    else if (_mode == TransportMode.Udp) _udp.Send(payload, payload.Length);
                    else
                    {
                        _serial.DiscardInBuffer();
                        _serial.Write(payload, 0, payload.Length);
                    }
                }
                catch (Exception ex)
                {
                    HandleTransportFailure(IsSendFailureFatal(ex));
                    throw new ModbusCommException("发送原始报文失败：" + ex.Message, ex);
                }

                RaiseFrame("TX", payload, "原始报文");

                byte[] response;
                try
                {
                    if (_mode == TransportMode.Tcp) response = ReadStreamAvailable(timeoutMs);
                    else if (_mode == TransportMode.Udp) response = ReceiveUdpAny(timeoutMs);
                    else response = ReadSerialAvailable(timeoutMs);
                }
                catch (Exception)
                {
                    HandleTransportFailure(_lastTransportResetNeeded);
                    throw;
                }

                if (response != null && response.Length > 0) RaiseFrame("RX", response, "原始报文");
                return response ?? new byte[0];
            }
        }

        private byte[] ReadStreamAvailable(int timeoutMs)
        {
            int oldTimeout = _stream.ReadTimeout;
            try
            {
                _stream.ReadTimeout = timeoutMs;
                byte[] buffer = new byte[1024];
                int first = _stream.Read(buffer, 0, 1);
                if (first <= 0)
                {
                    _lastTransportResetNeeded = true;
                    throw new ModbusCommException("连接已被对端关闭");
                }
                List<byte> bytes = new List<byte>(64);
                bytes.Add(buffer[0]);
                for (int round = 0; round < 50; round++)
                {
                    if (!_stream.DataAvailable)
                    {
                        Thread.Sleep(10);
                        if (!_stream.DataAvailable) break;
                    }
                    int read = _stream.Read(buffer, 0, buffer.Length);
                    if (read <= 0) break;
                    for (int i = 0; i < read; i++) bytes.Add(buffer[i]);
                }
                return bytes.ToArray();
            }
            catch (ModbusCommException)
            {
                throw;
            }
            catch (Exception ex)
            {
                if (IsTimeoutException(ex))
                    throw new ModbusCommException(string.Format("原始报文等待响应超时（{0} ms）", timeoutMs), ex);
                _lastTransportResetNeeded = true;
                throw new ModbusCommException("原始报文接收失败：" + ex.Message, ex);
            }
            finally
            {
                if (_stream != null)
                {
                    try { _stream.ReadTimeout = oldTimeout; } catch (Exception) { }
                }
            }
        }

        private byte[] ReceiveUdpAny(int timeoutMs)
        {
            try
            {
                _udp.Client.ReceiveTimeout = timeoutMs;
                IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                return _udp.Receive(ref remote);
            }
            catch (SocketException ex)
            {
                if (ex.SocketErrorCode == SocketError.TimedOut)
                    throw new ModbusCommException(string.Format("原始报文等待 UDP 响应超时（{0} ms）", timeoutMs), ex);
                throw new ModbusCommException("原始报文 UDP 接收失败：" + ex.Message, ex);
            }
        }

        private byte[] ReadSerialAvailable(int timeoutMs)
        {
            int oldTimeout = _serial.ReadTimeout;
            try
            {
                _serial.ReadTimeout = timeoutMs;
                int first = _serial.ReadByte();
                if (first < 0) return new byte[0];
                List<byte> bytes = new List<byte>(64);
                bytes.Add((byte)first);
                for (int round = 0; round < 50; round++)
                {
                    if (_serial.BytesToRead == 0)
                    {
                        Thread.Sleep(10);
                        if (_serial.BytesToRead == 0) break;
                    }
                    int available = _serial.BytesToRead;
                    byte[] buffer = new byte[available];
                    int read = _serial.Read(buffer, 0, available);
                    for (int i = 0; i < read; i++) bytes.Add(buffer[i]);
                }
                return bytes.ToArray();
            }
            catch (TimeoutException ex)
            {
                throw new ModbusCommException(string.Format("原始报文等待响应超时（{0} ms）", timeoutMs), ex);
            }
            catch (InvalidOperationException ex)
            {
                _lastTransportResetNeeded = true;
                throw new ModbusCommException("串口已关闭：" + ex.Message, ex);
            }
            catch (IOException ex)
            {
                _lastTransportResetNeeded = true;
                throw new ModbusCommException("原始报文接收失败：" + ex.Message, ex);
            }
            finally
            {
                if (_serial != null)
                {
                    try { _serial.ReadTimeout = oldTimeout; } catch (Exception) { }
                }
            }
        }

        private static void CheckRange(int startAddress, int count)
        {
            if (startAddress < 0 || startAddress > 65535)
                throw new ArgumentOutOfRangeException("startAddress", "起始地址必须在 0..65535 之间");
            if (count < 1 || (long)startAddress + count > 65536)
                throw new ArgumentOutOfRangeException("count", "起始地址 + 数量超出 0..65535 范围");
        }

        public void Dispose()
        {
            Close();
        }
    }
}
