using Cupcake.App.Controls;
using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Cupcake.Core.Sync;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Cupcake.App.Services;

public static class EditDialog
{
    private const double FormWidth = 440;
    private const double WideMaximum = 900;

    public static async Task<EditResult?> ShowAsync(FrameworkElement owner, EditForm form, Action<RecordLink>? openLink = null)
    {
        if (form.RunsAtOnce)
        {
            return await RunAsync(owner, form);
        }

        var values = form.CreateValues();
        var problem = new InfoBar { IsClosable = false, Severity = InfoBarSeverity.Error };
        AutomationProperties.SetAutomationId(problem, "EditProblem");
        var fields = new FormFields(form, values, openLink);
        var content = new StackPanel { Spacing = 16 };
        AddText(content, form.Destination, "CaptionTextBlockStyle");
        AddText(content, form.Message, "BodyTextBlockStyle");
        var preview = form.Preview is null ? null : new PreviewPanel();
        if (preview is not null && form.ShowsPreviewFirst)
        {
            content.Children.Add(preview);
        }

        foreach (var field in fields.Views)
        {
            content.Children.Add(field);
        }

        content.Children.Add(problem);
        var progress = new ProgressBar { IsIndeterminate = true, Visibility = Visibility.Collapsed };
        AutomationProperties.SetName(progress, "Working");
        content.Children.Add(progress);
        if (preview is not null && !form.ShowsPreviewFirst)
        {
            content.Children.Add(preview);
        }

        if (form.Fields.Count > 0 || preview is not null)
        {
            content.MinWidth = FormWidth;
        }

        var dialog = new ContentDialog
        {
            XamlRoot = owner.XamlRoot,
            Title = form.Title,
            Content = new ScrollViewer { Content = content, Padding = new Thickness(0, 0, 16, 0) },
            PrimaryButtonText = form.SubmitLabel,
            CloseButtonText = form.SubmitLabel.Length == 0 ? "Close" : form.DismissLabel,
            DefaultButton = form.IsDestructive ? ContentDialogButton.Close : ContentDialogButton.Primary,
        };
        dialog.Resources["ContentDialogMaxWidth"] = WideMaximum;
        AutomationProperties.SetAutomationId(dialog, "EditDialog");
        EditResult? result = null;
        var isSaving = false;
        using var leaving = new CancellationTokenSource();
        var previews = 0;
        dialog.Opened += (_, _) => fields.FocusFirst();
        dialog.Closing += (_, closing) => closing.Cancel = isSaving && !form.CanLeave;
        dialog.PrimaryButtonClick += async (_, click) => await SubmitAsync(click, choseOther: false);
        dialog.SecondaryButtonClick += async (_, click) => await SubmitAsync(click, choseOther: true);
        if (preview is not null)
        {
            fields.Changed += async () => await ShowPreviewAsync();
            await ShowPreviewAsync();
        }

        await dialog.ShowAsync();
        leaving.Cancel();
        return result;

        async Task ShowPreviewAsync()
        {
            var request = ++previews;
            await fields.CommitAsync();
            if (form.Prepare is { } prepare)
            {
                await prepare(values, CancellationToken.None);
                if (request != previews)
                {
                    return;
                }
            }

            var shown = form.Preview!(values);
            preview!.Show(shown);
            dialog.PrimaryButtonText = shown.SubmitLabel.Length > 0 ? shown.SubmitLabel : form.SubmitLabel;
            dialog.SecondaryButtonText = shown.OtherLabel;
            dialog.IsPrimaryButtonEnabled = shown.CanSubmit && !isSaving;
        }

        async Task SubmitAsync(ContentDialogButtonClickEventArgs click, bool choseOther)
        {
            click.Cancel = true;
            if (isSaving)
            {
                return;
            }

            isSaving = true;
            values.ChoseOther = choseOther;
            problem.IsOpen = false;
            dialog.IsPrimaryButtonEnabled = false;
            progress.Visibility = form.CanLeave ? Visibility.Visible : Visibility.Collapsed;
            try
            {
                await fields.CommitAsync();
                if ((fields.Problem ?? form.ProblemWith(values)) is { } reason)
                {
                    Report(reason);
                }
                else
                {
                    fields.IsEnabled = false;
                    result = await form.SubmitAsync(values, leaving.Token);
                }
            }
            catch (ConfirmationNeededException confirmation)
            {
                values.ConfirmedTopic = confirmation.Topic;
                dialog.PrimaryButtonText = confirmation.Label;
                Report(confirmation.Message, InfoBarSeverity.Warning);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                Report(Problems.Describe(exception));
            }

            isSaving = false;
            progress.Visibility = Visibility.Collapsed;
            fields.IsEnabled = true;
            dialog.IsPrimaryButtonEnabled = true;
            if (result is not null)
            {
                dialog.Hide();
            }
        }

        void Report(string message, InfoBarSeverity severity = InfoBarSeverity.Error)
        {
            problem.Severity = severity;
            problem.Message = message;
            problem.IsOpen = true;
            problem.StartBringIntoView();
        }
    }

    private static async Task<EditResult?> RunAsync(FrameworkElement owner, EditForm form)
    {
        try
        {
            return await form.SubmitAsync(form.CreateValues());
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            await Dialogs.ReportAsync(owner, $"{form.SubmitLabel} didn't work", Problems.Describe(exception));
            return null;
        }
    }

    private static void AddText(StackPanel content, string text, string style)
    {
        if (text.Length > 0)
        {
            content.Children.Add(new TextBlock
            {
                Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = FormWidth, HorizontalAlignment = HorizontalAlignment.Left,
                Style = (Style)Application.Current.Resources[style],
            });
        }
    }
}
