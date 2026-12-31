using Cupcake.App.Services;
using Cupcake.Core.Auth;
using Cupcake.Core.Browsing;
using Cupcake.Core.Browsing.Records;
using Cupcake.Core.Navigation;

namespace Cupcake.App.ViewModels;

public sealed partial class ShellViewModel : IDisposable
{
    private readonly AccountSession session;
    private readonly IAppNavigator navigator;
    private readonly BrowseSource source;

    public ShellViewModel(AccountSession session, IAppNavigator navigator, bool offersImport)
    {
        this.session = session;
        this.navigator = navigator;
        OffersImport = offersImport;
        Sync = new SyncViewModel(session);
        source = new BrowseSource(session.Notebook!, session.Sync, () => Sync.WorksOffline, TimeProvider.System, session.Preferences);
        Timers = new TimerWatcher(source);
    }

    public SyncViewModel Sync { get; }

    public TimerWatcher Timers { get; }

    public bool OffersImport { get; }

    public BrowseViewModel CreateBrowser(AppSection section)
    {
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

    public void Dispose()
    {
        Timers.Dispose();
        Sync.Dispose();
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
