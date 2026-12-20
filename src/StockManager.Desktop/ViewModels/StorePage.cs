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

    /// <summary>Nova venda: a venda em andamento no balcão.</summary>
    Checkout,

    /// <summary>Lista de etiquetas para o LabelStudio imprimir.</summary>
    Labels,

    /// <summary>Contas a receber: carnê, fiado, boletos e cheques.</summary>
    Receivables,

    /// <summary>Abertura, lançamentos e fechamento do caixa.</summary>
    Cash,

    /// <summary>Cadastro de fornecedores.</summary>
    Suppliers,

    /// <summary>Contas a pagar: compras a prazo e despesas da loja.</summary>
    Payables,
}
