using Cupcake.App.Services;
using Cupcake.Core.Auth;
using Cupcake.Core.Browsing;
using Cupcake.Core.Browsing.Records;
using Cupcake.Core.Navigation;

namespace Cupcake.App.ViewModels;

public sealed class ShellViewModel(AccountSession session, IAppNavigator navigator, bool offersImport)
{
    public SyncViewModel Sync { get; } = new(session);

    public bool OffersImport { get; } = offersImport;

    public BrowseViewModel CreateBrowser(AppSection section)
    {
        var source = new BrowseSource(session.Notebook!, session.Sync, () => Sync.WorksOffline, TimeProvider.System);
        RecordBrowser[] browsers = section switch
        {
            AppSection.Protocols => [new ProtocolBrowser(source)],
            AppSection.Sessions => [new SessionBrowser(source)],
            AppSection.Jobs => [new JobBrowser(source), new ProjectBrowser(source)],
            AppSection.Inventory => [new StorageBrowser(source), new InstrumentBrowser(source)],
            AppSection.Notifications => [new NotificationBrowser(source)],
            _ => throw new ArgumentOutOfRangeException(nameof(section), section, null),
        };
        return new BrowseViewModel(section.Label(), source, Sync, browsers);
    }

    public SettingsViewModel CreateSettings() => new(session, navigator, Sync);

    public Task<int> CountOfflineItemsAsync() => session.CountOfflineItemsAsync();

    public async Task ImportOfflineItemsAsync()
    {
        await session.ImportOfflineItemsAsync();
        await Sync.ShowChangesAsync();
        await Sync.ReplayAsync();
    }
}
