using System;
using System.IO;
using System.Runtime.CompilerServices;

namespace Stokendra.Tests;

internal static class TestProcessSandbox
{
    internal static readonly string RootDir = Path.Combine(
        Path.GetTempPath(),
        $"Stokendra_TestRun_{Guid.NewGuid():N}");

    [ModuleInitializer]
    internal static void Initialize()
    {
        Directory.CreateDirectory(RootDir);
        AppPaths.TestDataRootOverride = RootDir;

        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try
            {
                if (Directory.Exists(RootDir))
                {
                    Directory.Delete(RootDir, recursive: true);
                }
            }
            catch { }
        };
    }
}

public class TestSandbox : IDisposable
{
    private readonly string _testSandboxDir;

    public TestSandbox()
    {
        // Create a unique temporary directory for this test class instance
        _testSandboxDir = Path.Combine(Path.GetTempPath(), $"Stokendra_Test_Sandbox_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_testSandboxDir);

        // Redirect the application paths to the clean sandbox folder
        AppPaths.TestDataRootOverride = _testSandboxDir;
    }

    public void Dispose()
    {
        // Restore process-wide test sandbox so other test classes never write to real %LOCALAPPDATA%\Stokendra
        Directory.CreateDirectory(TestProcessSandbox.RootDir);
        AppPaths.TestDataRootOverride = TestProcessSandbox.RootDir;

        // Delete the temporary directory and all files inside it
        try
        {
            if (Directory.Exists(_testSandboxDir))
            {
                Directory.Delete(_testSandboxDir, true);
            }
        }
        catch { }
    }
}
