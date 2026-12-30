namespace Cupcake.Core.Notebooks;

public sealed class NotebookUnavailableException(string message, Exception? innerException = null) : Exception(message, innerException);
