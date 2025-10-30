using GHelper.Properties;
using Ryzen;

namespace GHelper.Ryzen
{
    public class LpcIO
    {
        private const ushort REGISTER_PORTS = 0x4E;
        private const ushort VALUE_PORTS = 0x4F;

        private const byte CHIP_ID_REGISTER = 0x20;

        private const ushort GPIO_LED_REGISTER = 0x1601;
        private const ushort LOCK_LED_REGISTER = 0x0742;
        private const ushort CHARGER_POWER_REGISTER = 0x07C6;
        private const ushort KEYBOARD_BACKLIGHT_REGISTER = 0x0F05;
        private const ushort KEYBOARD_BACKLIGHT_TIMEOUT_REGISTER = 0x0FC6;

        private const ushort FN_STATE_REG = 0x05;
        private const ushort EC_CMD_REG = 0x30;
        private readonly ushort[] TEMPERATURE_REG = [0x62, 0x6E, 0x6F, 0x70, 0x72];
        private readonly ushort[] FAN_TACHOMETER_REG = [0x77, 0x7A];
        private readonly ushort[] FAN_PWM_CTRL_REG = [0x4B, 0x4D];
        private readonly ushort[] FAN_MODE_CTRL_REG = [0x4F, 0x4E];
        
        public enum StatusLed
        {
            Power = 0,
            BatteryCharging = 1,
            BatteryFull = 2,
            CapsLock = 5,
        }

        private readonly Port _port = new(REGISTER_PORTS, VALUE_PORTS);

        public void Initialize()
        {
            _port.InitializeOls();
            _port.TryReadWord(CHIP_ID_REGISTER, out var chipId);

            Logger.WriteLine("LpcIO: ec chip id=" + chipId);

            _port.WriteByteDirect(0x1060, 0x00);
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

            return fanRPM;
        }

        public bool LockStatusLed
        {
            get => _port.ReadByteDirect(LOCK_LED_REGISTER) == 0xEE;
            set => _port.WriteByteDirect(LOCK_LED_REGISTER, value ? (byte) 0xEE : (byte) 0x00);
        }

        public bool FNState
        {
            get => _port.ReadByteRam(FN_STATE_REG) != 0;
            set => _port.WriteByteRam(FN_STATE_REG, value ? (byte) 1 : (byte) 0);
        }

        public int KeyboardBrightness
        {
            get => _port.ReadByteDirect(KEYBOARD_BACKLIGHT_REGISTER);
            set => _port.WriteByteDirect(KEYBOARD_BACKLIGHT_REGISTER, (byte) value);
        }

        public int KeyboardTimeout
        {
            get => _port.ReadByteDirect(KEYBOARD_BACKLIGHT_TIMEOUT_REGISTER);
            set => _port.WriteByteDirect(KEYBOARD_BACKLIGHT_TIMEOUT_REGISTER, (byte) value);
        }

        public int LedGPIO
        {
            get => _port.ReadByteDirect(GPIO_LED_REGISTER);
            set => _port.WriteByteDirect(GPIO_LED_REGISTER, (byte) value);
        }

        public bool Fan1Manual
        {
            get => _port.ReadByteRam(FAN_MODE_CTRL_REG[0]) == 0x40;
            set => _port.WriteByteRam(FAN_MODE_CTRL_REG[0], value ? (byte) 0x40 : (byte) 0x00);
        }

        public bool Fan2Manual
        {
            get => _port.ReadByteRam(FAN_MODE_CTRL_REG[1]) == 0x40;
            set => _port.WriteByteRam(FAN_MODE_CTRL_REG[1], value ? (byte) 0x40 : (byte) 0x00);
        }

        public int Fan1Duty
        {
            get => _port.ReadByteRam(FAN_PWM_CTRL_REG[0]);
            set => _port.WriteByteRam(FAN_PWM_CTRL_REG[0], (byte) value);
        }

        public int Fan2Duty
        {
            get => _port.ReadByteRam(FAN_PWM_CTRL_REG[1]);
            set => _port.WriteByteRam(FAN_PWM_CTRL_REG[1], (byte) value);
        }

        public int GetCpuTemp()
        {
            return _port.ReadByteRam(TEMPERATURE_REG[3]);
        }

        public int GetGpuTemp()
        {
            return _port.ReadByteRam(TEMPERATURE_REG[4]);
        }

        public int GetAcPowerUnit()
        {
            return _port.ReadByteDirect(CHARGER_POWER_REGISTER);
        }

        public bool GetStatusLed(StatusLed status)
        {
            var reg = _port.ReadByteDirect(GPIO_LED_REGISTER);
            var val = (status == StatusLed.Power) ? 1 : 0;
            return (reg & (1 << (int) status)) == val;
        }

        public void SetStatusLed(StatusLed status, bool value)
        {
            if (status == StatusLed.Power)
                value = !value;
            var mask = 1 << (int) status;
            var reg = _port.ReadByteDirect(GPIO_LED_REGISTER);
            reg = (byte)((reg & ~mask) | (value ? 0 : mask));
            _port.WriteByteDirect(GPIO_LED_REGISTER, reg);
        }

        public static string FormatFan(AsusFan fan, int value)
        {
            return Strings.FanSpeed + ": " + value + "RPM";
        }

        private class Port(ushort registerPort, ushort valuePort)
        {
            private readonly ushort EC_RAM_BASE_ADDR = 0x0400;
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

            public void WriteByteRam(int register, byte value)
            {
                WriteByteDirect(EC_RAM_BASE_ADDR + register, value);
            }

            public byte ReadByteDirect(int register)
            {
                WriteByte(0x2E, 0x11);
                WriteByte(0x2F, (byte)(register >> 8)); // High Byte
                WriteByte(0x2E, 0x10);
                WriteByte(0x2F, (byte)(register & 0xFF)); // Low Byte
                WriteByte(0x2E, 0x12);
                return ReadByte(0x2F);
            }

            public void WriteByteDirect(int register, byte value)
            {
                WriteByte(0x2E, 0x11);
                WriteByte(0x2F, (byte)(register >> 8)); // High Byte
                WriteByte(0x2E, 0x10);
                WriteByte(0x2F, (byte)(register & 0xFF)); // Low Byte
                WriteByte(0x2E, 0x12);
                WriteByte(0x2F, value);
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

