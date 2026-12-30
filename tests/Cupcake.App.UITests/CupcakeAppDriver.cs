using System.Diagnostics;
using System.Reflection;
using Cupcake.Core.Auth;
using Cupcake.Core.Navigation;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Storage;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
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

    public NotebookPaths OfflinePaths => new LocalDataPaths(dataRoot).StandaloneNotebook;

    public void BlockSavingInstances() => Directory.CreateDirectory(new LocalDataPaths(dataRoot).InstancesFile);

    public bool HasNotebook(KnownAccount account) =>
        File.Exists(new LocalDataPaths(dataRoot).ServerNotebook(account.Instance.Id, account.User.Id).DatabaseFile);

    public void ChangeOfflineNotebook(Func<NotebookContext, Task> change) =>
        ChangeNotebook(new NotebookLibrary(new LocalDataPaths(dataRoot)).OpenStandalone(), change);

    public void ChangeNotebook(KnownAccount account, Func<NotebookContext, Task> change) =>
        ChangeNotebook(new NotebookLibrary(new LocalDataPaths(dataRoot)).OpenServer(account.Key), change);

    public bool HasSentProject(KnownAccount account, string name)
    {
        var notebook = new NotebookLibrary(new LocalDataPaths(dataRoot)).OpenServer(account.Key);
        try
        {
            using var context = notebook.CreateContext();
            return context.Projects.Any(project => project.ProjectName == name && project.ServerId != null);
        }
        finally
        {
            notebook.Close();
        }
    }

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

    public void WaitForNoText(string text) =>
        Retry.WhileNotNull(
            () => Window.FindFirstDescendant(condition => condition.ByName(text)),
            Timeout,
            throwOnTimeout: true,
            timeoutMessage: $"\"{text}\" stayed on screen.");

    public void WaitForPicture(string name) => Retry.WhileNull(
        () => Window.FindFirstDescendant(condition => condition.ByControlType(ControlType.Image).And(condition.ByName(name))),
        Timeout,
        throwOnTimeout: true,
        timeoutMessage: $"\"{name}\" shows no picture.");

    public void WaitForDetail(string title) => Retry.WhileNull(
        () => Window.FindFirstDescendant(condition => condition.ByAutomationId("DetailTitle").And(condition.ByName(title))),
        Timeout,
        throwOnTimeout: true,
        timeoutMessage: $"\"{title}\" did not open.");

    public void WaitForRows(params string[] titles) => Retry.WhileFalse(
        () => Find("RecordList") is { } list
            && list.FindAllDescendants(condition => condition.ByAutomationId("RowTitle")).Select(row => row.Name).SequenceEqual(titles),
        Timeout,
        throwOnTimeout: true,
        timeoutMessage: $"The list never showed just {string.Join(", ", titles)}.");

    public void OpenRow(string title)
    {
        var row = Retry.WhileNull(
            () => Find("RecordList")?.FindFirstDescendant(
                condition => condition.ByControlType(ControlType.ListItem).And(condition.ByName(title))),
            Timeout,
            throwOnTimeout: true,
            timeoutMessage: $"\"{title}\" is not in the list.").Result!;
        row.Patterns.SelectionItem.Pattern.Select();
    }

    public void OpenLink(string title) => Retry.WhileNull(
        () => Window.FindFirstDescendant(condition => condition.ByAutomationId("DetailLink").And(condition.ByName(title))),
        Timeout,
        throwOnTimeout: true,
        timeoutMessage: $"\"{title}\" is not linked.").Result!.Patterns.Invoke.Pattern.Invoke();

    public void Choose(string automationId, int index) => WaitFor(automationId).AsComboBox().Select(index);

    public void Toggle(string automationId) => WaitFor(automationId).Patterns.Toggle.Pattern.Toggle();

    public void Resize(int logicalWidth, int logicalHeight) => Resize(Window, logicalWidth, logicalHeight);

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

    public void SignIn(string server, string username)
    {
        Enter("ServerUrlField", server);
        Enter("UsernameField", username);
        Enter("PasswordField", "cupcake-test-password");
        Press("SignInButton");
        WaitFor("SectionTitle");
    }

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

    private static void ChangeNotebook(Notebook notebook, Func<NotebookContext, Task> change)
    {
        try
        {
            using var context = notebook.CreateContext();
            change(context).GetAwaiter().GetResult();
            context.SaveChanges();
        }
        finally
        {
            notebook.Close();
        }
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
        Resize(window, LogicalWidth, LogicalHeight);
        return window;
    }

    private static void Resize(Window window, int logicalWidth, int logicalHeight)
    {
        var handle = window.Properties.NativeWindowHandle.Value;
        var scale = NativeMethods.GetDpiForWindow(handle) / 96.0;
        NativeMethods.SetWindowPos(
            handle, 0, 0, 0, (int)(logicalWidth * scale), (int)(logicalHeight * scale), NativeMethods.NoZOrderNoActivate);
    }
}
