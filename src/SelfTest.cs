using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace ModbusPoll
{
    /// <summary>协议与链路自检：不依赖界面，可在命令行运行（--selftest）。</summary>
    public static class SelfTest
    {
        private static readonly StringBuilder Log = new StringBuilder();
        private static int _pass;
        private static int _fail;

        public static int Run(string directory)
        {
            _pass = 0;
            _fail = 0;
            WriteLine("Modbus Poll 自检开始：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            WriteLine("运行目录：" + directory);

            TestCrc();
            TestAddressParsing();
            TestFloat();
            TestWordOrders();
            TestAsciiFrame();
            TestTcpRoundTrip();
            TestUdpRoundTrip();
            TestSlaveException();
            TestKeepAliveAndReconnect();

            WriteLine("");
            WriteLine(string.Format("结果：通过 {0} 项，失败 {1} 项", _pass, _fail));

            string path = Path.Combine(directory, "selftest.log");
            try
            {
                File.WriteAllText(path, Log.ToString(), Encoding.UTF8);
            }
            catch (Exception ex)
            {
                Console.WriteLine("写入日志失败：" + ex.Message);
            }

            Console.WriteLine(Log.ToString());
            return _fail == 0 ? 0 : 1;
        }

        private static void WriteLine(string line)
        {
            Log.AppendLine(line);
        }

        private static void Check(string name, bool condition, string detail)
        {
            if (condition)
            {
                _pass++;
                WriteLine("[PASS] " + name + (string.IsNullOrEmpty(detail) ? "" : "  " + detail));
            }
            else
            {
                _fail++;
                WriteLine("[FAIL] " + name + (string.IsNullOrEmpty(detail) ? "" : "  " + detail));
            }
        }

        private static void TestCrc()
        {
            WriteLine("");
            WriteLine("— 1. CRC16 校验 —");
            byte[] request = new byte[] { 0x01, 0x03, 0x00, 0x00, 0x00, 0x0A };
            ushort crc = ModbusCrc.Compute(request);
            Check("CRC16(01 03 00 00 00 0A) == 0xCDC5", crc == 0xCDC5,
                string.Format("实际 0x{0:X4}", crc));

            byte[] frame = ModbusMaster.BuildRtuFrame(1, new byte[] { 0x03, 0x00, 0x00, 0x00, 0x0A });
            Check("RTU 帧拼接", ModbusFormat.Hex(frame) == "01 03 00 00 00 0A C5 CD",
                ModbusFormat.Hex(frame));

            byte[] another = new byte[] { 0x11, 0x03, 0x00, 0x6B, 0x00, 0x03 };
            byte[] anotherFrame = ModbusMaster.BuildRtuFrame(0x11,
                new byte[] { 0x03, 0x00, 0x6B, 0x00, 0x03 });
            Check("CRC16 与帧尾一致", ModbusCrc.Compute(another) == (ushort)(anotherFrame[6] | (anotherFrame[7] << 8)),
                ModbusFormat.Hex(anotherFrame));
        }

        private static void TestAddressParsing()
        {
            WriteLine("");
            WriteLine("— 2. 地址解析 —");
            ushort address;
            string error;

            Check("40001 → 保持寄存器偏移 0",
                AddressCodec.TryParseAddress("40001", BlockFunction.HoldingRegisters, out address, out error) && address == 0,
                "结果 " + address);
            Check("40100 → 偏移 99",
                AddressCodec.TryParseAddress("40100", BlockFunction.HoldingRegisters, out address, out error) && address == 99,
                "结果 " + address);
            Check("30005 → 输入寄存器偏移 4",
                AddressCodec.TryParseAddress("30005", BlockFunction.InputRegisters, out address, out error) && address == 4,
                "结果 " + address);
            Check("00010 → 线圈偏移 9",
                AddressCodec.TryParseAddress("00010", BlockFunction.Coils, out address, out error) && address == 9,
                "结果 " + address);
            Check("10003 → 离散输入偏移 2",
                AddressCodec.TryParseAddress("10003", BlockFunction.DiscreteInputs, out address, out error) && address == 2,
                "结果 " + address);
            Check("0x0010 → 偏移 16",
                AddressCodec.TryParseAddress("0x0010", BlockFunction.HoldingRegisters, out address, out error) && address == 16,
                "结果 " + address);
            Check("40001 用于线圈时报错",
                !AddressCodec.TryParseAddress("40001", BlockFunction.Coils, out address, out error) && !string.IsNullOrEmpty(error),
                error);
            Check("显示地址往返一致",
                AddressCodec.ToDisplayAddress(BlockFunction.HoldingRegisters, 65535) == "105536",
                AddressCodec.ToDisplayAddress(BlockFunction.HoldingRegisters, 65535));

            ushort[] values;
            Check("数值解析 10 0x20 -1",
                AddressCodec.TryParseRegisterValues("10 0x20 -1", out values, out error) && values.Length == 3
                && values[0] == 10 && values[1] == 32 && values[2] == 65535,
                error);
        }

        private static void TestFloat()
        {
            WriteLine("");
            WriteLine("— 3. 浮点换算 —");
            ushort[] pair = AddressCodec.ParseFloatPair(3.14159f, false);
            Check("3.14159f → 0x4049,0x0FD0",
                pair[0] == 0x4049 && pair[1] == 0x0FD0,
                string.Format("0x{0:X4},0x{1:X4}", pair[0], pair[1]));
            string text = AddressCodec.FormatFloat(pair[0], pair[1], false);
            Check("浮点回读 ≈ 3.14159", text.StartsWith("3.14159"), text);

            ushort[] cdab = AddressCodec.ParseFloatPair(3.14159f, true);
            Check("CDAB 顺序交换", cdab[0] == 0x0FD0 && cdab[1] == 0x4049,
                string.Format("0x{0:X4},0x{1:X4}", cdab[0], cdab[1]));
        }

        private static void TestWordOrders()
        {
            WriteLine("");
            WriteLine("— 3.1 32/64 位字序 —");
            for (int order = 0; order < 4; order++)
            {
                ushort[] words = WordOrders.Encode32(0x12345678, order);
                uint decoded = WordOrders.Decode32(words[0], words[1], order);
                Check("32 位往返 " + WordOrders.Label(4, order), decoded == 0x12345678,
                    string.Format("0x{0:X4} 0x{1:X4} → 0x{2:X8}", words[0], words[1], decoded));

                ushort[] wide = WordOrders.Encode64(0x0123456789ABCDEFUL, order);
                ulong wideValue = WordOrders.Decode64(wide[0], wide[1], wide[2], wide[3], order);
                Check("64 位往返 " + WordOrders.Label(8, order), wideValue == 0x0123456789ABCDEFUL,
                    string.Format("0x{0:X16}", wideValue));
            }

            Check("字序标签数量", WordOrders.GetLabels(4).Length == 4 && WordOrders.GetLabels(8).Length == 4,
                WordOrders.Label(4, 0) + " / " + WordOrders.Label(8, 0));
        }

        private static void TestAsciiFrame()
        {
            WriteLine("");
            WriteLine("— 3.2 ASCII 帧与 LRC —");
            byte[] frame = ModbusMaster.BuildAsciiFrame(1, new byte[] { 0x03, 0x00, 0x00, 0x00, 0x0A });
            string text = Encoding.ASCII.GetString(frame);
            Check("ASCII 帧格式与 LRC", text == ":01030000000AF2\r\n", text.Replace("\r", "\\r").Replace("\n", "\\n"));

            byte lrc = ModbusMaster.ComputeLrc(new byte[] { 0x01, 0x03, 0x00, 0x00, 0x00, 0x0A }, 0, 6);
            Check("LRC 计算 0xF2", lrc == 0xF2, string.Format("0x{0:X2}", lrc));

            byte[] readFrame = ModbusMaster.BuildAsciiFrame(0x11, new byte[] { 0x03, 0x00, 0x6B, 0x00, 0x03 });
            Check("ASCII 站号 0x11", Encoding.ASCII.GetString(readFrame).StartsWith(":1103006B0003"),
                Encoding.ASCII.GetString(readFrame));
        }

        private static void TestUdpRoundTrip()
        {
            WriteLine("");
            WriteLine("— 4.1 UDP 链路往返（本地 UDP 从站） —");
            int port = 15023;
            UdpClient server = null;
            try
            {
                server = new UdpClient(new IPEndPoint(IPAddress.Loopback, port));
                server.Client.ReceiveTimeout = 2000;
                UdpClient serverRef = server;
                Thread responder = new Thread(delegate ()
                {
                    try
                    {
                        IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                        byte[] request = serverRef.Receive(ref remote);
                        if (request.Length < 12 || request[7] != 0x03) return;
                        int quantity = (request[10] << 8) | request[11];
                        int length = 3 + quantity * 2;
                        byte[] response = new byte[6 + length];
                        response[0] = request[0];
                        response[1] = request[1];
                        response[2] = 0;
                        response[3] = 0;
                        response[4] = (byte)(length >> 8);
                        response[5] = (byte)length;
                        response[6] = request[6];
                        response[7] = 0x03;
                        response[8] = (byte)(quantity * 2);
                        for (int i = 0; i < quantity; i++)
                        {
                            response[9 + i * 2] = 0x00;
                            response[10 + i * 2] = (byte)(0x11 + i);
                        }
                        serverRef.Send(response, response.Length, remote);
                    }
                    catch (Exception) { }
                });
                responder.IsBackground = true;
                responder.Start();

                using (ModbusMaster master = new ModbusMaster())
                {
                    master.ConnectUdp("127.0.0.1", port, 1000);
                    ushort[] values = master.ReadHoldingRegisters(1, 0, 2);
                    Check("UDP 读保持寄存器", values.Length == 2 && values[0] == 0x0011 && values[1] == 0x0012,
                        string.Format("0x{0:X4},0x{1:X4}", values[0], values[1]));
                    master.Close();
                }
            }
            catch (Exception ex)
            {
                Check("UDP 链路往返", false, ex.GetType().Name + ": " + ex.Message);
            }
            finally
            {
                if (server != null) server.Close();
            }
        }

        private static void TestTcpRoundTrip()
        {
            WriteLine("");
            WriteLine("— 4. TCP 链路往返（内置模拟从站） —");
            int port = 15021;
            using (SimulatedSlave slave = new SimulatedSlave(port, 1))
            using (ModbusMaster master = new ModbusMaster())
            {
                try
                {
                    slave.Start();
                    Thread.Sleep(150);
                    master.ConnectTcp("127.0.0.1", port, 1000);
                    Check("建立 TCP 连接", master.IsOpen, master.EndpointDescription);

                    int tx = 0;
                    int rx = 0;
                    master.FrameLogged += delegate (object sender, FrameEventArgs e)
                    {
                        if (e.Direction == "TX") tx++; else rx++;
                    };

                    master.WriteSingleRegister(1, 100, 0xBEEF);
                    ushort[] read = master.ReadHoldingRegisters(1, 100, 2);
                    Check("写单寄存器 + 读保持寄存器", read[0] == 0xBEEF && read.Length == 2,
                        string.Format("0x{0:X4},0x{1:X4}", read[0], read[1]));

                    master.WriteMultipleRegisters(1, 200, new ushort[] { 1, 2, 3 });
                    read = master.ReadHoldingRegisters(1, 200, 3);
                    Check("写多寄存器", read[0] == 1 && read[1] == 2 && read[2] == 3,
                        string.Format("{0},{1},{2}", read[0], read[1], read[2]));

                    master.WriteSingleCoil(1, 10, true);
                    bool[] bits = master.ReadCoils(1, 10, 2);
                    Check("写单线圈 + 读线圈", bits[0] && !bits[1],
                        string.Format("{0},{1}", bits[0], bits[1]));

                    master.WriteMultipleCoils(1, 20, new bool[] { true, false, true, true });
                    bits = master.ReadCoils(1, 20, 4);
                    Check("写多线圈", bits[0] && !bits[1] && bits[2] && bits[3],
                        string.Format("{0},{1},{2},{3}", bits[0], bits[1], bits[2], bits[3]));

                    ushort[] input = master.ReadInputRegisters(1, 0, 1);
                    Check("读输入寄存器", input.Length == 1 && input[0] >= 100, input[0].ToString());

                    byte[] rawRequest = ModbusMaster.WrapTcpFrame(
                        new byte[] { 0x01, 0x03, 0x00, 0x00, 0x00, 0x02 }, 1);
                    byte[] rawResponse = master.SendRaw(rawRequest, false, 1000);
                    Check("原始报文：直接发送并接收响应",
                        rawResponse != null && rawResponse.Length == 13 && rawResponse[7] == 0x03 && rawResponse[8] == 0x04,
                        rawResponse == null ? "(空)" : ModbusFormat.Hex(rawResponse));

                    Check("报文监听 TX/RX 均产生", tx >= 5 && rx >= 5, string.Format("TX {0} / RX {1}", tx, rx));
                }
                catch (Exception ex)
                {
                    Check("TCP 链路往返", false, ex.GetType().Name + ": " + ex.Message);
                }
                finally
                {
                    master.Close();
                    slave.Dispose();
                }
            }
        }

        private static void TestSlaveException()
        {
            WriteLine("");
            WriteLine("— 5. 从站异常响应 —");
            int port = 15022;
            using (SimulatedSlave slave = new SimulatedSlave(port, 1))
            using (ModbusMaster master = new ModbusMaster())
            {
                try
                {
                    slave.Start();
                    Thread.Sleep(150);
                    master.ConnectTcp("127.0.0.1", port, 1000);
                    bool caught = false;
                    byte code = 0;
                    try
                    {
                        master.ReadHoldingRegisters(1, 990, 30);
                    }
                    catch (ModbusSlaveException ex)
                    {
                        caught = true;
                        code = ex.ExceptionCode;
                        WriteLine("  捕获异常：" + ex.Message);
                    }
                    Check("越界地址返回异常码 02", caught && code == 0x02, "异常码 " + code);
                }
                catch (Exception ex)
                {
                    Check("从站异常响应", false, ex.GetType().Name + ": " + ex.Message);
                }
                finally
                {
                    master.Close();
                    slave.Dispose();
                }
            }
        }

        private static void TestKeepAliveAndReconnect()
        {
            WriteLine("");
            WriteLine("— 6. 发送/接收失败保持连接与自动重连 —");

            Check("AppConfig 默认 CloseOnError == false", !new AppConfig().CloseOnError, "");
            using (ModbusMaster defaultMaster = new ModbusMaster())
            {
                Check("ModbusMaster 默认 CloseOnError == false", !defaultMaster.CloseOnError, "");
            }

            // TCP：超时保持同一连接；对端断开后保持 IsOpen=true 并自动重连
            TcpListener listener = null;
            try
            {
                listener = new TcpListener(IPAddress.Loopback, 0);
                listener.Start();
                int port = ((IPEndPoint)listener.LocalEndpoint).Port;
                int acceptCount = 0;

                Thread server = new Thread(delegate ()
                {
                    try
                    {
                        // 连接 1：第 1 次读故意静默触发超时；第 2 次读正常响应；随后主动关闭连接
                        using (TcpClient c1 = listener.AcceptTcpClient())
                        {
                            Interlocked.Increment(ref acceptCount);
                            NetworkStream s1 = c1.GetStream();
                            s1.ReadTimeout = 2000;
                            byte[] req1 = ReadExactForTest(s1, 12);
                            if (req1 == null) return;
                            // 故意不回复 req1，等待主站超时后再读下一条请求
                            byte[] req2 = ReadExactForTest(s1, 12);
                            if (req2 == null) return;
                            byte[] resp2 = BuildReadHoldingRespForTest(req2, 0x1234);
                            s1.Write(resp2, 0, resp2.Length);
                        }

                        // 连接 2：正常响应 1 次，然后主动断开，测试 SendRaw 失败后自动重连
                        using (TcpClient c2 = listener.AcceptTcpClient())
                        {
                            Interlocked.Increment(ref acceptCount);
                            NetworkStream s2 = c2.GetStream();
                            s2.ReadTimeout = 2000;
                            byte[] req3 = ReadExactForTest(s2, 12);
                            if (req3 == null) return;
                            byte[] resp3 = BuildReadHoldingRespForTest(req3, 0x5678);
                            s2.Write(resp3, 0, resp3.Length);
                        }

                        // 连接 3：响应 SendRaw
                        using (TcpClient c3 = listener.AcceptTcpClient())
                        {
                            Interlocked.Increment(ref acceptCount);
                            NetworkStream s3 = c3.GetStream();
                            s3.ReadTimeout = 2000;
                            byte[] req4 = ReadExactForTest(s3, 12);
                            if (req4 == null) return;
                            byte[] resp4 = BuildReadHoldingRespForTest(req4, 0x9ABC);
                            s3.Write(resp4, 0, resp4.Length);
                        }
                    }
                    catch (Exception) { }
                });
                server.IsBackground = true;
                server.Start();

                using (ModbusMaster master = new ModbusMaster())
                {
                    master.ConnectTcp("127.0.0.1", port, 250);

                    bool timeoutCaught = false;
                    try { master.ReadHoldingRegisters(1, 0, 1); }
                    catch (ModbusCommException) { timeoutCaught = true; }
                    Check("TCP 超时抛出异常且保持连接", timeoutCaught && master.IsOpen,
                        "IsOpen=" + master.IsOpen);

                    ushort[] r2 = master.ReadHoldingRegisters(1, 0, 1);
                    Check("TCP 超时后复用原连接读取成功",
                        r2.Length == 1 && r2[0] == 0x1234 && Thread.VolatileRead(ref acceptCount) == 1,
                        string.Format("值 0x{0:X4}，连接次数 {1}", r2[0], Thread.VolatileRead(ref acceptCount)));

                    Thread.Sleep(50);
                    bool dropCaught = false;
                    try { master.ReadHoldingRegisters(1, 0, 1); }
                    catch (ModbusCommException) { dropCaught = true; }
                    Check("TCP 对端断开后抛出异常且不掉线", dropCaught && master.IsOpen,
                        "IsOpen=" + master.IsOpen);

                    ushort[] r3 = master.ReadHoldingRegisters(1, 0, 1);
                    Check("TCP 下次请求自动重连成功",
                        r3.Length == 1 && r3[0] == 0x5678 && Thread.VolatileRead(ref acceptCount) == 2,
                        string.Format("值 0x{0:X4}，连接次数 {1}", r3[0], Thread.VolatileRead(ref acceptCount)));

                    Thread.Sleep(50);
                    byte[] rawReq = ModbusMaster.WrapTcpFrame(new byte[] { 0x01, 0x03, 0x00, 0x00, 0x00, 0x01 }, 1);
                    bool rawDropCaught = false;
                    try { master.SendRaw(rawReq, false, 250); }
                    catch (ModbusCommException) { rawDropCaught = true; }
                    Check("SendRaw 对端断开后抛出异常且不掉线", rawDropCaught && master.IsOpen,
                        "IsOpen=" + master.IsOpen);

                    byte[] rawResp = master.SendRaw(rawReq, false, 250);
                    ushort rawVal = rawResp.Length >= 11 ? (ushort)((rawResp[9] << 8) | rawResp[10]) : (ushort)0;
                    Check("SendRaw 下次发送自动重连成功",
                        rawResp.Length == 11 && rawVal == 0x9ABC && Thread.VolatileRead(ref acceptCount) == 3,
                        string.Format("值 0x{0:X4}，连接次数 {1}", rawVal, Thread.VolatileRead(ref acceptCount)));
                }
            }
            catch (Exception ex)
            {
                Check("TCP 保持连接与自动重连", false, ex.GetType().Name + ": " + ex.Message);
            }
            finally
            {
                if (listener != null) listener.Stop();
            }

            // UDP：超时保持连接，后续响应正常
            UdpClient udpServer = null;
            try
            {
                udpServer = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
                udpServer.Client.ReceiveTimeout = 2000;
                int udpPort = ((IPEndPoint)udpServer.Client.LocalEndPoint).Port;
                UdpClient udpRef = udpServer;
                Thread udpThread = new Thread(delegate ()
                {
                    try
                    {
                        IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                        // 第 1 包故意忽略
                        udpRef.Receive(ref remote);
                        // 第 2 包正常回复
                        byte[] req = udpRef.Receive(ref remote);
                        byte[] resp = BuildReadHoldingRespForTest(req, 0x4321);
                        udpRef.Send(resp, resp.Length, remote);
                    }
                    catch (Exception) { }
                });
                udpThread.IsBackground = true;
                udpThread.Start();

                using (ModbusMaster master = new ModbusMaster())
                {
                    master.ConnectUdp("127.0.0.1", udpPort, 200);
                    bool udpTimeout = false;
                    try { master.ReadHoldingRegisters(1, 0, 1); }
                    catch (ModbusCommException) { udpTimeout = true; }
                    Check("UDP 超时抛出异常且保持连接", udpTimeout && master.IsOpen,
                        "IsOpen=" + master.IsOpen);

                    ushort[] values = master.ReadHoldingRegisters(1, 0, 1);
                    Check("UDP 超时后继续读取成功", values.Length == 1 && values[0] == 0x4321,
                        values.Length == 1 ? string.Format("0x{0:X4}", values[0]) : "(空)");
                }
            }
            catch (Exception ex)
            {
                Check("UDP 超时保持连接", false, ex.GetType().Name + ": " + ex.Message);
            }
            finally
            {
                if (udpServer != null) udpServer.Close();
            }

            // 显式开启 CloseOnError = true 时仍按原契约断连
            TcpListener compatListener = null;
            try
            {
                compatListener = new TcpListener(IPAddress.Loopback, 0);
                compatListener.Start();
                int port = ((IPEndPoint)compatListener.LocalEndpoint).Port;
                Thread compatThread = new Thread(delegate ()
                {
                    try
                    {
                        using (TcpClient c = compatListener.AcceptTcpClient())
                        {
                            Thread.Sleep(500);
                        }
                    }
                    catch (Exception) { }
                });
                compatThread.IsBackground = true;
                compatThread.Start();

                using (ModbusMaster master = new ModbusMaster())
                {
                    master.CloseOnError = true;
                    master.ConnectTcp("127.0.0.1", port, 200);
                    bool errCaught = false;
                    try { master.ReadHoldingRegisters(1, 0, 1); }
                    catch (ModbusCommException) { errCaught = true; }
                    Check("显式 CloseOnError=true 仍可断开", errCaught && !master.IsOpen,
                        "IsOpen=" + master.IsOpen);
                }
            }
            catch (Exception ex)
            {
                Check("显式 CloseOnError=true 兼容性", false, ex.GetType().Name + ": " + ex.Message);
            }
            finally
            {
                if (compatListener != null) compatListener.Stop();
            }
        }

        private static byte[] ReadExactForTest(NetworkStream stream, int count)
        {
            byte[] buf = new byte[count];
            int offset = 0;
            while (offset < count)
            {
                int n = stream.Read(buf, offset, count - offset);
                if (n <= 0) return null;
                offset += n;
            }
            return buf;
        }

        private static byte[] BuildReadHoldingRespForTest(byte[] req, ushort value)
        {
            return new byte[]
            {
                req[0], req[1], 0, 0, 0, 5,
                req[6], 0x03, 0x02,
                (byte)(value >> 8), (byte)(value & 0xFF)
            };
        }
    }
}
