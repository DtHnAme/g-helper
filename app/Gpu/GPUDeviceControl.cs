using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace GHelper.Gpu
{
    public class GPUDeviceControl
    {
        private static List<DeviceNode> cachedDevices = [];
        private static IntPtr handle = IntPtr.Zero;

        private static NativeMethods.CM_NOTIFY_CALLBACK callback = OnDeviceChanged;

        public static void Initialize()
        {
            FindGpuDevices();
            RegisterCallback();
            CheckExternalGpu();
        }

        public static void RegisterCallback()
        {
            var filter = new NativeMethods.CM_NOTIFY_FILTER
            {
                cbSize = Marshal.SizeOf(typeof(NativeMethods.CM_NOTIFY_FILTER)),
                ClassGuid = NativeMethods.GUID_DEVINTERFACE_DISPLAY_ADAPTER,
                FilterType = NativeMethods.CM_NOTIFY_FILTER_TYPE.CM_NOTIFY_FILTER_TYPE_DEVICEINTERFACE
            };

            var result = NativeMethods.CM_Register_Notification(ref filter, IntPtr.Zero, callback, out handle);
            if (result != 0)
            {
                Logger.WriteLine("Failed to register gpu device changed notification");
            }
        }
        
        public static void UnRegisterCallback()
        {
            if (handle != IntPtr.Zero)
            {
                NativeMethods.CM_Unregister_Notification(handle);
                handle = IntPtr.Zero;
            }
        }

        private static uint OnDeviceChanged(
            IntPtr hNotify, 
            IntPtr Context, 
            NativeMethods.CM_NOTIFY_ACTION Action, 
            IntPtr EventData, 
            uint EventDataSize)
        {
            switch (Action)
            {
                case NativeMethods.CM_NOTIFY_ACTION.CM_NOTIFY_ACTION_DEVICEINTERFACEARRIVAL:
                case NativeMethods.CM_NOTIFY_ACTION.CM_NOTIFY_ACTION_DEVICEINTERFACEREMOVAL:
                    FindGpuDevices();
                    CheckExternalGpu();
                    break;
            }
            
            return 0;
        }
        
        public static List<DeviceNode> FindGpuDevices()
        {
            cachedDevices = [];
            var devices =
                NativeMethods.SetupDiGetClassDevs(ref NativeMethods.GUID_DEVCLASS_DISPLAY, null, IntPtr.Zero, NativeMethods.DIGCF_PRESENT);

            if (devices == IntPtr.Zero || devices == -1)
            {
                Debug.WriteLine($"Failed to get device list. Error: {Marshal.GetLastWin32Error()}");
                return cachedDevices;
            }

            try
            {
                uint i = 0;
                var device = new NativeMethods.SP_DEVINFO_DATA
                {
                    cbSize = (uint) Marshal.SizeOf(typeof(NativeMethods.SP_DEVINFO_DATA))
                };

                while (NativeMethods.SetupDiEnumDeviceInfo(devices, i, ref device))
                {
                    var instanceId = GetPropString(devices, ref device, ref NativeMethods.DEVPKEY_Device_InstanceId);

                    var dev = new DeviceNode
                    {
                        Id = instanceId,
                        Name = GetPropString(devices, ref device, ref NativeMethods.DEVPKEY_NAME),
                        BiosName = GetPropString(devices, ref device, ref NativeMethods.DEVPKEY_Device_BiosDeviceName),
                        Caps = GetPropInt(devices, ref device, ref NativeMethods.DEVPKEY_Device_Capabilities),
                        IsPresent = GetPropInt(devices, ref device, ref NativeMethods.DEVPKEY_Device_IsPresent) != 0,
                    };
                    cachedDevices.Add(dev);
                    i++;
                }
            }
            finally
            {
                NativeMethods.SetupDiDestroyDeviceInfoList(devices);
            }

            return cachedDevices;
        }

        public static bool IsExternalGpu { get; set; }
 
        public static void CheckExternalGpu()
        {
            HardwareControl.RecreateGpuControl();
            var dGpuName = HardwareControl.GpuControl?.FullName;
            var dGpu = cachedDevices.Find(gpu => gpu.IsPresent && gpu.Name.Equals(dGpuName));
            var gpuExists = dGpu != null;
            var gpuRemovable = dGpu is { IsRemovable: true };
            var isOcuLink = dGpu is { IsOcuLink: true };

            IsExternalGpu = gpuExists;

            Program.settingsForm.Invoke(delegate
            {
                Program.settingsForm.HideGPUModes(gpuExists);
                Program.settingsForm.LockGPUModes(Properties.Strings.GPUMode + ": " + (isOcuLink ? "Oculink" : gpuRemovable ? "Thunderbolt3/USB4" : "External"));
            });

            Logger.WriteLine($"Found {cachedDevices.Count} GPU devices");
        }

        public static string GetPropString(IntPtr devices, ref NativeMethods.SP_DEVINFO_DATA device, ref NativeMethods.DEVPROPKEY prop)
        {
            var buffer = new byte[1024];

            if (NativeMethods.SetupDiGetDeviceProperty(
                    devices, ref device, ref prop,
                    out _, buffer, 1024,
                    out var requiredSize, 0))
            {
                var len = (int)(requiredSize / 2) - 1;
                return len < 0 ? string.Empty : Encoding.Unicode.GetString(buffer, 0, len * 2);
            }

            return "";
        }

        public static uint GetPropInt(IntPtr devices, ref NativeMethods.SP_DEVINFO_DATA device, ref NativeMethods.DEVPROPKEY prop)
        {
            var buffer = new byte[4];

            if (NativeMethods.SetupDiGetDeviceProperty(
                    devices, ref device, ref prop,
                    out _, buffer, 4,
                    out _, 0))
            {
                return BitConverter.ToUInt32(buffer, 0);
            }

            return 0;
        }

        public class DeviceNode
        {
            public string Id { get; set; }
            public string Name { get; set; }
            public string BiosName { get; set; }
            public uint Caps { get; set; }
            public bool IsPresent { get; set; }
            public bool IsRemovable => (Caps & NativeMethods.CM_DEVCAP_SURPRISEREMOVALOK) != 0;
            public bool IsOcuLink => BiosName.Contains("OCUL");
        }

        public static class NativeMethods
        {
            public const uint DIGCF_PRESENT = 0x00000002;
            public const uint DIGCF_ALLCLASSES = 0x00000004;
            public const uint DIGCF_DEVICEINTERFACE = 0x00000010;

            public const uint CM_DEVCAP_SURPRISEREMOVALOK = 0x00000080;

            public const uint DN_REMOVABLE = 0x00000400;

            public static Guid GUID_DEVCLASS_DISPLAY = new Guid("{4d36e968-e325-11ce-bfc1-08002be10318}");
            public static Guid GUID_DEVINTERFACE_DISPLAY_ADAPTER = new Guid("{5b45201d-f2f2-4f3b-85bb-30ff1f953599}");

            public static DEVPROPKEY DEVPKEY_Device_InstanceId = new DEVPROPKEY
            {
                fmtid = new Guid("{78c34fc8-104a-4aca-9ea4-524d52996e57}"), pid = 256
            };

            public static DEVPROPKEY DEVPKEY_NAME = new DEVPROPKEY
            {
                fmtid = new Guid("{b725f130-47ef-101a-a5f1-02608c9eebac}"), pid = 10
            };

            public static DEVPROPKEY DEVPKEY_Device_DevNodeStatus = new DEVPROPKEY
            {
                fmtid = new Guid("{4340a6c5-93fa-4706-972c-7b648008a5a7}"), pid = 2
            };

            public static DEVPROPKEY DEVPKEY_Device_Class = new DEVPROPKEY
            {
                fmtid = new Guid("{a45c254e-df1c-4efd-8020-67d146a850e0}"), pid = 9
            };

            public static DEVPROPKEY DEVPKEY_Device_Capabilities = new DEVPROPKEY
            {
                fmtid = new Guid("{a45c254e-df1c-4efd-8020-67d146a850e0}"), pid = 17
            };

            public static DEVPROPKEY DEVPKEY_Device_IsPresent = new DEVPROPKEY
            {
                fmtid = new Guid("{540b947e-8b40-45bc-a8a2-6a0b894cbda2}"), pid = 5
            };

            public static DEVPROPKEY DEVPKEY_Device_BiosDeviceName = new DEVPROPKEY()
            {
                fmtid = new Guid("{540b947e-8b40-45bc-a8a2-6a0b894cbda2}"), pid = 10
            };

            public struct SP_DEVINFO_DATA
            {
                public uint cbSize;
                public Guid ClassGuid;
                public uint DevInst;
                public IntPtr Reserved;
            }

            public struct DEVPROPKEY
            {
                public Guid fmtid;
                public uint pid;
            }

            public struct SP_CLASSINSTALL_HEADER
            {
                public uint cbSize;
                public uint InstallFunction;
            }

            public struct SP_PROPCHANGE_PARAMS
            {
                public SP_CLASSINSTALL_HEADER ClassInstallHeader;
                public uint StateChange;
                public uint Scope;
                public uint HwProfile;
            }

            [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Auto)]
            public static extern IntPtr SetupDiGetClassDevs(
                ref Guid ClassGuid,
                [MarshalAs(UnmanagedType.LPTStr)] string Enumerator,
                IntPtr hwndParent,
                uint Flags
            );
            [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Auto)]
            public static extern bool SetupDiEnumDeviceInfo(
                IntPtr DeviceInfoSet,
                uint MemberIndex,
                ref SP_DEVINFO_DATA DeviceInfoData
            );
            [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Auto)]
            public static extern bool SetupDiGetDeviceProperty(
                IntPtr DeviceInfoSet,
                ref SP_DEVINFO_DATA DeviceInfoData,
                ref DEVPROPKEY PropertyKey,
                out uint PropertyType,
                [Out] byte[] PropertyBuffer,
                uint PropertyBufferSize,
                out uint RequiredSize,
                uint Flags
            );
            [DllImport("setupapi.dll", SetLastError = true)]
            public static extern bool SetupDiDestroyDeviceInfoList(IntPtr DeviceInfoSet);

            #region Notification
            public enum CM_NOTIFY_ACTION
            {
                CM_NOTIFY_ACTION_DEVICEINTERFACEARRIVAL,
                CM_NOTIFY_ACTION_DEVICEINTERFACEREMOVAL,
                CM_NOTIFY_ACTION_DEVICEQUERYREMOVE,
                CM_NOTIFY_ACTION_DEVICEQUERYREMOVEFAILED,
                CM_NOTIFY_ACTION_DEVICEREMOVEPENDING,
                CM_NOTIFY_ACTION_DEVICEREMOVECOMPLETE,
                CM_NOTIFY_ACTION_DEVICECUSTOMEVENT,
                CM_NOTIFY_ACTION_DEVICEINSTANCEENUMERATED,
                CM_NOTIFY_ACTION_DEVICEINSTANCESTARTED,
                CM_NOTIFY_ACTION_DEVICEINSTANCEREMOVED,
                CM_NOTIFY_ACTION_MAX
            }
            public enum CM_NOTIFY_FILTER_TYPE
            {
                CM_NOTIFY_FILTER_TYPE_DEVICEINTERFACE,
                CM_NOTIFY_FILTER_TYPE_DEVICEHANDLE,
                CM_NOTIFY_FILTER_TYPE_DEVICEINSTANCE,
                CM_NOTIFY_FILTER_TYPE_MAX
            }
            public delegate uint CM_NOTIFY_CALLBACK(
                IntPtr hNotify, 
                IntPtr Context,
                CM_NOTIFY_ACTION Action, 
                IntPtr EventData, 
                uint EventDataSize
            );
            
            [StructLayout(LayoutKind.Explicit)]
            public struct CM_NOTIFY_FILTER
            {
                [FieldOffset(0)]
                public int cbSize;
                [FieldOffset(4)]
                public int Flags;
                [FieldOffset(8)]
                public CM_NOTIFY_FILTER_TYPE FilterType;
                [FieldOffset(12)]
                public uint Reserved;
                [FieldOffset(16)]
                public unsafe fixed char InstanceId[200];
                [FieldOffset(16)]
                public IntPtr hTarget;
                [FieldOffset(16)]
                public Guid ClassGuid;
            }

            [DllImport("cfgmgr32.dll", ExactSpelling = true)]
            public static extern uint CM_Register_Notification(
                ref CM_NOTIFY_FILTER pFilter, 
                IntPtr pContext, 
                CM_NOTIFY_CALLBACK pCallback, 
                out IntPtr pHandler
            );
            [DllImport("cfgmgr32.dll", ExactSpelling = true)]
            public static extern uint CM_Unregister_Notification(
                IntPtr pHandler
            );
            #endregion
        }
    }
}