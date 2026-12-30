namespace Cupcake.Core.Auth;

public sealed class AccountStorageException(string message, Exception innerException) : Exception(message, innerException);
