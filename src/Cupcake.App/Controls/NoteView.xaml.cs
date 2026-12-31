using Cupcake.App.ViewModels;
using Cupcake.Core.Browsing;
using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Editing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Media.Core;
using Windows.Media.Playback;

namespace Cupcake.App.Controls;

public sealed partial class NoteView : UserControl
{
    public static readonly DependencyProperty EntryProperty = DependencyProperty.Register(
        nameof(Entry), typeof(NoteEntry), typeof(NoteView), new PropertyMetadata(null, (view, _) => ((NoteView)view).OnEntryChanged()));

    private const double MediaWidth = 480;
    private const double MediaHeight = 360;
    private const double AudioHeight = 96;
    private const double StepIndent = 40;
    private const string Unreadable = "Cupcake can't show this file.";
    private CancellationTokenSource? loading;
    private MediaPlayer? player;

    public NoteView()
    {
        InitializeComponent();
        Loaded += (_, _) => Prepare();
        Unloaded += (_, _) => Clear();
    }

    public event Action<EditOption>? EditChosen;

    public NoteEntry? Entry
    {
        get => (NoteEntry?)GetValue(EntryProperty);
        set => SetValue(EntryProperty, value);
    }

    public bool HasFile => Entry?.Note.File is not null;

    public Thickness Indent => new(Entry is { Note.BelongsToStep: true } ? StepIndent : 0, 0, 0, 0);

    public string Byline => Entry is { } entry
        ? string.Join(" · ", new[] { entry.Note.Author, entry.Note.Time }.Where(text => text.Length > 0))
        : "";

    public string TranscriptLabel => Entry is { Note.Language.Length: > 0 } entry ? $"Transcript ({entry.Note.Language})" : "Transcript";

    private void OnEdit(EditOption option) => EditChosen?.Invoke(option);

    private void OnEntryChanged()
    {
        Clear();
        Bindings.Update();
        if (IsLoaded)
        {
            Prepare();
        }
    }

    private void Prepare()
    {
        if (Entry?.Note.File is not { } file || Media.Content is not null || loading is not null)
        {
            return;
        }

        if (file.Media is NoteMedia.Image or NoteMedia.Sketch)
        {
            _ = OpenAsync(file);
        }
        else
        {
            Offer(file.Media == NoteMedia.Audio ? "Play Recording" : "Play Video");
        }
    }

    private void OnOpen(object sender, RoutedEventArgs e)
    {
        if (Entry?.Note.File is { } file)
        {
            _ = OpenAsync(file);
        }
    }

    private void Clear()
    {
        loading?.Cancel();
        loading = null;
        if (Media.Content is MediaPlayerElement element)
        {
            element.SetMediaPlayer(null);
        }

        player?.Dispose();
        player = null;
        Media.Content = null;
        Problem.Visibility = Visibility.Collapsed;
        Open.Visibility = Visibility.Collapsed;
        SetLoading(false);
    }

    private void Offer(string label)
    {
        Open.Content = label;
        Open.Visibility = Visibility.Visible;
    }

    private void SetLoading(bool isLoading)
    {
        Progress.IsActive = isLoading;
        Progress.Visibility = isLoading ? Visibility.Visible : Visibility.Collapsed;
    }

    private async Task OpenAsync(NoteFile file)
    {
        Clear();
        using var current = new CancellationTokenSource();
        loading = current;
        SetLoading(true);
        try
        {
            var (path, problem) = await Entry!.Files.OpenAsync(file, current.Token);
            current.Token.ThrowIfCancellationRequested();
            var content = path is null ? null : await BuildAsync(file.Media, path, current.Token);
            current.Token.ThrowIfCancellationRequested();
            SetLoading(false);
            if (content is null)
            {
                Problem.Text = path is null ? problem : Unreadable;
                Problem.Visibility = Visibility.Visible;
                Offer("Try Again");
            }
            else
            {
                AutomationProperties.SetName(content, Entry.Note.Label);
                Media.Content = content;
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            if (loading == current)
            {
                loading = null;
            }
        }
    }

    private async Task<FrameworkElement?> BuildAsync(NoteMedia media, string path, CancellationToken cancellationToken)
    {
        try
        {
            switch (media)
            {
                case NoteMedia.Image:
                    return await Pictures.LoadAsync(await File.ReadAllBytesAsync(path, cancellationToken), MediaWidth, MediaHeight);
                case NoteMedia.Sketch:
                    return SketchDrawing.Read(await File.ReadAllTextAsync(path, cancellationToken)) is { } sketch
                        ? new Viewbox
                        {
                            Child = SketchView.Draw(sketch),
                            MaxWidth = MediaWidth,
                            MaxHeight = MediaHeight,
                            Stretch = Stretch.Uniform,
                            StretchDirection = StretchDirection.DownOnly,
                        }
                        : null;
                default:
                    player = new MediaPlayer { Source = MediaSource.CreateFromUri(new Uri(path)), AutoPlay = true };
                    player.MediaFailed += (_, _) => DispatcherQueue.TryEnqueue(ShowUnplayable);
                    var element = new MediaPlayerElement
                    {
                        AreTransportControlsEnabled = true,
                        Width = MediaWidth,
                        Height = media == NoteMedia.Audio ? AudioHeight : MediaHeight,
                    };
                    element.SetMediaPlayer(player);
                    return element;
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null;
        }
    }

    private void ShowUnplayable()
    {
        if (player is null)
        {
            return;
        }

        Clear();
        Problem.Text = Unreadable;
        Problem.Visibility = Visibility.Visible;
        Offer("Try Again");
    }
}
