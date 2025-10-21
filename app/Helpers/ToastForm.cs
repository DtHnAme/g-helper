using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace GHelper.Helpers
{

    static class Drawing
    {

        public static GraphicsPath RoundedRect(Rectangle bounds, int radius)
        {
            int diameter = radius * 2;
            Size size = new Size(diameter, diameter);
            Rectangle arc = new Rectangle(bounds.Location, size);
            GraphicsPath path = new GraphicsPath();

            if (radius == 0)
            {
                path.AddRectangle(bounds);
                return path;
            }

            path.AddArc(arc, 180, 90);
            arc.X = bounds.Right - diameter;
            path.AddArc(arc, 270, 90);
            arc.Y = bounds.Bottom - diameter;
            path.AddArc(arc, 0, 90);
            arc.X = bounds.Left;
            path.AddArc(arc, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void FillRoundedRectangle(this Graphics graphics, Brush brush, Rectangle bounds, int cornerRadius)
        {
            using (GraphicsPath path = RoundedRect(bounds, cornerRadius))
            {
                graphics.FillPath(brush, path);
            }
        }
    }

    public enum ToastIcon
    {
        BrightnessUp,
        BrightnessDown,
        BacklightUp,
        BacklightDown,
        CapsLock,
        Touchpad,
        Microphone,
        MicrophoneMute,
        FnLock,
        Battery,
        Charger,
        Controller
    }

    public class ToastForm : OSDNativeForm
    {
        private static string toastText = "Balanced";
        private static ToastIcon? toastIcon = null;

        private static System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        
        private bool isShowing;

        public ToastForm()
        {
            timer.Tick += timer_Tick;
            timer.Enabled = false;
            timer.Interval = 2000;
        }

        protected override void PerformPaint(PaintEventArgs e)
        {
            Brush brush = new SolidBrush(Color.FromArgb(150, Color.Black));

            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.FillRoundedRectangle(brush, Bound, 10);

            var format = new StringFormat();
            format.LineAlignment = StringAlignment.Center;
            format.Alignment = StringAlignment.Center;

            var icon = toastIcon switch
            {
                ToastIcon.BrightnessUp => Properties.Resources.brightness_up,
                ToastIcon.BrightnessDown => Properties.Resources.brightness_down,
                ToastIcon.BacklightUp => Properties.Resources.backlight_up,
                ToastIcon.BacklightDown => Properties.Resources.backlight_down,
                ToastIcon.CapsLock => Properties.Resources.icons8_caps_lock_96,
                ToastIcon.Microphone => Properties.Resources.icons8_microphone_96,
                ToastIcon.MicrophoneMute => Properties.Resources.icons8_mute_unmute_96,
                ToastIcon.Touchpad => Properties.Resources.icons8_touchpad_96,
                ToastIcon.FnLock => Properties.Resources.icons8_function,
                ToastIcon.Battery => Properties.Resources.icons8_charged_battery_96,
                ToastIcon.Charger => Properties.Resources.icons8_charging_battery_96,
                ToastIcon.Controller => Properties.Resources.icons8_controller_96,
                _ => null
            };

            int shiftX = 0;

            if (icon is not null)
            {
                e.Graphics.DrawImage(icon, 18, 18, 64, 64);
                shiftX = 40;
            }

            e.Graphics.DrawString(toastText,
                new Font("Segoe UI", 36f, FontStyle.Bold, GraphicsUnit.Pixel),
                new SolidBrush(Color.White),
                new PointF(Bound.Width / 2 + shiftX, Bound.Height / 2),
            format);

        }

        public static void ReadText(string text)
        {
            ProcessStartInfo startInfo = new ProcessStartInfo();
            startInfo.FileName = "PowerShell.exe";
            startInfo.Arguments = $"-Command \"Add-Type -AssemblyName System.Speech; (New-Object System.Speech.Synthesis.SpeechSynthesizer).Speak('{text}')\"";
            startInfo.CreateNoWindow = true;
            Process.Start(startInfo);
        }

        private static readonly ConcurrentQueue<(string text, ToastIcon? icon)> _toastQueue = new();

        public void RunToast(string? text, ToastIcon? icon = null, bool force = true)
        {

            if (AppConfig.Is("disable_osd") || text == null) return;

            _toastQueue.Enqueue((text, icon));
            if (!isShowing || force)
                ShowToast();
        }

        private void ShowToast()
        {
            if (!_toastQueue.TryDequeue(out var item)) return;
            Program.settingsForm.Invoke(delegate
            {
                //Hide();
                timer.Stop();
                toastText = item.text;
                toastIcon = item.icon;

                Screen screen1 = Screen.FromHandle(Handle);

                var width = toastText.Sum(c => c >= 0x4e00 && c <= 0x9fff ? 2 : 1);
                Width = Math.Max(300, 100 + width * 22);
                Height = 100;
                X = (screen1.Bounds.Width - Width) / 2;
                Y = screen1.Bounds.Height - 300 - Height;

                Show();
                timer.Start();
                isShowing = true;

                //if (AppConfig.Is("narrator")) ReadText(text);

                Program.settingsForm.AccessibilityObject.RaiseAutomationNotification(
                    System.Windows.Forms.Automation.AutomationNotificationKind.ActionCompleted,
                    System.Windows.Forms.Automation.AutomationNotificationProcessing.MostRecent,
                    item.text);

            });

        }

        private void timer_Tick(object? sender, EventArgs e)
        {
            //Debug.WriteLine("Toast end");
            Hide();
            timer.Stop();
            isShowing = false;
            ShowToast();
        }
    }
}
