namespace Ma2ApcMini.App.Services;

/// <summary>Only one copy may talk to the APC mini; a second start just exits.</summary>
public static class SingleInstance
{
    public static IDisposable? TryAcquire()
    {
        var path = Path.Combine(AppInfo.DataDir, "instance.lock");
        try
        {
            return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
        }
        catch (IOException)
        {
            return null;
        }
    }
}
