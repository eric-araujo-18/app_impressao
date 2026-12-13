namespace LabelStudio.Application.Interfaces.Persistence;

/// <summary>Os dados locais não puderam ser abertos; a mensagem está pronta para o usuário.</summary>
public sealed class DataStoreException : Exception
{
    public DataStoreException()
    {
    }

    public DataStoreException(string message)
        : base(message)
    {
    }

    public DataStoreException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
