namespace StockManager.Desktop.ViewModels;

/// <summary>Telas do StockManager, na ordem da navegação.</summary>
public enum StorePage
{
    Home,
    Products,
    Categories,
    Stock,
    Movements,
    Sales,
    Customers,
    Reports,
    Exchange,
    Backups,
    Settings,
    Users,

    /// <summary>Caixa: a venda em andamento.</summary>
    Checkout,

    /// <summary>Lista de etiquetas para o LabelStudio imprimir.</summary>
    Labels,
}
