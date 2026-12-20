namespace LabelStudio.Domain.Enums;

/// <summary>Função de quem usa o StockManager. Os números são gravados: nunca reutilize um deles.</summary>
public enum UserRole
{
    /// <summary>Pode tudo, inclusive cadastrar usuários e mudar as configurações.</summary>
    Administrator = 1,

    /// <summary>Pode o que a loja liberar para os funcionários.</summary>
    Employee = 2,
}

/// <summary>
/// Ação controlada. As de número 50 em diante são exclusivas dos administradores; as demais podem ser liberadas para os funcionários.
/// São gravadas nas configurações pelo nome: nunca renomeie uma delas nem reutilize um número.
/// </summary>
public enum AccessRight
{
    ViewCosts = 1,
    EditProducts = 2,
    RemoveProducts = 3,
    StockEntries = 4,
    StockAdjustments = 5,
    RegisterSales = 6,
    CancelSales = 7,
    AuthorizeDiscounts = 8,
    ManageCustomers = 9,
    RemoveCustomers = 10,
    ViewReports = 11,
    ExchangeData = 12,
    MakeBackups = 13,
    OperateCashRegister = 14,
    ManageSuppliers = 15,
    ManagePayables = 16,

    ManageSettings = 50,
    ManageUsers = 51,
    RestoreData = 52,
}

/// <summary>Textos das funções e permissões.</summary>
public static class AccessText
{
    public static string ToDisplayName(this UserRole role) => role switch
    {
        UserRole.Administrator => "Administrador",
        _ => "Funcionário",
    };

    /// <summary>A ação, como aparece na lista de permissões.</summary>
    public static string ToDisplayName(this AccessRight permission) => permission switch
    {
        AccessRight.ViewCosts => "Ver custos, margens e lucro estimado",
        AccessRight.EditProducts => "Cadastrar e alterar produtos, preços e categorias",
        AccessRight.RemoveProducts => "Desativar e excluir produtos e categorias",
        AccessRight.StockEntries => "Registrar entradas de estoque",
        AccessRight.StockAdjustments => "Registrar saídas, perdas, avarias e ajustes de saldo",
        AccessRight.RegisterSales => "Registrar vendas e recebimentos",
        AccessRight.CancelSales => "Cancelar vendas e registrar devoluções",
        AccessRight.AuthorizeDiscounts => "Conceder descontos acima do limite",
        AccessRight.ManageCustomers => "Cadastrar e alterar clientes",
        AccessRight.RemoveCustomers => "Excluir clientes",
        AccessRight.ViewReports => "Ver relatórios e os valores de vendas do painel",
        AccessRight.ExchangeData => "Importar e exportar planilhas",
        AccessRight.MakeBackups => "Fazer cópias de segurança",
        AccessRight.OperateCashRegister => "Abrir e fechar o caixa, lançar reforços, sangrias e despesas",
        AccessRight.ManageSuppliers => "Cadastrar e alterar fornecedores",
        AccessRight.ManagePayables => "Lançar, pagar e cancelar contas a pagar",
        AccessRight.ManageSettings => "Mudar as configurações da loja",
        AccessRight.ManageUsers => "Cadastrar usuários e definir permissões",
        AccessRight.RestoreData => "Restaurar cópias de segurança e mudar a pasta de dados",
        _ => permission.ToString(),
    };

    /// <summary>Explicação curta, mostrada abaixo da permissão.</summary>
    public static string Describe(this AccessRight permission) => permission switch
    {
        AccessRight.ViewCosts => "Sem ela, os campos de custo e de margem ficam escondidos.",
        AccessRight.EditProducts => "Inclui mudar preços e promoções.",
        AccessRight.RemoveProducts => "Produtos com histórico nunca são apagados, só desativados.",
        AccessRight.StockAdjustments => "Saídas mudam o saldo sem uma venda que as explique.",
        AccessRight.CancelSales => "O cancelamento devolve as peças ao estoque.",
        AccessRight.AuthorizeDiscounts => "Quem não pode recebe a autorização de outra pessoa na hora.",
        AccessRight.RemoveCustomers => "Apaga os dados pessoais, como pede a LGPD; as vendas permanecem.",
        AccessRight.ViewReports => "Inclui o faturamento do dia e do mês.",
        AccessRight.ExchangeData => "As planilhas exportadas podem conter dados pessoais de clientes.",
        AccessRight.OperateCashRegister => "Quem fecha o caixa vê quanto deveria haver na gaveta.",
        AccessRight.ManagePayables => "Sem ela, a tela de contas a pagar fica escondida.",
        _ => string.Empty,
    };

    /// <summary>Verdadeiro para as ações que nunca são liberadas para funcionários.</summary>
    public static bool IsAdministratorOnly(this AccessRight permission) => (int)permission >= 50;
}
