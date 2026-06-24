using System.Diagnostics;
using Microsoft.Win32;
using Timer = System.Timers.Timer;

namespace GHelper.Fan
{
    public class FanControl : IDisposable
    {
        private const int FAN_COUNT = 2;
        private const int FAN_MIN_PWM = 0x0;
        private const int FAN_MAX_PWM = 0xB7;

        private const int RESPONSE_TIME = 5;
        private const int HYSTERESIS = 5;
        private const int MAX_HISTORY = 20;
        private const int DELAY = 1000;

        // AsusFan -> PWM value => RPM (Rounded)
        private Dictionary<AsusFan, Dictionary<int, int>> fanCurve = new();
        // AsusFan -> Temperature => RPM (Rounded)
        private Dictionary<AsusFan, Dictionary<int, int>> tempCurve = new();

        private FixedSizeQueue<int> temps = new(MAX_HISTORY);
 
        private int responseTime = 0;
        private int currentTemp = 0;
        private int avgTemp = 0;
        private bool state = false;

        private readonly Timer _timer = new(DELAY);

        public FanControl()
        {
            _timer.Elapsed += (_, _) =>
            {
                OnUpdateTemp();
                OnUpdateValue();
            };
        }

        public void AutoFans(bool enabled, bool force = false)
        {
            if (state == enabled && !force)
            {
                Refresh();
                return;
            }

            state = enabled;

            if (enabled)
            {
                _timer.Stop();
                
                tempCurve.Clear();
                fanCurve.Clear();

                enabled = InitCurve(AsusFan.CPU);
                enabled = InitCurve(AsusFan.GPU);
            }
            else
            {
                responseTime = 0;
                currentTemp = 0;
                avgTemp = 0;

                temps.Clear();
            }

            SetFanMode(AsusFan.CPU, enabled);
            SetFanMode(AsusFan.GPU, enabled);

            _timer.Enabled = enabled;
        }

        public void OnPowerModeChanged(PowerModes modes)
        {
            if (modes == PowerModes.StatusChange || !state) return;
            Debug.WriteLine($"FanControl Power Mode {modes}");

            var manual = false;
            switch (modes)
            {
                case PowerModes.Suspend:
                    manual = false;
                    break;
                case PowerModes.Resume:
                    manual = true;
                    break;
            }

            responseTime = 0;
            currentTemp = 0;
            avgTemp = 0;

            temps.Clear();

            _timer.Enabled = manual;

            SetFanMode(AsusFan.CPU, manual);
            SetFanMode(AsusFan.GPU, manual);
        }

        public void Dispose()
        {
            if (state)
            {
                SetFanMode(AsusFan.CPU, false);
                SetFanMode(AsusFan.GPU, false);
            }
            _timer.Dispose();
        }

        public void Refresh()
        {
            tempCurve.Clear();
            fanCurve.Clear();

            InitCurve(AsusFan.CPU);
            InitCurve(AsusFan.GPU);
        }
        
        public bool InitCurve(AsusFan fan)
        {
            var curve = AppConfig.GetFanConfig(fan);
            if (IsInvalidCurve(curve, 16))
                return false;
            var dict = new Dictionary<int, int>();
                   
            var min = FanSensorControl.DEFAULT_FAN_MIN;
            var max = FanSensorControl.GetFanMax(fan);

            for (var i = 0; i < 8; i++)
            {
                var val = curve[i + 8];
                var rpm = 0;
                if (val > 0) 
                    rpm = (int) (200 * Math.Floor((float)(min * 100 + (max - min) * curve[i + 8]) / 200));

                dict[curve[i]] = rpm;
            }

            var old = 0;
            foreach (var temp in dict.Keys)
            {
                var rpm = dict[temp];
                if (rpm < old)
                    dict[temp] = old;
                old = Math.Max(old, rpm);
            }
            
            tempCurve.Add(fan, dict);

            dict = new Dictionary<int, int>();

            var tmpCurve = GetFanCurve(fan);
            if (IsInvalidCurve(curve, 22))
                tmpCurve = GetDefaultFanCurve(fan);
            var length = tmpCurve.Length / 2;
            for (var i = 0; i < length; i++)
            {
                dict.Add(tmpCurve[i], tmpCurve[i + length] * 100);
            }
            fanCurve.Add(fan, dict);

            return true;
        }

        private byte[] GetFanCurve(AsusFan device)
        {
            return AppConfig.StringToBytes(AppConfig.GetString("fan_curve_" + device.ToString().ToLower()));
        }

