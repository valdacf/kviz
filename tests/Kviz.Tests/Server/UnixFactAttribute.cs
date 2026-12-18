namespace Kviz.Tests.Server;

// File modes and symlinks behave differently on Windows, where these tests are skipped.
public sealed class UnixFactAttribute : FactAttribute
{
    public UnixFactAttribute()
    {
        if (OperatingSystem.IsWindows()) Skip = "Needs Unix file modes and symlinks.";
    }
}
