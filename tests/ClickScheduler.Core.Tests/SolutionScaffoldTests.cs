using System.Reflection;
using System.Runtime.Versioning;
using Xunit;

namespace ClickScheduler.Core.Tests;

// The scaffold has no runtime behaviour to exercise, so these tests pin the
// structural invariants the rest of the Epic depends on: a working in-container
// test loop, and a Core assembly that stays platform-neutral. The Core assembly
// is loaded by name rather than by a compile-time type reference so the surface
// is identical before and after the scaffold is built; before it is built the
// load fails and the guards go red.
public class SolutionScaffoldTests
{
    private const string CoreAssemblyName = "ClickScheduler.Core";
    private const string AppAssemblyName = "ClickScheduler.App";

    // Windows-only dependencies that must never reach the platform-neutral Core.
    private static readonly string[] WindowsOnlyAssemblies =
    {
        "System.Windows.Forms",
        "FlaUI.Core",
        "FlaUI.UIA3",
    };

    [Fact]
    public void The_container_test_loop_runs()
    {
        // Proves dotnet test executes this project inside the Linux container.
        Assert.True(true);
    }

    [Fact]
    public void Core_assembly_targets_platform_neutral_net8()
    {
        var core = LoadCore();
        var target = core.GetCustomAttribute<TargetFrameworkAttribute>();

        Assert.NotNull(target);
        Assert.Equal(".NETCoreApp,Version=v8.0", target!.FrameworkName);
        Assert.DoesNotContain("Windows", target.FrameworkName, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Core_does_not_reference_the_App_assembly()
    {
        var referenced = LoadCore()
            .GetReferencedAssemblies()
            .Select(a => a.Name);

        Assert.DoesNotContain(AppAssemblyName, referenced);
    }

    [Fact]
    public void Core_has_no_windows_only_dependency()
    {
        var referenced = LoadCore()
            .GetReferencedAssemblies()
            .Select(a => a.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var windowsOnly in WindowsOnlyAssemblies)
        {
            Assert.DoesNotContain(windowsOnly, referenced);
        }
    }

    private static Assembly LoadCore()
    {
        try
        {
            return Assembly.Load(new AssemblyName(CoreAssemblyName));
        }
        catch (Exception ex)
        {
            throw new Xunit.Sdk.XunitException(
                $"{CoreAssemblyName} could not be loaded; the solution scaffold is not built. ({ex.Message})");
        }
    }
}
