using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace ModbusPoll
{
    /// <summary>演示用模拟从站（Modbus TCP），无需真实设备即可体验全部功能。</summary>
    public sealed class SimulatedSlave : IDisposable
    {
        private readonly object _sync = new object();
        private readonly ushort[] _holding = new ushort[1000];
        private readonly ushort[] _input = new ushort[1000];
        private readonly bool[] _coils = new bool[1000];
        private readonly bool[] _discrete = new bool[1000];

        private TcpListener _listener;
        private Thread _acceptThread;
        private volatile bool _running;
        private int _counter;
        private DateTime _startTime = DateTime.Now;

        public int Port { get; private set; }
        public byte UnitId { get; private set; }
        private int _servedRequests;
        public int ServedRequests { get { return _servedRequests; } }
        public bool IsRunning { get { return _running; } }

        public SimulatedSlave(int port, byte unitId)
        {
            Port = port;
            UnitId = unitId;
            PopulateDemoData();
        }

        private void PopulateDemoData()
        {
            _holding[0] = 0x1234;
            _holding[1] = 0x5678;
            _holding[3] = 0;
            _holding[10] = 0x4049;
            _holding[11] = 0x0FDB; // 3.14159f (ABCD 顺序)
            _holding[20] = 0;
            for (int i = 0; i < 8; i++)
                _coils[i] = (i % 2) == 0;
            for (int i = 0; i < 8; i++)
                _discrete[i] = (i % 3) == 0;
            _input[0] = 100;
        }

        public void Start()
        {
            lock (_sync)
            {
                if (_running) return;
                _listener = new TcpListener(IPAddress.Loopback, Port);
                _listener.Start(8);
                _running = true;
                _acceptThread = new Thread(AcceptLoop);
                _acceptThread.IsBackground = true;
                _acceptThread.Name = "SimulatedSlave";
                _acceptThread.Start();
            }
        }

        private void AcceptLoop()
        {
            while (_running)
            {
                TcpClient client = null;
                try
                {
                    client = _listener.AcceptTcpClient();
                }
                catch (Exception)
                {
                    if (!_running) return;
                    continue;
                }

                TcpClient captured = client;
                Thread worker = new Thread(delegate () { ServeClient(captured); });
                worker.IsBackground = true;
                worker.Name = "SimulatedSlaveSession";
                worker.Start();
            }
        }

        private void ServeClient(TcpClient client)
        {
            using (client)
            {
                client.NoDelay = true;
                NetworkStream stream = client.GetStream();
                byte[] header = new byte[7];
                try
                {
                    while (_running)
                    {
                        if (!ReadExactly(stream, header, 7)) return;

                        int length = (header[4] << 8) | header[5];
                        if (length < 2 || length > 260)
                            return;
                        byte[] body = new byte[length - 1];
                        if (!ReadExactly(stream, body, body.Length)) return;

                        byte unit = header[6];
                        byte function = body[0];

                        // 用单调计数器驱动演示数据的实时变化
                        int tick = Interlocked.Increment(ref _counter);
                        _holding[0] = (ushort)(0x1234 + (tick % 100));
                        _holding[1] = (ushort)(DateTime.Now - _startTime).TotalSeconds;
                        _holding[2] = (ushort)(short)(1000 + 500 * Math.Sin(tick * 0.2));
                        _holding[20] = (ushort)tick;
                        _input[0] = (ushort)(100 + (tick % 50));

                        byte[] responsePdu = Process(unit, body);
                        if (responsePdu == null)
                            continue;

                        byte[] response = new byte[7 + responsePdu.Length];
                        response[0] = header[0];
                        response[1] = header[1];
                        response[2] = 0;
                        response[3] = 0;
                        int responseLength = responsePdu.Length + 1;
                        response[4] = (byte)(responseLength >> 8);
                        response[5] = (byte)(responseLength & 0xFF);
                        response[6] = unit;
                        Buffer.BlockCopy(responsePdu, 0, response, 7, responsePdu.Length);

                        stream.Write(response, 0, response.Length);
                        Interlocked.Increment(ref _servedRequests);
                    }
                }
                catch (Exception)
                {
                    // 演示从站：连接异常直接结束会话
                }
            }
        }

        private static bool ReadExactly(NetworkStream stream, byte[] buffer, int count)
        {
            int offset = 0;
            while (offset < count)
            {
                int read = stream.Read(buffer, offset, count - offset);
                if (read <= 0) return false;
                offset += read;
            }
            return true;
        }

        private byte[] Process(byte unit, byte[] pdu)
        {
            byte function = pdu[0];
            if (unit != UnitId && unit != 0xFF)
                return null; // 非本站报文，忽略，模拟总线上其他站

            try
            {
                if ((function & 0x80) != 0)
                    throw new SlaveException(0x01);

                switch (function)
                {
                    case 0x01:
                        return ReadBits(pdu, _coils);
                    case 0x02:
                        return ReadBits(pdu, _discrete);
                    case 0x03:
                        return ReadRegisters(pdu, _holding);
                    case 0x04:
                        return ReadRegisters(pdu, _input);
                    case 0x05:
                        return WriteCoil(pdu);
                    case 0x06:
                        return WriteRegister(pdu);
                    case 0x0F:
                        return WriteCoils(pdu);
                    case 0x10:
                        return WriteRegisters(pdu);
                    default:
                        throw new SlaveException(0x01);
                }
            }
            catch (SlaveException ex)
            {
                return new byte[] { (byte)(function | 0x80), ex.Code };
            }
        }

        private static int ReadAddress(byte[] pdu)
        {
            if (pdu.Length < 5) throw new SlaveException(0x03);
            return (pdu[1] << 8) | pdu[2];
        }

        private static int ReadCount(byte[] pdu)
        {
            if (pdu.Length < 5) throw new SlaveException(0x03);
            int count = (pdu[3] << 8) | pdu[4];
            if (count < 1) throw new SlaveException(0x03);
            return count;
        }

        private byte[] ReadBits(byte[] pdu, bool[] source)
        {
            int address = ReadAddress(pdu);
            int count = ReadCount(pdu);
            if (count > 2000) throw new SlaveException(0x03);
            if (address + count > source.Length) throw new SlaveException(0x02);

            int byteCount = (count + 7) / 8;
            byte[] response = new byte[2 + byteCount];
            response[0] = pdu[0];
            response[1] = (byte)byteCount;
            for (int i = 0; i < count; i++)
            {
                if (source[address + i])
                    response[2 + (i / 8)] |= (byte)(1 << (i % 8));
            }
            return response;
        }

        private byte[] ReadRegisters(byte[] pdu, ushort[] source)
        {
            int address = ReadAddress(pdu);
            int count = ReadCount(pdu);
            if (count > 125) throw new SlaveException(0x03);
            if (address + count > source.Length) throw new SlaveException(0x02);

            byte[] response = new byte[2 + count * 2];
            response[0] = pdu[0];
            response[1] = (byte)(count * 2);
            for (int i = 0; i < count; i++)
            {
                response[2 + i * 2] = (byte)(source[address + i] >> 8);
                response[3 + i * 2] = (byte)(source[address + i] & 0xFF);
            }
            return response;
        }

        private byte[] WriteCoil(byte[] pdu)
        {
            int address = ReadAddress(pdu);
            if (address >= _coils.Length) throw new SlaveException(0x02);
            if (pdu.Length < 5) throw new SlaveException(0x03);
            int value = (pdu[3] << 8) | pdu[4];
            if (value != 0xFF00 && value != 0x0000) throw new SlaveException(0x03);
            _coils[address] = value == 0xFF00;
            return new byte[] { pdu[0], pdu[1], pdu[2], pdu[3], pdu[4] };
        }

        private byte[] WriteRegister(byte[] pdu)
        {
            int address = ReadAddress(pdu);
            if (address >= _holding.Length) throw new SlaveException(0x02);
            if (pdu.Length < 5) throw new SlaveException(0x03);
            _holding[address] = (ushort)((pdu[3] << 8) | pdu[4]);
            return new byte[] { pdu[0], pdu[1], pdu[2], pdu[3], pdu[4] };
        }

        private byte[] WriteCoils(byte[] pdu)
        {
            int address = ReadAddress(pdu);
            int count = ReadCount(pdu);
            if (count > 1968) throw new SlaveException(0x03);
            if (address + count > _coils.Length) throw new SlaveException(0x02);
            if (pdu.Length < 6) throw new SlaveException(0x03);
            int byteCount = pdu[5];
            if (pdu.Length < 6 + byteCount) throw new SlaveException(0x03);

            for (int i = 0; i < count; i++)
                _coils[address + i] = ((pdu[6 + (i / 8)] >> (i % 8)) & 1) == 1;

            return new byte[] { pdu[0], pdu[1], pdu[2], pdu[3], pdu[4] };
        }

        private byte[] WriteRegisters(byte[] pdu)
        {
            int address = ReadAddress(pdu);
            int count = ReadCount(pdu);
            if (count > 123) throw new SlaveException(0x03);
            if (address + count > _holding.Length) throw new SlaveException(0x02);
            if (pdu.Length < 6) throw new SlaveException(0x03);
            int byteCount = pdu[5];
            if (pdu.Length < 6 + byteCount || byteCount < count * 2) throw new SlaveException(0x03);

            for (int i = 0; i < count; i++)
                _holding[address + i] = (ushort)((pdu[6 + i * 2] << 8) | pdu[7 + i * 2]);

            return new byte[] { pdu[0], pdu[1], pdu[2], pdu[3], pdu[4] };
        }

        private sealed class SlaveException : Exception
        {
            public byte Code { get; private set; }
            public SlaveException(byte code) { Code = code; }
        }

        public void Dispose()
        {
            _running = false;
            try
            {
                if (_listener != null) _listener.Stop();
            }
            catch (Exception) { }
            try
            {
                if (_acceptThread != null && !_acceptThread.Join(500))
                    _acceptThread.Abort();
            }
            catch (Exception) { }
        }
    }
}
