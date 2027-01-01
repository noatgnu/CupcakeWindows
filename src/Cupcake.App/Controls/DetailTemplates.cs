using Cupcake.App.ViewModels;
using Cupcake.Core.Browsing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Cupcake.App.Controls;

public sealed partial class DetailTemplates : DataTemplateSelector
{
    public DataTemplate? Header { get; set; }

    public DataTemplate? Empty { get; set; }

    public DataTemplate? Field { get; set; }

    public DataTemplate? Text { get; set; }

    public DataTemplate? Notice { get; set; }

    public DataTemplate? Progress { get; set; }

    public DataTemplate? Image { get; set; }

    public DataTemplate? Link { get; set; }

    public DataTemplate? Entry { get; set; }

    public DataTemplate? Step { get; set; }

    public DataTemplate? Note { get; set; }

    protected override DataTemplate? SelectTemplateCore(object item) => item switch
    {
        DetailHeader => Header,
        DetailEmpty => Empty,
        FieldItem => Field,
        TextItem => Text,
        NoticeItem => Notice,
        ProgressItem => Progress,
        ImageItem => Image,
        LinkItem => Link,
        EntryItem => Entry,
        StepItem => Step,
        NoteEntry => Note,
        _ => null,
    };

    protected override DataTemplate? SelectTemplateCore(object item, DependencyObject container) => SelectTemplateCore(item);
}
