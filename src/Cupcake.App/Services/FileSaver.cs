using Cupcake.Core.Sync;
using Microsoft.UI.Xaml;
using Microsoft.Windows.Storage.Pickers;

namespace Cupcake.App.Services;

public static class FileSaver
{
    public static async Task SaveAsync(FrameworkElement owner, IFileToSave file)
    {
        using (file)
        {
            var extension = Path.GetExtension(file.Name);
            var picker = new FileSavePicker(owner.XamlRoot.ContentIslandEnvironment.AppWindowId)
            {
                SuggestedFileName = Path.GetFileNameWithoutExtension(file.Name),
            };
            if (extension.Length > 1)
            {
                picker.FileTypeChoices.Add($"{extension[1..].ToUpperInvariant()} file", [extension]);
                picker.DefaultFileExtension = extension;
            }

            if (await picker.PickSaveFileAsync() is { } picked)
            {
                await file.SaveToAsync(picked.Path);
            }
        }
    }
}
