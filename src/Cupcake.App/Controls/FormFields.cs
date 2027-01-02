using System.Globalization;
using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Cupcake.App.Controls;

public sealed class FormFields
{
    private const double MultilineHeight = 120;
    private const double MultilineMaximum = 320;
    private readonly FormValues values;
    private readonly Action<RecordLink>? openLink;
    private readonly List<Func<string?>> checks = [];
    private readonly List<Func<Task>> commits = [];
    private readonly Dictionary<string, Action<string>> texts = [];

    public FormFields(EditForm form, FormValues values, Action<RecordLink>? openLink = null)
    {
        this.values = values;
        this.openLink = openLink;
        var views = form.Fields.ToDictionary(field => field.Key, Create);
        Views = [.. form.Fields.Select(field => views[field.Key])];
        foreach (var field in form.Fields.Where(field => field.ShownWhen.Length > 0))
        {
            Follow();
            Changed += Follow;

            void Follow() => views[field.Key].Visibility = values.IsShown(field) ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    public event Action? Changed;

    public IReadOnlyList<FrameworkElement> Views { get; }

    public string? Problem => checks.Select(check => check()).FirstOrDefault(problem => problem is not null);

    public bool IsEnabled
    {
        set
        {
            foreach (var view in Views.OfType<Control>())
            {
                view.IsEnabled = value;
            }
        }
    }

    public void FocusFirst() => Views.OfType<Control>().FirstOrDefault(view => view is TextBox or PasswordBox or SuggestBox)?.Focus(FocusState.Programmatic);

    public async Task CommitAsync()
    {
        foreach (var commit in commits)
        {
            await commit();
        }
    }

    private FrameworkElement Create(FormField field)
    {
        FrameworkElement view = field switch
        {
            TextField text when text.Search is not null || text.SearchWith is not null || text.Suggestions.Count > 0 => CreateSuggesting(text),
            TextField { IsSecret: true } secret => CreateSecret(secret),
            TextField text => CreateText(text),
            SwitchField toggle => CreateSwitch(toggle),
            DurationField duration => CreateDuration(duration),
            MomentField moment => CreateMoment(moment),
            ChoiceField choice => new OptionPicker(
                choice.Label, choice.Options, choice.Selected is { } chosen ? [chosen] : [], false, choice.EmptyMessage,
                selected =>
                {
                    values[choice.Key] = selected.Count > 0 ? selected[0] : null;
                    Changed?.Invoke();
                }),
            ChecklistField list => new OptionPicker(
                list.Label, list.Options, list.Selected, true, list.EmptyMessage, selected => values[list.Key] = selected),
            PeopleField people => new PeoplePicker(people, selected => values[people.Key] = selected),
            RichTextField rich => CreateRichText(rich),
            NumberField number => CreateNumber(number),
            SliderField slider => CreateSlider(slider),
            ReagentField reagent => CreateReagent(reagent),
            DayField day => CreateDay(day),
            PhotoField photo => CreatePhoto(photo),
            ShareField share => new SharePanel(share.Share),
            ColumnMappingField mapping => new ColumnMappingList(mapping, chosen =>
            {
                values[mapping.Key] = chosen;
                Changed?.Invoke();
            }),
            FavouritesField favourites => CreateFavourites(favourites),
            ProjectValuesField project => new ProjectValuesPanel(project, Set),
            LinkField link => CreateLink(link),
            TableLinkField link => new TableLinkPanel(link),
            FileField file => CreateFile(file),
            VariationsField variations => new VariationList(variations, chosen =>
            {
                values[variations.Key] = chosen;
                Changed?.Invoke();
            }),
            SketchField => new SketchPad(json => values[field.Key] = json),
            CalculatorField { IsMolarity: true } molarity => new MolarityPad(molarity.Reagents, json => values[field.Key] = json),
            CalculatorField => new CalculatorPad(json => values[field.Key] = json),
            _ => throw new ArgumentOutOfRangeException(nameof(field), field, null),
        };
        if (view is not SuggestBox)
        {
            AutomationProperties.SetAutomationId(view, $"{field.Key}Field");
        }

        return view;
    }

    private void Commit(Action commit) => commits.Add(() =>
    {
        commit();
        return Task.CompletedTask;
    });

    private CalendarDatePicker CreateDay(DayField field)
    {
        var picker = new CalendarDatePicker
        {
            Header = field.Label, Date = field.Value is { } day ? new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue)) : null,
        };
        picker.DateChanged += (_, _) =>
            values[field.Key] = picker.Date is { } date ? DateOnly.FromDateTime(date.LocalDateTime) : null;
        return picker;
    }

    private FilePicker CreatePhoto(PhotoField field)
    {
        var picker = new FilePicker(new FileField(field.Key, field.Label, [".png", ".jpg", ".jpeg", ".heic", ".webp", ".bmp"]));
        commits.Add(async () => values[field.Key] = picker.File is { } path ? await Pictures.ShrinkAsync(path) : null);
        return picker;
    }

    private PasswordBox CreateSecret(TextField field)
    {
        var box = new PasswordBox { Header = field.Label };
        box.PasswordChanged += (_, _) => Changed?.Invoke();
        Commit(() => values[field.Key] = box.Password);
        return box;
    }

