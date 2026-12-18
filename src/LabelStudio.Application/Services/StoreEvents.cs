namespace LabelStudio.Application.Services;

/// <summary>Avisa as telas de que produtos, estoque, clientes ou vendas mudaram, aqui ou no outro aplicativo.</summary>
public sealed class StoreEvents
{
    public event EventHandler? Changed;

    public void NotifyChanged() => Changed?.Invoke(this, EventArgs.Empty);
}