        public static byte[] GetDefaultFanCurve(AsusFan device)
        {
            return device switch
            {
                AsusFan.CPU => AppConfig.StringToBytes("00-12-25-37-49-5C-6E-80-92-A5-B7-00-00-11-1A-21-28-2F-35-3A-40-44"),
                _ => AppConfig.StringToBytes("00-12-25-37-49-5C-6E-80-92-A5-B7-00-00-11-19-21-28-2E-33-38-3E-42")
            };
        }

        private bool IsInvalidCurve(byte[] curve, int length)
        {
            return curve.Length != length || IsEmptyCurve(curve);
        }

        private bool IsEmptyCurve(byte[] curve)
        {
            return curve.All(singleByte => singleByte == 0);
        }

        private void OnUpdateTemp()
        {
            var temp = currentTemp = Program.lpcIo.GetCpuTemp();
            if (temp is <= 0 or > 100) return;

            if (Math.Abs(currentTemp - avgTemp) > HYSTERESIS && responseTime > RESPONSE_TIME)
            {
                temps.Clear();

                responseTime = 0;
            }

            temps.Enqueue(temp);

            if (temps.Count > 0)
            {
                temp = (int) Math.Round(temps.Average());
            }
            avgTemp = temp;
            responseTime++;
        }

        private void OnUpdateValue()
        {
            for (var i = 0; i < FAN_COUNT; i ++)
            {
                var fan = (AsusFan) i;
                var pwm = GetFanPWM(fan);
                var tagetRpm = TempToRpm(tempCurve[fan], avgTemp);
                var targetPwm = RpmToPwm(fanCurve[fan], tagetRpm);

                switch (targetPwm - pwm)
                {
                    case > 10:
                        targetPwm = pwm + 10;
                        break;
                    case < -10:
                        targetPwm = pwm - 10;
                        break;
                }
                
                if (targetPwm != pwm)
                    SetFanPWM(fan, targetPwm);

                Debug.WriteLine("Auto " + fan + " Fan" +
                                " Temp: " + currentTemp +
                                " AVG-Temp: " + avgTemp +
                                " Target-RPM: " + tagetRpm +
                                " Target-PWM: " + targetPwm +
                                " PWM: " + pwm +
                                " RPM: " + GetFanRoundRPM(fan)
                                );
            }
        }

        private int TempToRpm(Dictionary<int, int> curve, int target)
        {
            var keys = curve.Keys.OrderBy(k => k).ToList();
            
            if (target <= keys[0]) return curve[keys[0]];
            if (target >= keys[^1]) return curve[keys[^1]];
            for (var i = 0; i < curve.Count - 1; i++)
            {
                int key1 = keys[i], key2 = keys[i + 1];
                int value1 = curve[key1], value2 = curve[key2];
                if (target >= key1 && target <= key2)
                    return (int) Math.Round(value1 + (double)(value2 - value1) * (target - key1) / (key2 - key1));
            }
            return curve[keys[^1]];
        }

        private int RpmToPwm(Dictionary<int, int> curve, int target)
        {
            var keys = curve.Keys.OrderBy(k => k).ToList();

            if (target <= curve[keys[0]]) return curve[keys[0]];
            if (target >= curve[keys[^1]]) return curve[keys[^1]];

            for (var i = 0; i < keys.Count - 1; i++)
            {
                var key1 = keys[i];
                var key2 = keys[i + 1];

                var value1 = curve[key1];
                var value2 = curve[key2];

                if (target >= value1 && target <= value2)
                    return (int) Math.Round(key1 + (double)(key2 - key1) * (target - value1) / (value2 - value1));
            }
            return curve[keys[^1]];
        }

        private bool SetFanMode(AsusFan fan, bool manual)
        {
            return fan switch
            {
                AsusFan.CPU => Program.lpcIo.Fan1Manual = manual,
                AsusFan.GPU => Program.lpcIo.Fan2Manual = manual,
                _ => false
            };
        }

        private int GetFanRoundRPM(AsusFan fan)
        {
            return (Program.lpcIo.GetFanRPM(fan) + 50) / 100 * 100;
        }

        private int GetFanPWM(AsusFan fan)
        {
            return fan switch
            {
                AsusFan.CPU => Program.lpcIo.Fan1Duty,
                AsusFan.GPU => Program.lpcIo.Fan2Duty,
                _ => 0
            };
        }

