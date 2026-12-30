using Cupcake.Core.Browsing;
using Microsoft.UI.Xaml;

namespace Cupcake.App.Controls;

public static class Show
{
    public static Visibility IfText(string? text) => When(!string.IsNullOrEmpty(text));

    public static Visibility IfAny(int count) => When(count > 0);

    public static Visibility IfNot(bool value) => When(!value);

    public static Visibility IfCaution(BadgeTone tone) => When(tone is BadgeTone.Caution or BadgeTone.Critical);

    public static double Faded(bool isFaded) => isFaded ? 0.5 : 1;

    private static Visibility When(bool isShown) => isShown ? Visibility.Visible : Visibility.Collapsed;
}
