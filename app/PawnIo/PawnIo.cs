using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace GHelper.PawnIo;

public class PawnIo
{
    private const uint DEVICE_TYPE = 41394u << 16;
    private const uint IOCTL_PIO_LOAD_BINARY = 0x821 << 2;
    private const uint IOCTL_PIO_EXECUTE_FN = 0x841 << 2;
    private const int FN_NAME_LENGTH = 32;

    private enum ControlCode : uint
    {
        LoadBinary = DEVICE_TYPE | IOCTL_PIO_LOAD_BINARY,
        Execute = DEVICE_TYPE | IOCTL_PIO_EXECUTE_FN
    }

    public static bool IsInstalled => Version is not null;

    public static Version? Version { get; set; }

    private readonly SafeFileHandle _handle;

    static PawnIo()
    {
        CheckPawnIoVersion();
    }

    private PawnIo(SafeFileHandle handle) => _handle = handle;

    public bool IsLoaded => _handle is
    {
        IsInvalid: false,
        IsClosed: false
    };

    public static void CheckPawnIoVersion()
    {
        using var subKey = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO");

        if (Version.TryParse(subKey?.GetValue("DisplayVersion") as string, out var version))
        {
            Version = version;
        }
        else
        {
            using var registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);

            using var subKeyWow64 = registryKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO");

            if (Version.TryParse(subKeyWow64?.GetValue("DisplayVersion") as string, out version))
            {
                Version = version;
            }
        }
    }

    public static void CheckAndInstallPawnIo()
    {
        var isNotInstall = Version is null;
        var isOutdated = Version < new Version("2.0.0.0");
        if (isNotInstall || isOutdated)
        {
            var result = MessageBox.Show(isNotInstall ? Properties.Strings.PawnIONotInstall : Properties.Strings.PawnIOOutdated, nameof(GHelper), MessageBoxButtons.OKCancel);
            if (result == DialogResult.OK)
                InstallPawnIo();
        }
    }

    public static void InstallPawnIo()
    {
        var path = ExtractPawnIO();
        if (!string.IsNullOrEmpty(path))
        {
            var process = Process.Start(new ProcessStartInfo(path, "-install"));
            process?.WaitForExit();

            File.Delete(path);
        }
        CheckPawnIoVersion();
    }

    public static string ExtractPawnIO()
    {
        var destination = Path.Combine(Directory.GetCurrentDirectory(), "PawnIO_Setup.exe");

        try
        {
            using var resourceStream = typeof(PawnIo).Assembly.GetManifestResourceStream($"{nameof(GHelper)}.Resources.PawnIo.PawnIO_Setup.exe");
            using var fileStream = new FileStream(destination, FileMode.Create, FileAccess.Write);
            resourceStream?.CopyTo(fileStream);

            return destination;
        }
        catch
        {
            return string.Empty;
        }
    }


    internal static PawnIo LoadModuleFromResource(Assembly assembly, string resourceName)
    {
        var handle = CreateFile(@"\\.\PawnIO", FileAccess.ReadWrite, FileShare.ReadWrite, IntPtr.Zero, FileMode.Open, FileAttributes.Normal, IntPtr.Zero);

        if (handle.IsInvalid)
            return new PawnIo(null);

        uint read = 0;

        using var stream = assembly.GetManifestResourceStream(resourceName);
        using MemoryStream memory = new();
        stream?.CopyTo(memory);
        var bin = memory.ToArray();

        if (DeviceIoControl(handle, (uint)ControlCode.LoadBinary, bin, (uint)bin.Length, [], 0u, ref read, IntPtr.Zero))
            return new PawnIo(handle);

        return new PawnIo(null);
    }

    public void Close()
    {
        if (IsLoaded)
            _handle.Close();
    }

    public long[] Execute(string name, long[] input, int outLength)
    {
        if (!IsLoaded)
            return new long[outLength];

        uint read = 0;

        var output = new byte[outLength * sizeof(long)];
        var inp = new byte[input.Length * sizeof(long) + FN_NAME_LENGTH];
        Buffer.BlockCopy(Encoding.ASCII.GetBytes(name), 0, inp, 0, Math.Min(FN_NAME_LENGTH - 1, name.Length));
        Buffer.BlockCopy(input, 0, inp, FN_NAME_LENGTH, input.Length * sizeof(long));

        if (DeviceIoControl(_handle, (uint)ControlCode.Execute, inp, (uint)inp.Length, output, (uint)output.Length, ref read))
        {
            var outp = new long[read / sizeof(long)];
            Buffer.BlockCopy(output, 0, outp, 0, (int)read);
            return outp;
        }

        return new long[outLength];
    }

    public int ExecuteHr(string name, long[] inBuffer, uint inSize, long[] outBuffer, uint outSize, out uint returnSize)
    {
        if (inBuffer.Length < inSize)
            throw new ArgumentOutOfRangeException(nameof(inSize));

        if (outBuffer.Length < outSize)
            throw new ArgumentOutOfRangeException(nameof(outSize));

        if (!IsLoaded)
        {
            returnSize = 0;
            return -1;
        }

        uint read = 0;

        var output = new byte[outSize * sizeof(long)];
        var inp = new byte[inSize * sizeof(long) + FN_NAME_LENGTH];
        Buffer.BlockCopy(Encoding.ASCII.GetBytes(name), 0, inp, 0, Math.Min(FN_NAME_LENGTH - 1, name.Length));
        Buffer.BlockCopy(inBuffer, 0, inp, FN_NAME_LENGTH, inBuffer.Length * sizeof(long));

        if (DeviceIoControl(_handle, (uint)ControlCode.Execute, inp, (uint)inp.Length, output, (uint)output.Length, ref read))
        {
            Buffer.BlockCopy(output, 0, outBuffer, 0, Math.Min((int)read, outBuffer.Length * sizeof(long)));
            returnSize = read / sizeof(long);
            return 0;
        }

        returnSize = 0;

        return Marshal.GetHRForLastWin32Error();
    }

    [DllImport("kernel32.dll", CallingConvention = CallingConvention.Winapi, CharSet = CharSet.Auto, SetLastError = true)]
    internal static extern SafeFileHandle CreateFile
    (
        [MarshalAs(UnmanagedType.LPTStr)] string lpFileName,
        [MarshalAs(UnmanagedType.U4)] FileAccess dwDesiredAccess,
        [MarshalAs(UnmanagedType.U4)] FileShare dwShareMode,
        IntPtr lpSecurityAttributes,
        [MarshalAs(UnmanagedType.U4)] FileMode dwCreationDisposition,
        [MarshalAs(UnmanagedType.U4)] FileAttributes dwFlagsAndAttributes,
        IntPtr hTemplateFile);

    [DllImport("kernel32.dll", CallingConvention = CallingConvention.Winapi, CharSet = CharSet.Auto, SetLastError = true)]
    internal static extern bool DeviceIoControl
    (
        SafeFileHandle hDevice,
        uint dwIoControlCode,
        [In] byte[] lpInBuffer,
        uint nInBufferSize,
        [Out] byte[] lpOutBuffer,
        uint nOutBufferSize,
        ref uint lpBytesReturned,
        [In][Optional] IntPtr lpOverlapped);
}