using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml.Serialization;

namespace ModbusPoll
{
    public enum BlockFunction
    {
        Coils = 1,
        DiscreteInputs = 2,
        HoldingRegisters = 3,
        InputRegisters = 4
    }

    /// <summary>一个轮询块（一行）。</summary>
    public sealed class PollBlock
    {
        public bool Enabled { get; set; }
        public string Name { get; set; }
        public byte UnitId { get; set; }
        public BlockFunction Function { get; set; }
        public ushort StartAddress { get; set; }
        public ushort Quantity { get; set; }
        public int PeriodMs { get; set; }

        [XmlIgnore]
        public DateTime LastPoll { get; set; }
        [XmlIgnore]
        public string LastError { get; set; }
        [XmlIgnore]
        public ushort[] LastRegisters { get; set; }
        [XmlIgnore]
        public bool[] LastBits { get; set; }
        [XmlIgnore]
        public DateTime NextDue { get; set; }

        public PollBlock()
        {
            Name = "保持寄存器";
            UnitId = 1;
            Function = BlockFunction.HoldingRegisters;
            StartAddress = 0;
            Quantity = 10;
            PeriodMs = 1000;
            Enabled = true;
        }

        public bool IsRegisterBlock
        {
            get { return Function == BlockFunction.HoldingRegisters || Function == BlockFunction.InputRegisters; }
        }

        public byte FunctionCode
        {
            get { return (byte)Function; }
        }

        public string FunctionText
        {
            get { return AddressCodec.FunctionLabel(Function); }
        }

        public string AddressText
        {
            get { return AddressCodec.ToDisplayAddress(Function, StartAddress); }
        }

        public PollBlock Clone()
        {
            return new PollBlock
            {
                Enabled = Enabled,
                Name = Name,
                UnitId = UnitId,
                Function = Function,
                StartAddress = StartAddress,
                Quantity = Quantity,
                PeriodMs = PeriodMs
            };
        }
    }

    /// <summary>保存到 XML 的完整配置。</summary>
    public sealed class AppConfig
    {
        public string Mode { get; set; }
        public string TcpHost { get; set; }
        public int TcpPort { get; set; }
        public string SerialPortName { get; set; }
        public int BaudRate { get; set; }
        public int DataBits { get; set; }
        public string Parity { get; set; }
        public string StopBits { get; set; }
        public int TimeoutMs { get; set; }
        public bool CloseOnError { get; set; }
        public string Language { get; set; }
        public List<PollBlock> Blocks { get; set; }

        public AppConfig()
        {
            Mode = "TCP";
            TcpHost = "127.0.0.1";
            TcpPort = 502;
            SerialPortName = "COM1";
            BaudRate = 9600;
            DataBits = 8;
            Parity = "None";
            StopBits = "One";
            TimeoutMs = 1000;
            CloseOnError = false;
            Language = "zh";
            Blocks = new List<PollBlock>();
        }

        public void Save(string path)
        {
            XmlSerializer serializer = new XmlSerializer(typeof(AppConfig));
            using (FileStream stream = new FileStream(path, FileMode.Create, FileAccess.Write))
            {
                serializer.Serialize(stream, this);
            }
        }

        public static AppConfig Load(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            try
            {
                XmlSerializer serializer = new XmlSerializer(typeof(AppConfig));
                using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read))
                {
                    AppConfig config = (AppConfig)serializer.Deserialize(stream);
                    if (config == null) return null;
                    if (config.Blocks == null) config.Blocks = new List<PollBlock>();
                    if (config.TimeoutMs < 50) config.TimeoutMs = 1000;
                    return config;
                }
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
