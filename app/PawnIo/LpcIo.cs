namespace GHelper.PawnIo;

internal class LpcIo
{
    private readonly PawnIo _pawnIo = PawnIo.LoadModuleFromResource(typeof(LpcIo).Assembly, $"{nameof(GHelper)}.Resources.PawnIo.LpcIO.bin");

    private readonly long[] _singleArgArray = new long[1];
    private readonly long[] _doubleArgArray = new long[2];

    public void SelectSlot(int slot)
    {
        _singleArgArray[0] = slot;
        _pawnIo.Execute("ioctl_select_slot", _singleArgArray, 0);
    }

    public void FindBars()
    {
        _pawnIo.Execute("ioctl_find_bars", [], 0);
    }

    public byte ReadPort(ushort port)
    {
        _singleArgArray[0] = port;
        return (byte)_pawnIo.Execute("ioctl_pio_inb", _singleArgArray, 1)[0];
    }

    public void WritePort(ushort port, byte value)
    {
        _doubleArgArray[0] = port;
        _doubleArgArray[1] = value;
        _pawnIo.Execute("ioctl_pio_outb", _doubleArgArray, 0);
    }

    public byte ReadByte(byte register)
    {
        _singleArgArray[0] = register;
        return (byte)_pawnIo.Execute("ioctl_superio_inb", _singleArgArray, 1)[0];
    }

    public ushort ReadWord(ushort register)
    {
        _singleArgArray[0] = register;
        return (ushort)_pawnIo.Execute("ioctl_superio_inw", _singleArgArray, 1)[0];
    }

    public void WriteByte(byte register, byte value)
    {
        _doubleArgArray[0] = register;
        _doubleArgArray[1] = value;
        _pawnIo.Execute("ioctl_superio_outb", _doubleArgArray, 0);
    }

    public void Close() => _pawnIo.Close();
}
