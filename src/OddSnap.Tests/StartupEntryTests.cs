using OddSnap.Services;
using Xunit;

namespace OddSnap.Tests;

public sealed class StartupEntryTests
{
    [Theory]
    [InlineData(@"""C:\Apps\OddSnap.exe"" --autostart", @"C:\Apps\OddSnap.exe")]
    [InlineData(@"""C:\Apps\OddSnap.exe""", @"C:\Apps\OddSnap.exe")]
    [InlineData(@"C:\Apps\OddSnap.exe", @"C:\Apps\OddSnap.exe")]
    [InlineData("  ", null)]
    public void StartupCommandGivesBackTheProgramPath(string command, string? expected)
    {
        Assert.Equal(expected, UninstallService.ExtractStartupExe(command));
    }
}
