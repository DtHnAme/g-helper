namespace GHelper.Fan;

public interface IFanCalibration
{
    Fans fansForm { get; set; }
    public void StartCalibration();
    public void FinishCalibration();
}