using GHelper.Properties;
using Ryzen;

namespace GHelper.Ryzen
{
    public class LpcIO
    {
        private const ushort REGISTER_PORTS = 0x4E;
        private const ushort VALUE_PORTS = 0x4F;

        private const byte CHIP_ID_REGISTER = 0x20;

        private readonly ushort[] TEMPERATURE_REG = [0x62, 0x6E, 0x6F, 0x70, 0x72];
        private readonly ushort[] FAN_TACHOMETER_REG = [0x77, 0x7A];

        private readonly Port _port = new(REGISTER_PORTS, VALUE_PORTS);

        public void Initialize()
        {
            _port.InitializeOls();
            _port.TryReadWord(CHIP_ID_REGISTER, out ushort chipId);

            _port.WriteByteDirect(0x1060, (byte)(_port.ReadByteDirect(0x1060) | 0x80));
        }

        public void Deinitialize()
        {
            _port.DeinitializeOls();
        }

        public int GetFanRPM(AsusFan fan)
        {
            var fanRPM = fan switch
            {
                AsusFan.CPU => _port.ReadByteRam(FAN_TACHOMETER_REG[0]) |
                               _port.ReadByteRam(FAN_TACHOMETER_REG[0] - 1) << 8,
                AsusFan.GPU => _port.ReadByteRam(FAN_TACHOMETER_REG[1]) |
                               _port.ReadByteRam(FAN_TACHOMETER_REG[1] - 1) << 8,
                _ => -1
            };
            
            if (fanRPM == 0)
                Initialize();

            return fanRPM;
        }

        public int GetCpuTemp()
        {
            return _port.ReadByteRam(TEMPERATURE_REG[3]);
        }

        public int GetGpuTemp()
        {
            return _port.ReadByteRam(TEMPERATURE_REG[4]);
        }

        public static string FormatFan(AsusFan fan, int value)
        {
            return Strings.FanSpeed + ": " + value + "RPM";
        }

        private class Port(ushort registerPort, ushort valuePort)
        {
            private readonly ushort EC_RAM_BASE_ADDR = 0xC400;
            private ushort RegisterPort { get; } = registerPort;
            private ushort ValuePort { get; } = valuePort;
            private readonly Ols Ring0 = Program.Ring0;

            public void InitializeOls() => Ring0.InitializeOls();
            public void DeinitializeOls() => Ring0.DeinitializeOls();

            public byte ReadByte(byte register)
            {
                Ring0.WriteIoPortByte(RegisterPort, register);
                return Ring0.ReadIoPortByte(ValuePort);
            }

            public void WriteByte(byte register, byte value)
            {
                Ring0.WriteIoPortByte(RegisterPort, register);
                Ring0.WriteIoPortByte(ValuePort, value);
            }

            public byte ReadByteRam(int register)
            {
                return ReadByteDirect(EC_RAM_BASE_ADDR + register);
            }

            private void WriteByteRam(int register, byte value)
            {
                WriteByteDirect(EC_RAM_BASE_ADDR + register, value);
            }

            public byte ReadByteDirect(int register)
            {
                Ring0.WriteIoPortByte(RegisterPort, 0x2E);
                Ring0.WriteIoPortByte(ValuePort, 0x11);
                Ring0.WriteIoPortByte(RegisterPort, 0x2F);
                Ring0.WriteIoPortByte(ValuePort, (byte)(register >> 8)); // High byte

                Ring0.WriteIoPortByte(RegisterPort, 0x2E);
                Ring0.WriteIoPortByte(ValuePort, 0x10);
                Ring0.WriteIoPortByte(RegisterPort, 0x2F);
                Ring0.WriteIoPortByte(ValuePort, (byte)(register & 0xFF)); // Low byte

                Ring0.WriteIoPortByte(RegisterPort, 0x2E);
                Ring0.WriteIoPortByte(ValuePort, 0x12);
                Ring0.WriteIoPortByte(RegisterPort, 0x2F);

                byte value = Ring0.ReadIoPortByte(ValuePort);

                return value;
            }

            public void WriteByteDirect(int register, byte value)
            {
                Ring0.WriteIoPortByte(RegisterPort, 0x2E);
                Ring0.WriteIoPortByte(ValuePort, 0x11);
                Ring0.WriteIoPortByte(RegisterPort, 0x2F);
                Ring0.WriteIoPortByte(ValuePort, (byte)(register >> 8)); // High byte

                Ring0.WriteIoPortByte(RegisterPort, 0x2E);
                Ring0.WriteIoPortByte(ValuePort, 0x10);
                Ring0.WriteIoPortByte(RegisterPort, 0x2F);
                Ring0.WriteIoPortByte(ValuePort, (byte)(register & 0xFF)); // Low byte

                Ring0.WriteIoPortByte(RegisterPort, 0x2E);
                Ring0.WriteIoPortByte(ValuePort, 0x12);
                Ring0.WriteIoPortByte(RegisterPort, 0x2F);
                Ring0.WriteIoPortByte(ValuePort, value); // Low byte
            }

            private ushort ReadWord(byte register)
            {
                return (ushort)((ReadByte(register) << 8) | ReadByte((byte)(register + 1)));
            }

            public bool TryReadWord(byte register, out ushort value)
            {
                value = ReadWord(register);
                return value != 0xFFFF;
            }
        }
    }
}

