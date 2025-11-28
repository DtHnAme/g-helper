namespace GHelper.Gpu;

public  interface IGpuControl : IDisposable {
    bool IsNvidia { get; }
    bool IsValid { get; }
    public string FullName { get; }
    int? GetCurrentTemperature();
    int? GetCurrentFanSpeed(bool rpm);
    int? GetGpuUse();
    int? GetRunningApps();
    void KillGPUApps();

}