        private int GetFanSpeed(AsusFan fan)
        {
            return fan switch
            {
                AsusFan.CPU => (int) Math.Round(Program.lpcIo.Fan1Duty * 100.0f / FAN_MAX_PWM),
                AsusFan.GPU => (int) Math.Round(Program.lpcIo.Fan2Duty * 100.0f / FAN_MAX_PWM),
                _ => 0
            };
        }

        private int SetFanRPM(AsusFan fan, int rpm)
        {
            var duty = RpmToPwm(fanCurve[fan], rpm);

            return fan switch
            {
                AsusFan.CPU => Program.lpcIo.Fan1Duty = duty,
                AsusFan.GPU => Program.lpcIo.Fan2Duty = duty,
                _ => 0
            };
        }

        private int SetFanPWM(AsusFan fan, int duty)
        {
            duty = FixPWMValue(duty);

            return fan switch
            {
                AsusFan.CPU => Program.lpcIo.Fan1Duty = duty,
                AsusFan.GPU => Program.lpcIo.Fan2Duty = duty,
                _ => 0
            };
        }

        private int SetFanSpeed(AsusFan fan, int value)
        {
            var duty = (int) Math.Round(FAN_MAX_PWM * (value / 100.0f));

            return fan switch
            {
                AsusFan.CPU => Program.lpcIo.Fan1Duty = duty,
                AsusFan.GPU => Program.lpcIo.Fan2Duty = duty,
                _ => 0
            };
        }

        private int FixPWMValue(int value)
        {
            return value switch
            {
                > FAN_MAX_PWM => FAN_MAX_PWM,
                < FAN_MIN_PWM => FAN_MIN_PWM,
                _ => value
            };
        }

        private class FixedSizeQueue<T> : Queue<T>
        {
            public int MaxSize { get; private set; }

            public FixedSizeQueue(int maxSize)
            {
                MaxSize = maxSize;
            }

            public new void Enqueue(T item)
            {
                base.Enqueue(item);

                while (Count > MaxSize)
                {
                    Dequeue();
                }
            }
        }
        
        public class FanCalibration : FanControl, IFanCalibration
        {
            public Fans fansForm { get; set; }

            public void StartCalibration()
            {
                Program.fanControl.AutoFans(false, true);
                Task.Run(async () =>
                {
                    for (var idx = 0; idx < FAN_COUNT; idx++)
                    {
                        var fan = (AsusFan) idx;
                        var dict = new Dictionary<int, int>();
                        SetFanMode(fan, true);

                        var pwm = GetFanPWM(fan);
                        while (pwm > 0)
                        {
                            pwm = SetFanPWM(fan, pwm - 10);
                            await Task.Delay(1000);
                        }

                        for (var duty = 0; duty <= 100; duty += 10)
                        {
                            var speed = SetFanSpeed(fan,  duty);
            
                            int percent = 0, rpm = 0;
                            for (var i = 5; i > 0; i--)
                            {
                                await Task.Delay(1000);
                                percent = GetFanSpeed(fan);
                                rpm = GetFanRoundRPM(fan);
            
                                var label = "Measuring Speed " + fan + ": " + percent + "%" + " " + rpm + "RPM";
                                fansForm.LabelFansResult(label);
                            }
                            dict.Add(speed, rpm);
                        }
                        fanCurve.Add(fan, dict);
                        SetFanMode(fan, false);
                    }
            
                    FinishCalibration();
                });
            }

            public void FinishCalibration()
            {
                foreach (var fan in fanCurve.Keys)
                {
                    var length = fanCurve[fan].Count;
                    var curve = new byte[length * 2];
                    var i = 0;
                    foreach (var pwm in fanCurve[fan].Keys)
                    {
                        curve[i] = (byte) pwm;
                        curve[i + length] = (byte) (fanCurve[fan][pwm] / 100);
                        i++;
                    }

                    SetFanMode(fan, false);
                    
                    FanSensorControl.SetFanMax(fan, fanCurve[fan].Values.Max() / 100);
                    AppConfig.Set("fan_curve_" + fan.ToString().ToLower(), BitConverter.ToString(curve));
                }

                Program.modeControl.SetPerformanceMode();
     
                var label = "Measured - CPU: " + AppConfig.Get("fan_max_" + (int)AsusFan.CPU) * 100;
                label = label + ", GPU: " + AppConfig.Get("fan_max_" + (int)AsusFan.GPU) * 100;

                fansForm.LabelFansResult(label);
                fansForm.InitAxis();
            }

        }
    }
}
