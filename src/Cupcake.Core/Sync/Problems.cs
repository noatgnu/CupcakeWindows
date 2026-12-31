using Cupcake.Core.Networking;

namespace Cupcake.Core.Sync;

public static class Problems
{
    public static string Describe(Exception exception) => exception switch
    {
        ApiTransportException => "The server can't be reached. Try again when you're connected.",
        ApiException api => api.UserFacingMessage,
        ParentNotSyncedException => "This hasn't reached the server yet. Sync, then try again.",
        SyncException sync => sync.Message,
        _ => "Cupcake couldn't save this on this computer.",
    };
}