    private TextBox CreateText(TextField field)
    {
        var box = new TextBox { Header = field.Label };
        if (field.IsMultiline)
        {
            box.AcceptsReturn = true;
            box.TextWrapping = TextWrapping.Wrap;
            box.MinHeight = MultilineHeight;
            box.MaxHeight = MultilineMaximum;
            ScrollViewer.SetVerticalScrollBarVisibility(box, ScrollBarVisibility.Auto);
        }

        box.Text = field.Value;
        box.TextChanged += (_, _) => Changed?.Invoke();

        texts[field.Key] = text => box.Text = text;
        Commit(() => values[field.Key] = box.Text.ReplaceLineEndings("\n"));
        return box;
    }

    private void Set(RowList<FormOption> fills)
    {
        foreach (var fill in fills)
        {
            if (texts.TryGetValue(fill.Id, out var set))
            {
                set(fill.Label);
            }
        }
    }

    private FavouritesPanel CreateFavourites(FavouritesField field) => new(
        field,
        async () =>
        {
            await CommitAsync();
            return field.ValueOf(values);
        },
        Set,
        openLink);

    private Button CreateLink(LinkField field)
    {
        var button = new Button { Content = field.Label, Visibility = openLink is null ? Visibility.Collapsed : Visibility.Visible };
        button.Click += (_, _) => openLink?.Invoke(field.Link);
        return button;
    }

    private SuggestBox CreateSuggesting(TextField field)
    {
        var offered = field.SearchWith is not { } search ? field : field with
        {
            Search = async (text, cancellationToken) =>
            {
                await CommitAsync();
                return await search(values, text, cancellationToken);
            },
        };
        var box = new SuggestBox(offered, option =>
        {
            Set(option.Fills);
        });
        texts[field.Key] = text => box.Text = text;
        Commit(() => values[field.Key] = box.Text);
        return box;
    }

    private RichTextEditor CreateRichText(RichTextField field)
    {
        var editor = new RichTextEditor(field);
        Commit(() => values[field.Key] = editor.Html);
        return editor;
    }

    private NumberBox CreateNumber(NumberField field)
    {
        var box = new NumberBox { Header = field.Label, Value = field.Value ?? double.NaN };
        if (field is { Least: { } least, Most: { } most })
        {
            box.Minimum = least;
            box.Maximum = most;
            box.SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline;
        }

        box.ValueChanged += (_, _) => Changed?.Invoke();
        texts[field.Key] = text => box.Value = double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : double.NaN;
        Commit(() => values[field.Key] = double.IsFinite(box.Value) ? box.Value : null);
        return box;
    }

    private Slider CreateSlider(SliderField field)
    {
        var slider = new Slider
        {
            Minimum = field.Minimum, Maximum = field.Maximum, StepFrequency = 1, TickFrequency = 1,
            TickPlacement = Microsoft.UI.Xaml.Controls.Primitives.TickPlacement.Outside, Value = field.Value,
        };
        slider.ValueChanged += (_, change) =>
        {
            values[field.Key] = change.NewValue;
            Label();
        };
        Label();
        return slider;

        void Label() => slider.Header = $"{field.Label}: {slider.Value:0}";
    }

    private ReagentPicker CreateReagent(ReagentField field)
    {
        var picker = new ReagentPicker(field.Label, field.Known);
        Commit(() => values[field.Key] = picker.Reagent);
        return picker;
    }

    private FilePicker CreateFile(FileField field)
    {
        var picker = new FilePicker(field);
        Commit(() => values[field.Key] = picker.File);
        return picker;
    }

    private ToggleSwitch CreateSwitch(SwitchField field)
    {
        var toggle = new ToggleSwitch { Header = field.Label, IsOn = field.Value };
        toggle.Toggled += (_, _) =>
        {
            values[field.Key] = toggle.IsOn;
            Changed?.Invoke();
        };
        return toggle;
    }

    private DurationBox CreateDuration(DurationField field)
    {
        var box = new DurationBox(field.Label, field.Seconds);
        Commit(() => values[field.Key] = box.Seconds);
        checks.Add(() => box.IsValid ? null : $"{field.Label}: use whole numbers only.");
        return box;
    }

    private StackPanel CreateMoment(MomentField field)
    {
        var local = field.Value.ToLocalTime();
        var date = new CalendarDatePicker { Date = local };
        var time = new TimePicker { SelectedTime = new TimeSpan(local.Hour, local.Minute, 0) };
        AutomationProperties.SetName(date, $"{field.Label}, date");
        AutomationProperties.SetName(time, $"{field.Label}, time");
        date.DateChanged += (_, _) => Update();
        time.SelectedTimeChanged += (_, _) => Update();
        checks.Add(() => date.Date is null || time.SelectedTime is null ? $"{field.Label} is needed." : null);
        return new StackPanel
        {
            Spacing = 4,
            Children =
            {
                new TextBlock { Text = field.Label },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { date, time } },
            },
        };

        void Update()
        {
            if (date.Date is { } day && time.SelectedTime is { } at)
            {
                values[field.Key] = new DateTimeOffset(DateTime.SpecifyKind(day.LocalDateTime.Date + at, DateTimeKind.Local));
            }
        }
    }
}
