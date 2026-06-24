using GHelper.Fan;
using GHelper.PawnIo;
using GHelper.Properties;

public class LpcIO
{
    private const int FAN_PWM_MAX = 0xB7;
    
    private const ushort REGISTER_PORTS = 0x4E;
    private const ushort VALUE_PORTS = 0x4F;

    private const byte CHIP_ID_REGISTER = 0x20;

    private const ushort GPIO_LED_REGISTER = 0x1601;
    private const ushort BATTERY_CHG_CURRENT_REGISTER = 0x509;
    private const ushort BATTERY_CHG_VOLT_REGISTER = 0x521;
    private const ushort LOCK_LED_REGISTER = 0x0742;
    private const ushort KEYBOARD_BACKLIGHT_REGISTER = 0x0F05;
    private const ushort KEYBOARD_BACKLIGHT_TIMEOUT_REGISTER = 0x0FC6;

    private const ushort EC_RAM_BASE_ADDR = 0x0400;
    private const ushort FN_STATE_REG = 0x05;
    private const ushort LED_BYPASS_REG = 0x55;
    private const ushort KEYBOARD_STATE_REG = 0x11;
    private const ushort PERFORMANCE_MODE_REG = 0xB1;
    private const ushort CHARGE_POWER_VOLT_REG = 0xAF;
    private const ushort CHARGE_POWER_CURRENT_REG = 0xB5;
    private const ushort CHARGE_START_THRESHOLD_REG = 0xBC;
    private const ushort CHARGE_STOP_THRESHOLD_REG = 0xBB;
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
        _port.Initialize();
        _port.TryReadWord(CHIP_ID_REGISTER, out var chipId);

        Logger.WriteLine("LpcIO: ec chip id=" + chipId);

