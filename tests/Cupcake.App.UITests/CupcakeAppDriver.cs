using System.Reflection;
using Cupcake.Core.Navigation;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using FlaUI.UIA3;

namespace Cupcake.App.UITests;

public sealed class CupcakeAppDriver : IDisposable
{
    private const int LogicalWidth = 1200;
    private const int LogicalHeight = 700;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);
    private readonly Application application;
    private readonly UIA3Automation automation = new();

    public CupcakeAppDriver()
    {
        NativeMethods.SetProcessDpiAwarenessContext(NativeMethods.PerMonitorAwareV2);
        var executable = typeof(CupcakeAppDriver).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(attribute => attribute.Key == "CupcakeExecutable").Value!;
        if (!File.Exists(executable))
        {
            throw new FileNotFoundException("Build Cupcake.App for x64 in the same configuration first.", executable);
        }

        application = Application.Launch(executable);
        try
        {
            Window = application.GetMainWindow(automation, Timeout)
                ?? throw new InvalidOperationException("Cupcake did not show its main window.");
            var handle = Window.Properties.NativeWindowHandle.Value;
            var scale = NativeMethods.GetDpiForWindow(handle) / 96.0;
            NativeMethods.SetWindowPos(
                handle, 0, 0, 0, (int)(LogicalWidth * scale), (int)(LogicalHeight * scale), NativeMethods.NoZOrderNoActivate);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public Window Window { get; }

    public string? SectionTitle =>
        Window.FindFirstDescendant(condition => condition.ByAutomationId("SectionTitle"))?.Name;

    public void Open(AppSection section)
    {
        var item = Retry.WhileNull(
            () => Window.FindFirstDescendant(condition => condition.ByAutomationId($"{section}NavigationItem")),
            Timeout,
            throwOnTimeout: true).Result!;
        item.Patterns.SelectionItem.Pattern.Select();
        Retry.WhileFalse(() => SectionTitle == section.Label(), Timeout, throwOnTimeout: true);
    }

    public void Dispose()
    {
        if (!application.HasExited)
        {
            application.Kill();
        }

        application.Dispose();
        automation.Dispose();
    }
}
