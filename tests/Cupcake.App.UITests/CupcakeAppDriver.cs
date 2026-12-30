using System.Diagnostics;
using System.Reflection;
using Cupcake.Core.Auth;
using Cupcake.Core.Navigation;
using Cupcake.Core.Storage;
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
    private readonly string dataRoot = Directory.CreateTempSubdirectory("cupcake-ui-tests-").FullName;
    private Application? application;
    private readonly UIA3Automation automation = new();

    public CupcakeAppDriver()
    {
        try
        {
            Window = Launch();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public Window Window { get; private set; }

    public InstanceRegistry Instances => new(new LocalDataPaths(dataRoot).InstancesFile);

    public string? SectionTitle => Find("SectionTitle")?.Name;

    public void BlockSavingInstances() => Directory.CreateDirectory(new LocalDataPaths(dataRoot).InstancesFile);

    public bool HasNotebook(KnownAccount account) =>
        File.Exists(new LocalDataPaths(dataRoot).ServerNotebook(account.Instance.Id, account.User.Id).DatabaseFile);

    public void DamageOfflineNotebook()
    {
        var file = new LocalDataPaths(dataRoot).StandaloneNotebook.DatabaseFile;
        File.Delete($"{file}-wal");
        File.Delete($"{file}-shm");
        File.WriteAllText(file, new string('x', 5000));
    }

    public void Restart(Action? whileClosed = null)
    {
        Stop();
        whileClosed?.Invoke();
        Window = Launch();
    }

    public AutomationElement WaitFor(string automationId) =>
        Retry.WhileNull(
            () => Find(automationId),
            Timeout,
            throwOnTimeout: true,
            timeoutMessage: $"{automationId} did not appear.").Result!;

    public void WaitForText(string text) =>
        Retry.WhileNull(
            () => Window.FindFirstDescendant(condition => condition.ByName(text)),
            Timeout,
            throwOnTimeout: true,
            timeoutMessage: $"\"{text}\" did not appear.");

    public void Press(string automationId)
    {
        var button = WaitFor(automationId);
        Retry.WhileFalse(() => button.IsEnabled, Timeout, throwOnTimeout: true, timeoutMessage: $"{automationId} stayed disabled.");
        button.Patterns.Invoke.Pattern.Invoke();
    }

    public void OpenKnownNotebook(string title) =>
        Retry.WhileNull(
            () => Window.FindFirstDescendant(condition => condition.ByAutomationId("KnownNotebookButton").And(condition.ByName(title))),
            Timeout,
            throwOnTimeout: true,
            timeoutMessage: $"\"{title}\" is not listed.").Result!.Patterns.Invoke.Pattern.Invoke();

    public void Enter(string automationId, string text) => WaitFor(automationId).Patterns.Value.Pattern.SetValue(text);

    public void ContinueOffline()
    {
        Press("ContinueOfflineButton");
        WaitFor("SectionTitle");
    }

    public void Open(AppSection section)
    {
        WaitFor($"{section}NavigationItem").Patterns.SelectionItem.Pattern.Select();
        Retry.WhileFalse(() => SectionTitle == section.Label(), Timeout, throwOnTimeout: true);
    }

    public void Dispose()
    {
        Stop();
        automation.Dispose();
        CredentialLocker.RemoveAll(Instances.Load().Accounts);
        Directory.Delete(dataRoot, recursive: true);
    }

    private AutomationElement? Find(string automationId) =>
        Window.FindFirstDescendant(condition => condition.ByAutomationId(automationId));

    private void Stop()
    {
        if (application is null)
        {
            return;
        }

        if (!application.HasExited)
        {
            using var process = Process.GetProcessById(application.ProcessId);
            process.Kill();
            process.WaitForExit(Timeout);
        }

        application.Dispose();
        application = null;
    }

    private Window Launch()
    {
        NativeMethods.SetProcessDpiAwarenessContext(NativeMethods.PerMonitorAwareV2);
        var executable = typeof(CupcakeAppDriver).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(attribute => attribute.Key == "CupcakeExecutable").Value!;
        if (!File.Exists(executable))
        {
            throw new FileNotFoundException("Build Cupcake.App for x64 in the same configuration first.", executable);
        }

        var start = new ProcessStartInfo(executable);
        start.ArgumentList.Add("--data-root");
        start.ArgumentList.Add(dataRoot);
        application = Application.Launch(start);
        var window = application.GetMainWindow(automation, Timeout)
            ?? throw new InvalidOperationException("Cupcake did not show its main window.");
        var handle = window.Properties.NativeWindowHandle.Value;
        var scale = NativeMethods.GetDpiForWindow(handle) / 96.0;
        NativeMethods.SetWindowPos(
            handle, 0, 0, 0, (int)(LogicalWidth * scale), (int)(LogicalHeight * scale), NativeMethods.NoZOrderNoActivate);
        return window;
    }
}
