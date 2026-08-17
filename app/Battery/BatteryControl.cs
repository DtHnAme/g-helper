using System.Diagnostics;

namespace GHelper.Battery
{
    public static class BatteryControl
    {

        static bool _chargeFull = AppConfig.Is("charge_full");
        public static bool chargeFull
        {
            get
            {
                return _chargeFull;
            }
            set
            {
                AppConfig.Set("charge_full", value ? 1 : 0);
                _chargeFull = value;
            }
        }

        public static void ToggleBatteryLimitFull()
        {
            if (chargeFull) SetBatteryChargeLimit();
            else SetBatteryLimitFull();
        }

        public static void SetBatteryLimitFull()
        {
            chargeFull = true;
            Program.acpi.DeviceSet(AsusACPI.BatteryLimit, 100, "BatteryLimit");

            Program.lpcIo.ChargeStopThreshold = 0;
            Program.lpcIo.ChargeStartThreshold = 0;

            Program.settingsForm.VisualiseBatteryFull();
        }

        public static void UnSetBatteryLimitFull()
        {
            chargeFull = false;
            Logger.WriteLine("Battery fully charged");
            Program.settingsForm.Invoke(Program.settingsForm.VisualiseBatteryFull);
        }

        public static void AutoBattery(bool init = false)
        {
            if (chargeFull && !init) SetBatteryLimitFull();
            else SetBatteryChargeLimit();
            CheckChargeResumeSchedule();
        }

        static System.Timers.Timer chargeResumeTimer = default!;

        public static void InitChargeResumeSchedule()
        {
            chargeResumeTimer = new System.Timers.Timer(15 * 60 * 1000); // check every 15 minutes
            chargeResumeTimer.Elapsed += (sender, e) => CheckChargeResumeSchedule();
            chargeResumeTimer.AutoReset = true;
            chargeResumeTimer.Enabled = true;
        }

        // Weekly resume: if the charge limit is set below 90%, optionally let the battery
        // charge back up to 100% on one chosen day of the week, reverting the next day.
        public static void CheckChargeResumeSchedule()
        {
            int limit = AppConfig.Get("charge_limit");
            bool resumeActive = AppConfig.Is("charge_resume_active");

            bool isScheduledDay = AppConfig.Is("charge_resume_full")
                && limit > 0 && limit < 90
                && (int)DateTime.Now.DayOfWeek == AppConfig.Get("charge_resume_day", 0);

            if (isScheduledDay && (!resumeActive || !chargeFull))
            {
                AppConfig.Set("charge_resume_active", 1);
                RunOnUiThread(SetBatteryLimitFull);
                Logger.WriteLine("Weekly charge resume: charging to 100% for " + DateTime.Now.DayOfWeek);
            }
            else if (!isScheduledDay && resumeActive)
            {
                AppConfig.Set("charge_resume_active", 0);
                RunOnUiThread(() => SetBatteryChargeLimit(limit));
                Logger.WriteLine("Weekly charge resume: reverting charge limit to " + limit + "%");
            }
        }

        static void RunOnUiThread(Action action)
        {
            if (Program.settingsForm.InvokeRequired) Program.settingsForm.Invoke(action);
            else action();
        }

        public static void SetBatteryChargeLimit(int limit = -1)
        {

            if (limit < 0) limit = AppConfig.Get("charge_limit");
            if (limit < 40 || limit > 100) return;

            if (AppConfig.IsChargeLimit6080())
            {
                if (limit > 85) limit = 100;
                else if (limit >= 80) limit = 80;
                else if (limit < 60) limit = 60;
            }

            Program.acpi.DeviceSet(AsusACPI.BatteryLimit, limit, "BatteryLimit");

            Program.lpcIo.ChargeStopThreshold = limit;
            Program.lpcIo.ChargeStartThreshold = limit - 10;

            AppConfig.Set("charge_limit", limit);
            chargeFull = false;

            // Program.settingsForm.VisualiseBattery(limit);
        }

        public static void BatteryReport()
        {
            var reportDir = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

            try
            {
                var cmd = new Process();
                cmd.StartInfo.WorkingDirectory = reportDir;
                cmd.StartInfo.UseShellExecute = false;
                cmd.StartInfo.CreateNoWindow = true;
                cmd.StartInfo.FileName = "powershell";
                cmd.StartInfo.Arguments = "powercfg /batteryreport; explorer battery-report.html";
                cmd.Start();
            }
            catch (Exception ex)
            {
                Logger.WriteLine(ex.Message);
            }
        }

    }
}
