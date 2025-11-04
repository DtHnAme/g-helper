using System.Runtime.InteropServices;

namespace GHelper.Input;

public class GlobalKeyboardHook
{
    #region Constant, Structure and Delegate Definitions
    /// defines the callback type for the hook
    public delegate int keyboardHookProc(int code, int wParam, ref keyboardHookStruct lParam);

    public struct keyboardHookStruct
    {
        public int vkCode;
        public int scanCode;
        public int flags;
        public int time;
        public int dwExtraInfo;
    }

    const int WH_KEYBOARD_LL = 13;
    const int WM_KEYDOWN = 0x100;
    const int WM_KEYUP = 0x101;
    const int WM_SYSKEYDOWN = 0x104;
    const int WM_SYSKEYUP = 0x105;

    #endregion

    #region Instance Variables
    private static keyboardHookProc? _hookProc = null;
    private static IntPtr _hook = IntPtr.Zero;
    private readonly List<Keys> HookedKeys = [];
    private readonly HashSet<Keys> PressedKeys = [];
    #endregion

    #region Events
    public event KeyEventHandler? KeyDown;
    public event KeyEventHandler? KeyUp;
    #endregion

    #region Public Methods
    /// Installs the global hook
    public void Install()
    {
        if (_hook != IntPtr.Zero) Uninstall();

        _hookProc = HookProc;
        _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _hookProc, 0, 0);
    }

    /// Uninstalls the global hook
    public void Uninstall()
    {
        UnhookWindowsHookEx(_hook);
    }
    /// Registers a hot key in the system.
    public void RegisterHookKeys(Keys key)
    {
        HookedKeys.Add(key);
    }

    /// The callback for the keyboard hook
    private int HookProc(int code, int wParam, ref keyboardHookStruct lParam)
    {
        var key = (Keys)lParam.vkCode;
        if (code < 0 || !HookedKeys.Contains(key)) return CallNextHookEx(_hook, code, wParam, ref lParam);

        var kea = new KeyEventArgs(AddModifiers(key));
        // Logger.WriteLine("Press " + key + " Modifiers: " + kea.Modifiers + " Param: " + wParam);
        switch (wParam)
        {
            case WM_KEYDOWN or WM_SYSKEYDOWN:
                if (PressedKeys.Add(key))
                    KeyDown?.Invoke(this, kea) ;
                break;
            case WM_KEYUP or WM_SYSKEYUP:
                if (PressedKeys.Remove(key))
                    KeyUp?.Invoke(this, kea);
                break;
        }
        return kea.Handled ? 1 : CallNextHookEx(_hook, code, wParam, ref lParam);
    }
    
    private Keys AddModifiers(Keys key)
    {
        //CapsLock
        if ((GetKeyState((int) Keys.Capital) & 0x0001) != 0) key |= Keys.CapsLock;
        
        //Numlock
        // if ((GetKeyState((int) Keys.NumLock) & 0x0001) != 0) key |= Keys.NumLock;

        //Shift
        if ((GetKeyState((int) Keys.Shift) & 0x8000) != 0) key |= Keys.Shift;

        //Ctrl
        if ((GetKeyState((int) Keys.ControlKey) & 0x8000) != 0) key |= Keys.Control;

        //Alt
        if ((GetKeyState((int) Keys.Menu) & 0x8000) != 0) key |= Keys.Alt;

        return key;
    }
    #endregion

    #region DLL imports
    /// Sets the windows hook, do the desired event, one of hInstance or threadId must be non-null
    [DllImport("user32.dll")]
    static extern IntPtr SetWindowsHookEx(int idHook, keyboardHookProc callback, IntPtr hInstance, uint threadId);
    /// Unhooks the windows hook.
    [DllImport("user32.dll")]
    static extern bool UnhookWindowsHookEx(IntPtr hInstance);
    /// Calls the next hook.
    [DllImport("user32.dll")]
    static extern int CallNextHookEx(IntPtr idHook, int nCode, int wParam, ref keyboardHookStruct lParam);
    /// Loads the library.
    [DllImport("kernel32.dll")]
    static extern IntPtr LoadLibrary(string lpFileName);
    /// Gets the state of modifier keys for a given keycode.
    [DllImport("user32.dll", CharSet = CharSet.Auto, ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
    static extern short GetKeyState(int keyCode);
    #endregion
}
