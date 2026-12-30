using Cupcake.App.Services;
using Cupcake.Core.Auth;

namespace Cupcake.App.ViewModels;

public sealed class ShellViewModel(AccountSession session, IAppNavigator navigator)
{
    public SettingsViewModel CreateSettings() => new(session, navigator);
}
