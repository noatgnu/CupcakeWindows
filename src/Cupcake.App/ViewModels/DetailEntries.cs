using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Cupcake.Core.Networking;
using Cupcake.Core.Sync;

namespace Cupcake.App.ViewModels;

public sealed record DetailHeader(string Title)
{
    public RowList<EditOption> Edits { get; init; } = [];
}

public sealed record DetailEmpty(string Message);

public sealed record NoteEntry(NoteItem Note, NoteFileLoader Files);

public sealed class NoteFileLoader(BrowseSource source)
{
    public async Task<(string? File, string Problem)> OpenAsync(NoteFile file, CancellationToken cancellationToken)
    {
        try
        {
            return (await source.NoteFileAsync(file, cancellationToken), "");
        }
        catch (ApiTransportException)
        {
            return (null, "This file isn't on this computer yet. Connect to the server to open it.");
        }
        catch (ApiException exception)
        {
            return (null, exception.UserFacingMessage);
        }
        catch (SyncException exception)
        {
            return (null, exception.Message);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return (null, "Cupcake couldn't save this file on this computer.");
        }
    }
}
