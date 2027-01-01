using Cupcake.App.Services;
using Cupcake.Core.Auth;
using Cupcake.Core.Browsing;
using Cupcake.Core.Browsing.Records;
using Cupcake.Core.Editing;
using Cupcake.Core.Navigation;
using Microsoft.UI.Dispatching;

namespace Cupcake.App.ViewModels;

public sealed partial class ShellViewModel : IDisposable
{
    private readonly AccountSession session;
    private readonly IAppNavigator navigator;
    private readonly DispatcherQueue dispatcher = DispatcherQueue.GetForCurrentThread();

    public ShellViewModel(AccountSession session, IAppNavigator navigator, ReferenceDataViewModel reference, bool offersImport, bool offersReferenceData)
    {
        this.session = session;
        this.navigator = navigator;
        Reference = reference;
        OffersImport = offersImport;
        OffersReferenceData = offersReferenceData;
        Sync = new SyncViewModel(session);
        Source = new BrowseSource(
            session.Notebook!, session.Sync, () => Sync.WorksOffline, TimeProvider.System, session.Preferences, session.Documents,
            session.Reference);
        Timers = new TimerWatcher(Source);
        Source.Favourites.Changed += OnFavouritesChanged;
    }

    public BrowseSource Source { get; }

    public SyncViewModel Sync { get; }

    public TimerWatcher Timers { get; }

    public ReferenceDataViewModel Reference { get; }

    public bool OffersImport { get; }

    public bool OffersReferenceData { get; }

    public BrowseViewModel CreateBrowser(AppSection section)
    {
        RecordBrowser[] browsers = section switch
        {
            AppSection.Protocols => [new ProtocolBrowser(Source)],
            AppSection.Sessions => [new SessionBrowser(Source)],
            AppSection.Jobs => [new JobBrowser(Source), new ProjectBrowser(Source)],
            AppSection.Inventory => [new StorageBrowser(Source), new InstrumentBrowser(Source)],
            AppSection.Notifications => [new NotificationBrowser(Source)],
            _ => throw new ArgumentOutOfRangeException(nameof(section), section, null),
        };
        return new BrowseViewModel(section.Label(), Source, Sync, navigator, browsers);
    }

    public RecordWindowViewModel CreateRecordWindow(RecordLink link) => new(Source, Sync, navigator, link);

    public void Dispose()
    {
        Source.Favourites.Changed -= OnFavouritesChanged;
        Timers.Dispose();
        Sync.Dispose();
    }

    public SettingsViewModel CreateSettings() => new(session, navigator, Sync, Reference, Source);

    public void RememberReferenceOffer() => session.Preferences.HasOfferedReferenceData = true;

    public void ShowSdrfDocuments() => navigator.ShowSdrfDocuments(new DocumentWindow());

    public Task<int> CountOfflineItemsAsync() => session.CountOfflineItemsAsync();

    public async Task ImportOfflineItemsAsync()
    {
        await session.ImportOfflineItemsAsync();
        await Sync.ShowChangesAsync();
        await Sync.ReplayAsync();
    }

    private void OnFavouritesChanged() => dispatcher.TryEnqueue(() => _ = Sync.ShowChangesAsync());
}
