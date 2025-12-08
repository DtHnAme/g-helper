
namespace GHelper.PawnIo;

internal class RyzenSmu
{
    private readonly PawnIo _pawnIo = PawnIo.LoadModuleFromResource(typeof(RyzenSmu).Assembly, $"{nameof(GHelper)}.Resources.PawnIo.RyzenSMU.bin");

    public uint GetSmuVersion()
    {
        var outArray = _pawnIo.Execute("ioctl_get_smu_version", [], 1);
        var version = (uint)outArray[0];

        return version;
    }

    public long GetCodeName()
    {
        var outArray = _pawnIo.Execute("ioctl_get_code_name", [], 1);
        return outArray[0];
    }

    public bool ReadSmuRegister(uint addr, ref uint data)
    {
        var outArray = new long[2];
        var res = _pawnIo.ExecuteHr("ioctl_read_smu_register", [addr], 1, outArray, 1, out _);
        data = (uint)outArray[0];
        return res == 0;
    }
    
    public bool WriteSmuRegister(uint addr, uint data)
    {
        return _pawnIo.ExecuteHr("ioctl_write_smu_register", [addr, data], 2, [], 0, out _) == 0;
    }

    public long[] ReadPmTable(int size)
    {
        var outArray = _pawnIo.Execute("ioctl_read_pm_table", [], size);
        return outArray;
    }

    public void UpdatePmTable()
    {
        _pawnIo.Execute("ioctl_update_pm_table", [], 0);
    }

    public void ResolvePmTable(out uint version, out uint tableBase)
    {
        var outArray = _pawnIo.Execute("ioctl_resolve_pm_table", [], 2);
        version = (uint)outArray[0];
        tableBase = (uint)outArray[1];
    }

    public void Close() => _pawnIo.Close();
}
