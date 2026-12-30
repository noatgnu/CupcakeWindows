using Cupcake.App.Services;
using Cupcake.Core.Auth;

namespace Cupcake.App.ViewModels;

public sealed class ShellViewModel(AccountSession session, IAppNavigator navigator, bool offersImport)
{
    public SyncViewModel Sync { get; } = new(session);

    public bool OffersImport { get; } = offersImport;

    public SettingsViewModel CreateSettings() => new(session, navigator, Sync);

    public Task<int> CountOfflineItemsAsync() => session.CountOfflineItemsAsync();

    public async Task ImportOfflineItemsAsync()
    {
        await session.ImportOfflineItemsAsync();
        await Sync.ShowChangesAsync();
        await Sync.ReplayAsync();
    }
}
