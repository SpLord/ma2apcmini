namespace Ma2ApcMini.Core.Device;

public enum DeviceModel
{
    Mk1,
    Mk2,
}

/// <summary>
/// Note numbers of the controls on the two APC mini generations.
/// The 8x8 pad grid (notes 0-63, note 0 = bottom left) and the nine faders
/// (CC 48-56) are the same on both.
/// </summary>
public sealed record DeviceProfile(
    DeviceModel Model,
    string DisplayName,
    int TrackBase,
    int SceneBase,
    int ShiftNote)
{
    public const int PadCount = 64;
    public const int FaderCcBase = 48;
    public const int MasterFaderCc = 56;
    public const int ButtonsPerRow = 8;

    public static readonly DeviceProfile Mk1 = new(DeviceModel.Mk1, "APC mini", 64, 82, 98);
    public static readonly DeviceProfile Mk2 = new(DeviceModel.Mk2, "APC mini mk2", 100, 112, 122);

    public static DeviceProfile For(DeviceModel model) => model == DeviceModel.Mk1 ? Mk1 : Mk2;

    public bool IsPad(int note) => note >= 0 && note < PadCount;
    public bool IsTrack(int note) => note >= TrackBase && note < TrackBase + ButtonsPerRow;
    public bool IsScene(int note) => note >= SceneBase && note < SceneBase + ButtonsPerRow;

    /// <summary>All notes that carry an LED.</summary>
    public IEnumerable<int> LedNotes()
    {
        for (var n = 0; n < PadCount; n++) yield return n;
        for (var i = 0; i < ButtonsPerRow; i++) yield return TrackBase + i;
        for (var i = 0; i < ButtonsPerRow; i++) yield return SceneBase + i;
    }
}