        _port.WriteByteDirect(0x1060, 0x00);
    }

    public void Deinitialize()
    {
        _port.Deinitialize();
    }

    public int PerformanceMode
    {
        get => _port.ReadByteRam(PERFORMANCE_MODE_REG);
        set => _port.WriteByteRam(PERFORMANCE_MODE_REG, (byte) value);
    }

    public bool LedByPassMode
    {
        get => _port.ReadByteRam(LED_BYPASS_REG) != 0;
        set => _port.WriteByteRam(LED_BYPASS_REG, value ? (byte) 1 : (byte) 0);
    }

    public bool LockStatusLed
    {
        get => _port.ReadByteDirect(LOCK_LED_REGISTER) == 0xEE;
        set => _port.WriteByteDirect(LOCK_LED_REGISTER, value ? (byte) 0xEE : (byte) 0x00);
    }

    public bool FNState
    {
        get => (_port.ReadByteRam(FN_STATE_REG) & 1) != 0;
        set => _port.WriteByteRam(FN_STATE_REG, value ? (byte) 1 : (byte) 0);
    }

    public int ChargeStartThreshold
    {
        get => _port.ReadByteRam(CHARGE_START_THRESHOLD_REG);
        set => _port.WriteByteRam(CHARGE_START_THRESHOLD_REG, (byte) value);
    }

    public int ChargeStopThreshold
    {
        get => _port.ReadByteRam(CHARGE_STOP_THRESHOLD_REG);
        set => _port.WriteByteRam(CHARGE_STOP_THRESHOLD_REG, (byte) value);
    }

    public bool KeyboardDisabled
    {
        get => (_port.ReadByteRam(KEYBOARD_STATE_REG) & 1) != 0;
        set => _port.WriteByteRam(KEYBOARD_STATE_REG, value ? (byte) 1 : (byte) 0);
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

    private int _fanL, _fanR;
    public int GetFan(AsusFan fan)
    {
        return FanSensorControl.fanRpm ? GetFanRPM(fan) : GetFanPWM(fan);
    }
    
    public int GetFanRPM(AsusFan fan)
    {
        return fan switch
        {
            AsusFan.CPU => TryGetValue(FAN_TACHOMETER_REG[0], ref _fanL, true),
            AsusFan.GPU => TryGetValue(FAN_TACHOMETER_REG[1], ref _fanR, true),
            _ => 0
        };
    }

    public int GetFanPWM(AsusFan fan)
    {
        return fan switch
        {
            AsusFan.CPU => (int) Math.Round(TryGetValue(FAN_PWM_CTRL_REG[0], ref _fanL) * 100.0f / FAN_PWM_MAX),
            AsusFan.GPU => (int) Math.Round(TryGetValue(FAN_PWM_CTRL_REG[1], ref _fanR) * 100.0f / FAN_PWM_MAX),
            _ => 0
        };
    }

    private int _cpuTemperature;
    public int GetCpuTemp()
    {
        return TryGetValue(TEMPERATURE_REG[3], ref _cpuTemperature);
    }

    private int _gpuTemperature;
    public int GetGpuTemp()
    {
        return TryGetValue(TEMPERATURE_REG[4], ref _gpuTemperature);
    }

    public float? GetBatteryCurrentWatt()
    {
        var current = (short)(_port.ReadByteDirect(BATTERY_CHG_CURRENT_REGISTER - 1) << 8 | _port.ReadByteDirect(BATTERY_CHG_CURRENT_REGISTER));
        var volt = (short)(_port.ReadByteDirect(BATTERY_CHG_VOLT_REGISTER - 1) << 8 | _port.ReadByteDirect(BATTERY_CHG_VOLT_REGISTER));
        if (volt == 0)
            return null;
        return current * volt / 1000000.0f;
    }

    public int GetTypeCChargerPower()
    {
        var current = _port.ReadByteRam(CHARGE_POWER_CURRENT_REG - 1) << 8 | _port.ReadByteRam(CHARGE_POWER_CURRENT_REG);
        var volt = _port.ReadByteRam(CHARGE_POWER_VOLT_REG);
        return current * volt / 10000;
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
        if (FanSensorControl.fanRpm)
            return Strings.FanSpeed + ": " + value + "RPM";
        else
            return Strings.FanSpeed + ": " + value + "%";
    }

    public int TryGetValue(int register, ref int value, bool word = false, bool direct = false)
    {
        int offset = direct ? 0 : EC_RAM_BASE_ADDR;
        int tmp = _port.ReadByteDirect(offset + register, out var valid);
        if (word) tmp |= _port.ReadByteDirect(offset + register - 1 , out valid) << 8;
        if (valid)
            value = tmp;
        return value;
    }

    private class Port(ushort registerPort, ushort valuePort)
    {
        private LpcIo _pawnModule = new LpcIo();
        private object _lock = new object();

        public void Initialize()
        {
            _pawnModule.SelectSlot(registerPort == 0x4E && valuePort == 0x4F ? 1 : 0);
        }

        public void Deinitialize()
        {
            _pawnModule.Close();
        }

        public byte ReadByte(byte register)
        {
            return _pawnModule.ReadByte(register);
        }

        public void WriteByte(byte register, byte value)
        {
            _pawnModule.WriteByte(register, value);
        }

        public byte ReadByteRam(int register)
        {
            return ReadByteRam(register, out _);
        }

        public byte ReadByteRam(int register, out bool valid)
        {
            return ReadByteDirect(EC_RAM_BASE_ADDR + register, out valid);
        }

        public void WriteByteRam(int register, byte value)
        {
            WriteByteDirect(EC_RAM_BASE_ADDR + register, value);
        }

        private bool TryWriteRegister(int register)
        {
            WriteByte(0x2E, 0x11);
            WriteByte(0x2F, (byte)(register >> 8)); // High Byte
            var reg = ReadByte(0x2F) << 8; 
            WriteByte(0x2E, 0x10);
            WriteByte(0x2F, (byte)(register & 0xFF)); // Low Byte
            reg |= ReadByte(0x2F);
            return reg == register;
        }

        public byte ReadByteDirect(int register)
        {
            return ReadByteDirect(register, out _);
        }

        public byte ReadByteDirect(int register, out bool valid)
        {
            lock (_lock)
            {
                valid = TryWriteRegister(register);
                if (!valid)
                    return 0;

                WriteByte(0x2E, 0x12);
                return ReadByte(0x2F);
            }
        }

        public void WriteByteDirect(int register, byte value)
        {
            lock (_lock)
            {
                if (!TryWriteRegister(register))
                    return;

                WriteByte(0x2E, 0x12);
                WriteByte(0x2F, value);
            }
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

