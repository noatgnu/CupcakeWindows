using Cupcake.Core.Editing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace Cupcake.App.Controls;

public sealed partial class CalculatorPad : UserControl
{
    private const int Columns = 8;
    private readonly ArithmeticCalculator calculator = new(TimeProvider.System);
    private readonly Action<string?> changed;
    private readonly TextBlock pending = new() { HorizontalAlignment = HorizontalAlignment.Right };
    private readonly TextBlock entry = new() { HorizontalAlignment = HorizontalAlignment.Right };
    private readonly TextBlock problem = new() { TextWrapping = TextWrapping.Wrap };
    private readonly List<Button> functions = [];
    private readonly List<Button> memory = [];
    private readonly HistoryList history;

    public CalculatorPad(Action<string?> changed)
    {
        this.changed = changed;
        IsTabStop = false;
        history = new HistoryList(index =>
        {
            calculator.Remove(index);
            Update();
        });
        entry.Style = (Style)Application.Current.Resources["TitleTextBlockStyle"];
        AutomationProperties.SetAutomationId(entry, "CalculatorEntry");
        AutomationProperties.SetLiveSetting(entry, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite);
        AutomationProperties.SetAutomationId(problem, "CalculatorProblem");
        var angle = new ToggleSwitch { Header = "Angles", OnContent = "Degrees", OffContent = "Radians", IsOn = true };
        angle.Toggled += (_, _) => calculator.UsesDegrees = angle.IsOn;
        Content = new StackPanel { Spacing = 8, Children = { pending, entry, problem, CreateKeys(), angle, history } };
        CharacterReceived += OnCharacter;
        Update();
    }

    private Grid CreateKeys()
    {
        var grid = new Grid { ColumnSpacing = 4, RowSpacing = 4 };
        (string Text, string Name, Action Press, List<Button>? Group)[] keys =
        [
            Function("sin", "Sine", "sin"), Function("cos", "Cosine", "cos"), Function("tan", "Tangent", "tan"), Memory("MC", MemoryKey.Clear),
            Plain("C", "Clear", calculator.Clear), Plain("CE", "Clear entry", calculator.ClearEntry),
            Plain("⌫", "Delete", calculator.Delete), Operator("÷", "Divide", "/"),
            Function("sin⁻¹", "Inverse sine", "asin"), Function("cos⁻¹", "Inverse cosine", "acos"), Function("tan⁻¹", "Inverse tangent", "atan"),
            Memory("MR", MemoryKey.Recall), Digit(7), Digit(8), Digit(9), Operator("×", "Multiply", "*"),
            Function("log₂", "Log base 2", "log2"), Function("log", "Log base 10", "log10"), Function("ln", "Natural log", "ln"),
            Memory("M+", MemoryKey.Add), Digit(4), Digit(5), Digit(6), Operator("−", "Subtract", "-"),
            Function("√", "Square root", "sqrt"), Function("x²", "Square", "square"), Function("eˣ", "Exponential", "exp"),
            Memory("M−", MemoryKey.Subtract), Digit(1), Digit(2), Digit(3), Operator("+", "Add", "+"),
            Function("|x|", "Absolute value", "abs"), Function("1/x", "Reciprocal", "reciprocal"), Function("x!", "Factorial", "factorial"),
            Memory("MS", MemoryKey.Store), Plain("±", "Change sign", calculator.ChangeSign), Digit(0), Plain(".", "Point", calculator.Point),
            Plain("=", "Equals", calculator.Equal),
            ("π", "Pi", calculator.InsertPi, functions), Operator("xʸ", "Power", "^"),
        ];
        for (var column = 0; column < Columns; column++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 60 });
        }

        for (var index = 0; index < keys.Length; index++)
        {
            var (text, name, press, group) = keys[index];
            if (index % Columns == 0)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            }

            var button = new Button { Content = text, HorizontalAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetName(button, name);
            button.Click += (_, _) => Press(press);
            group?.Add(button);
            Grid.SetColumn(button, index % Columns);
            Grid.SetRow(button, index / Columns);
            grid.Children.Add(button);
        }

        return grid;

        (string, string, Action, List<Button>?) Digit(int digit) => ($"{digit}", $"{digit}", () => calculator.Digit(digit), null);

        (string, string, Action, List<Button>?) Plain(string text, string name, Action press) => (text, name, press, null);

        (string, string, Action, List<Button>?) Operator(string text, string name, string operation) =>
            (text, name, () => calculator.Operate(operation), null);

        (string, string, Action, List<Button>?) Function(string text, string name, string function) =>
            (text, name, () => calculator.Apply(function), functions);

        (string, string, Action, List<Button>?) Memory(string text, MemoryKey key) =>
            (text, $"Memory {key}", () => calculator.UseMemory(key), key is MemoryKey.Clear or MemoryKey.Recall ? memory : null);
    }

    private void OnCharacter(UIElement sender, CharacterReceivedRoutedEventArgs e)
    {
        Action? press = e.Character switch
        {
            >= '0' and <= '9' => () => calculator.Digit(e.Character - '0'),
            '.' or ',' => calculator.Point,
            '+' or '-' or '*' or '/' or '^' => () => calculator.Operate(e.Character.ToString()),
            '=' => calculator.Equal,
            '\b' => calculator.Delete,
            _ => null,
        };
        if (press is not null)
        {
            Press(press);
            e.Handled = true;
        }
    }

    private void Press(Action press)
    {
        press();
        Update();
    }

    private void Update()
    {
        pending.Text = calculator.Pending.Length == 0 ? " " : calculator.Pending;
        entry.Text = calculator.Entry;
        problem.Text = calculator.Problem;
        problem.Visibility = Show.IfText(calculator.Problem);
        functions.ForEach(button => button.IsEnabled = calculator.TakesFunctions);
        memory.ForEach(button => button.IsEnabled = calculator.HasMemory);
        history.Show(calculator.History);
        changed(calculator.Json);
    }
}
