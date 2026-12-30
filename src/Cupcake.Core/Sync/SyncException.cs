namespace Cupcake.Core.Sync;

public class SyncException(string message, Exception? innerException = null) : Exception(message, innerException);

public sealed class ParentNotSyncedException() : SyncException("Waiting for its parent to sync first");

public sealed class AttachSdrfException(string message) : SyncException(message);
