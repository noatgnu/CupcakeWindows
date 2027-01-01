using System.Diagnostics;
using System.Reflection;
using Cupcake.Core.Auth;
using Cupcake.Core.Navigation;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Storage;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using FlaUI.UIA3;

namespace Cupcake.App.UITests;

public sealed class CupcakeAppDriver : IDisposable
{
    private const ushort DownArrow = 0x50;
    private const int LogicalWidth = 1200;
    private const int LogicalHeight = 700;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);
    private readonly string dataRoot = Directory.CreateTempSubdirectory("cupcake-ui-tests-").FullName;
    private readonly string[] options;
    private Application? application;
    private readonly UIA3Automation automation = new();

    public CupcakeAppDriver(params string[] options)
    {
        this.options = options.Length == 0 ? ["--no-reference-prompt"] : options;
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

    public T ReadOfflineNotebook<T>(Func<NotebookContext, T> read)
    {
        var notebook = new NotebookLibrary(new LocalDataPaths(dataRoot)).OpenStandalone();
        try
        {
            using var context = notebook.CreateContext();
            return read(context);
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

    public void WaitForNo(string automationId) =>
        Retry.WhileNotNull(
            () => Find(automationId),
            Timeout,
            throwOnTimeout: true,
            timeoutMessage: $"{automationId} stayed on screen.");

    public void WaitForText(string text) =>
        Retry.WhileNull(
            () => Window.FindFirstDescendant(condition => condition.ByName(text)),
            Timeout,
            throwOnTimeout: true,
            timeoutMessage: $"\"{text}\" did not appear.");

    public void WaitForTextStarting(string start) => Retry.WhileNull(
        () => Window.FindAllDescendants(condition => condition.ByControlType(ControlType.Text))
            .FirstOrDefault(text => text.Properties.Name.ValueOrDefault?.StartsWith(start, StringComparison.Ordinal) == true),
        Timeout,
        throwOnTimeout: true,
        timeoutMessage: $"Nothing starting with \"{start}\" appeared.");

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

    public void WaitForFocus(string name) => Retry.WhileFalse(
        () => Window.FindFirstDescendant(condition => condition.ByName(name))?.Properties.HasKeyboardFocus.ValueOrDefault ?? false,
        Timeout,
        throwOnTimeout: true,
        timeoutMessage: $"\"{name}\" never had the keyboard focus.");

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

    public void OpenLink(string title) => WaitForLink(title).Patterns.Invoke.Pattern.Invoke();

    public AutomationElement WaitForLink(string title) => Retry.WhileNull(
        () => Window.FindFirstDescendant(condition => condition.ByAutomationId("DetailLink").And(condition.ByName(title))),
        Timeout,
        throwOnTimeout: true,
        timeoutMessage: $"\"{title}\" is not linked.").Result!;

    public void Choose(string automationId, int index) => WaitFor(automationId).AsComboBox().Select(index);

    public void Toggle(string automationId) => WaitFor(automationId).Patterns.Toggle.Pattern.Toggle();

    public void PressCheck(string automationId, string name) => Retry.WhileNull(
        () => Window.FindFirstDescendant(condition => condition.ByAutomationId(automationId).And(condition.ByName(name))),
        Timeout,
        throwOnTimeout: true,
        timeoutMessage: $"\"{name}\" did not appear.").Result!.Patterns.Toggle.Pattern.Toggle();

    public void PressEscape()
    {
        Window.SetForeground();
        Keyboard.Type(VirtualKeyShort.ESCAPE);
    }

    public void SwitchTo(string title)
    {
        Window = Retry.WhileNull(
            () => automation.GetDesktop()
                .FindAllChildren(condition => condition.ByProcessId(application!.ProcessId).And(condition.ByName(title)))
                .FirstOrDefault()?.AsWindow(),
            Timeout,
            throwOnTimeout: true,
            timeoutMessage: $"The window \"{title}\" did not open.").Result!;
        Window.SetForeground();
    }

    public int CountWindows(string title) => automation.GetDesktop()
        .FindAllChildren(condition => condition.ByProcessId(application!.ProcessId).And(condition.ByName(title))).Length;

    public void WaitForNoWindow(string title) => Retry.WhileFalse(
        () => CountWindows(title) == 0,
        Timeout,
        throwOnTimeout: true,
        timeoutMessage: $"The window \"{title}\" stayed open.");

    public void Resize(int logicalWidth, int logicalHeight) => Resize(Window, logicalWidth, logicalHeight);

    public void Press(string automationId)
    {
        var button = WaitFor(automationId);
        Retry.WhileFalse(() => button.IsEnabled, Timeout, throwOnTimeout: true, timeoutMessage: $"{automationId} stayed disabled.");
        button.Patterns.Invoke.Pattern.Invoke();
    }

    public void PressEdit(string name) => PressNamed("EditButton", name);

    public void PressFirstEdit(string label) => Retry.WhileNull(
        () => Window.FindAllDescendants(condition => condition.ByAutomationId("EditButton"))
            .FirstOrDefault(button => button.Name.StartsWith(label, StringComparison.Ordinal)),
        Timeout,
        throwOnTimeout: true,
        timeoutMessage: $"\"{label}\" did not appear.").Result!.Patterns.Invoke.Pattern.Invoke();

    public void PressNamed(string automationId, string name) => Retry.WhileNull(
        () => Window.FindFirstDescendant(condition => condition.ByAutomationId(automationId).And(condition.ByName(name))),
        Timeout,
        throwOnTimeout: true,
        timeoutMessage: $"\"{name}\" did not appear.").Result!.Patterns.Invoke.Pattern.Invoke();

    public void ChooseEdit(string label, string? subject = null)
    {
        PressNamed("MoreEditsButton", subject is null ? "More actions" : $"More actions, {subject}");
        PressNamed("EditMenuItem", label);
    }

    public void ChooseListEdit(string label)
    {
        PressNamed("MoreEditsButton", "More list actions");
        PressNamed("EditMenuItem", label);
    }

    public void ChooseEditStarting(string start)
    {
        PressNamed("MoreEditsButton", "More actions");
        Retry.WhileNull(
            () => Window.FindAllDescendants(condition => condition.ByAutomationId("EditMenuItem"))
                .FirstOrDefault(item => item.Properties.Name.ValueOrDefault?.StartsWith(start, StringComparison.Ordinal) == true),
            Timeout,
            throwOnTimeout: true,
            timeoutMessage: $"\"{start}\" did not appear.").Result!.Patterns.Invoke.Pattern.Invoke();
    }

    public void PressListed(string listId, string name) => Retry.WhileNull(
        () => Find(listId)?.FindFirstDescendant(condition => condition.ByControlType(ControlType.ListItem).And(condition.ByName(name))),
        Timeout,
        throwOnTimeout: true,
        timeoutMessage: $"\"{name}\" is not listed in {listId}.").Result!.Patterns.Invoke.Pattern.Invoke();

    public void PressKey(string name) => Retry.WhileNull(
        () => Find("EditDialog")?.FindFirstDescendant(condition => condition.ByControlType(ControlType.Button).And(condition.ByName(name))),
        Timeout,
        throwOnTimeout: true,
        timeoutMessage: $"The dialog has no \"{name}\" button.").Result!.Patterns.Invoke.Pattern.Invoke();

    public void Submit()
    {
        Press("PrimaryButton");
        Retry.WhileNotNull(() => Find("EditDialog"), Timeout, throwOnTimeout: true, timeoutMessage: "The dialog stayed open.");
    }

    public void CancelPrinting(string title)
    {
        Retry.WhileNull(
            () => PrintDialog(title)?.FindFirstDescendant(condition => condition.ByAutomationId("CloseButton")),
            Timeout,
            throwOnTimeout: true,
            timeoutMessage: "The print dialog did not appear.").Result!.Patterns.Invoke.Pattern.Invoke();
        Retry.WhileNotNull(() => PrintDialog(title), Timeout, throwOnTimeout: true, timeoutMessage: "The print dialog stayed open.");
    }

    public void SaveFileAs(string path)
    {
        var dialog = Retry.WhileNull(
            () => Window.FindFirstDescendant(condition => condition.ByClassName("#32770")),
            Timeout,
            throwOnTimeout: true,
            timeoutMessage: "The save dialog did not appear.").Result!;
        Retry.WhileNull(
            () => dialog.FindFirstDescendant(condition => condition.ByControlType(ControlType.Edit).And(condition.ByAutomationId("1001"))),
            Timeout,
            throwOnTimeout: true).Result!.Patterns.Value.Pattern.SetValue(path);
        dialog.FindFirstDescendant(condition => condition.ByControlType(ControlType.Button).And(condition.ByAutomationId("1")))!
            .Patterns.Invoke.Pattern.Invoke();
        Retry.WhileFalse(() => File.Exists(path) && new FileInfo(path).Length > 0, Timeout, throwOnTimeout: true, timeoutMessage: "The file was not saved.");
    }

    public void SelectOption(string name) => Retry.WhileNull(
        () => Find("EditDialog")?.FindFirstDescendant(condition => condition.ByControlType(ControlType.ListItem).And(condition.ByName(name))),
        Timeout,
        throwOnTimeout: true,
        timeoutMessage: $"\"{name}\" is not offered.").Result!.Patterns.SelectionItem.Pattern.AddToSelection();

    public void WaitForSuggestion(string name) => Retry.WhileNull(
        () => Window.FindFirstDescendant(condition => condition.ByControlType(ControlType.ListItem).And(condition.ByName(name))),
        Timeout,
        throwOnTimeout: true,
        timeoutMessage: $"\"{name}\" is not suggested.");

    public void MoveFocusTo(string automationId)
    {
        var target = WaitFor(automationId);
        var editor = target.FindFirstDescendant(condition => condition.ByControlType(ControlType.Edit)) ?? target;
        editor.Focus();
        Retry.WhileFalse(() => editor.Properties.HasKeyboardFocus.Value, Timeout, throwOnTimeout: true, timeoutMessage: $"{automationId} did not take the focus.");
    }

    public void ChooseSuggestion(string name) => Retry.WhileNull(
        () => Window.FindFirstDescendant(condition => condition.ByControlType(ControlType.ListItem).And(condition.ByName(name))),
        Timeout,
        throwOnTimeout: true,
        timeoutMessage: $"\"{name}\" is not suggested.").Result!.Patterns.Invoke.Pattern.Invoke();

    public void PressCell(string column, int sample) => WaitForCell(column, sample, "").Patterns.Invoke.Pattern.Invoke();

    public AutomationElement WaitForCell(string column, int sample, string start) => Retry.WhileNull(
        () => Find("SheetGrid")?.FindAllDescendants(condition => condition.ByAutomationId("SheetCell"))
            .FirstOrDefault(cell => cell.Name.StartsWith($"{column}, sample {sample}, {start}", StringComparison.Ordinal)),
        Timeout,
        throwOnTimeout: true,
        timeoutMessage: $"{column}, sample {sample} never showed \"{start}\".").Result!;

    public void PressKeys(string column, int sample, params VirtualKeyShort[] keys)
    {
        FocusCell(column, sample);
        Keyboard.TypeSimultaneously(keys);
    }

    public void StretchDown(string column, int sample)
    {
        FocusCell(column, sample);
        using (Keyboard.Pressing(VirtualKeyShort.SHIFT))
        {
            Keyboard.TypeScanCode(DownArrow, isExtendedKey: true);
        }
    }

    public void Dismiss()
    {
        Press("CloseButton");
        Retry.WhileNotNull(() => Find("EditDialog"), Timeout, throwOnTimeout: true, timeoutMessage: "The dialog stayed open.");
    }

    public void CloseRecordDialog()
    {
        Press("CloseButton");
        Retry.WhileNotNull(() => Find("RecordDialog"), Timeout, throwOnTimeout: true, timeoutMessage: "The dialog stayed open.");
    }

    public void Draw(string automationId)
    {
        var area = WaitFor(automationId).BoundingRectangle;
        Window.SetForeground();
        Mouse.Drag(
            new System.Drawing.Point(area.Left + (area.Width / 4), area.Top + (area.Height / 4)),
            new System.Drawing.Point(area.Left + (area.Width / 2), area.Top + (area.Height / 2)));
    }

    public void OpenKnownNotebook(string title) =>
        Retry.WhileNull(
            () => Window.FindFirstDescendant(condition => condition.ByAutomationId("KnownNotebookButton").And(condition.ByName(title))),
            Timeout,
            throwOnTimeout: true,
            timeoutMessage: $"\"{title}\" is not listed.").Result!.Patterns.Invoke.Pattern.Invoke();

    public void Enter(string automationId, string text) => WaitFor(automationId).Patterns.Value.Pattern.SetValue(text);

    public void EnterText(string automationId, string text)
    {
        EditorOf(WaitFor(automationId)).Patterns.Value.Pattern.SetValue(text);
    }

    public void WaitForFieldText(string automationId, string text) => Retry.WhileFalse(
        () => EditorOf(WaitFor(automationId)).Patterns.Value.Pattern.Value.Value == text,
        Timeout,
        throwOnTimeout: true,
        timeoutMessage: $"{automationId} never held \"{text}\".");

    public void EnterNumber(string automationId, double number) => WaitFor(automationId).Patterns.RangeValue.Pattern.SetValue(number);

    public void ChooseItem(string automationId, string item) => Retry.WhileNull(
        () => WaitFor(automationId).AsComboBox().Select(item),
        Timeout,
        throwOnTimeout: true,
        timeoutMessage: $"{automationId} does not offer \"{item}\".");

    public void ChooseIn(string label, string item) => Retry.WhileNull(
        () => Window.FindFirstDescendant(condition => condition.ByAutomationId("DetailPicker").And(condition.ByName(label)))?.AsComboBox().Select(item),
        Timeout,
        throwOnTimeout: true,
        timeoutMessage: $"{label} does not offer \"{item}\".");

    public void Type(string automationId, string text)
    {
        var field = WaitFor(automationId);
        Window.SetForeground();
        field.Focus();
        Retry.WhileFalse(() => field.Properties.HasKeyboardFocus.Value, Timeout, throwOnTimeout: true);
        Keyboard.Type(text);
    }

    public void ChoosePerson(string automationId, string username)
    {
        Window.SetForeground();
        MoveFocusTo(automationId);
        Keyboard.Type(username);
        WaitForSuggestion(username);
        Keyboard.Type(VirtualKeyShort.ENTER);
    }

    public void PressEnterOn(string automationId)
    {
        var item = WaitFor(automationId);
        Window.SetForeground();
        item.Focus();
        Retry.WhileFalse(() => item.Properties.HasKeyboardFocus.Value, Timeout, throwOnTimeout: true);
        Keyboard.Type(VirtualKeyShort.ENTER);
    }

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
        var item = $"{section}NavigationItem";
        if (Find(item) is null)
        {
            Press("TogglePaneButton");
        }

        WaitFor(item).Patterns.SelectionItem.Pattern.Select();
        Retry.WhileFalse(() => SectionTitle == section.Label(), Timeout, throwOnTimeout: true);
    }

    public void Dispose()
    {
        Stop();
        automation.Dispose();
        CredentialLocker.RemoveAll(Instances.Load().Accounts);
        Directory.Delete(dataRoot, recursive: true);
    }

    private static AutomationElement EditorOf(AutomationElement field) =>
        field.ControlType == ControlType.Edit ? field : field.FindFirstDescendant(condition => condition.ByControlType(ControlType.Edit))!;

    private void FocusCell(string column, int sample)
    {
        var cell = WaitForCell(column, sample, "");
        Window.SetForeground();
        cell.Focus();
        Retry.WhileFalse(() => cell.Properties.HasKeyboardFocus.Value, Timeout, throwOnTimeout: true);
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

    private AutomationElement? PrintDialog(string title) => automation.GetDesktop().FindAllChildren().Concat(Window.FindAllChildren())
        .FirstOrDefault(window => window.Properties.Name.ValueOrDefault == $"{title} - Print");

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
        foreach (var option in options)
        {
            start.ArgumentList.Add(option);
        }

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
