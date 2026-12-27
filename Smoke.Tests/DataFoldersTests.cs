using Xunit;
using Smoke.Data;

namespace Smoke.Tests;

/// <summary>A test run must never read or write the workspace of the person running it.</summary>
public sealed class DataFoldersTests
{
    [Fact]
    public void The_test_run_keeps_its_data_in_its_own_folder()
    {
        Assert.True(DataFolders.IsOverridden);
        Assert.StartsWith(TestDataRoot.Path, DataWorkspaces.LocalRoot);
        Assert.StartsWith(TestDataRoot.Path, DataWorkspaces.RoamingRoot);
    }
}
