using LabelStudio.Application.DTOs;

namespace LabelStudio.Application.Exchange;

/// <summary>
/// Colunas de cada importação, na ordem dos modelos e das exportações. Os cabeçalhos exportados são os mesmos, para que uma planilha
/// exportada volte a ser importada sem associar nada à mão.
/// </summary>
public static class ImportFields
{
    /// <summary>Colunas de produtos: uma linha por variação, com os dados comuns repetidos.</summary>
    public static class Product
    {
        public const string Id = "id";
        public const string Code = "code";
        public const string Name = "name";
        public const string Category = "category";
        public const string Brand = "brand";
        public const string Manufacturer = "manufacturer";
        public const string Supplier = "supplier";
        public const string Unit = "unit";
        public const string Description = "description";
        public const string Cost = "cost";
        public const string Price = "price";
        public const string PromotionalPrice = "promotional";
        public const string WholesalePrice = "wholesale";
        public const string WholesaleMinimum = "wholesale-minimum";
        public const string PromotionStart = "promotion-start";
        public const string PromotionEnd = "promotion-end";
        public const string Minimum = "minimum";
        public const string Maximum = "maximum";
        public const string Location = "location";
        public const string Weight = "weight";
        public const string Dimensions = "dimensions";
        public const string Notes = "notes";
        public const string IsActive = "active";
        public const string Size = "size";
        public const string Color = "color";
        public const string VariationCode = "variation-code";
        public const string Barcode = "barcode";
        public const string VariationPrice = "variation-price";
        public const string VariationCost = "variation-cost";
        public const string VariationMinimum = "variation-minimum";
        public const string VariationActive = "variation-active";
        public const string Stock = "stock";

        public static IReadOnlyList<ImportField> All { get; } =
        [
            new(Id, "Identificador", "Preenchido pela exportação. Deixe em branco nos produtos novos.", ["identificador", "id", "guid"]),
            new(Code, "Código do produto", "Em branco, o código é criado sozinho.", ["codigo do produto", "cod produto", "codigo produto", "referencia", "ref"]),
            new(Name, "Nome", "Obrigatório nos produtos novos.", ["nome", "produto", "nome do produto", "item"]),
            new(Category, "Categoria", "Como \"Roupas\" ou, com subcategoria, \"Roupas > Camisetas\". As que não existem são criadas.", ["categoria", "grupo", "departamento", "secao"]),
            new(Brand, "Marca", string.Empty, ["marca"]),
            new(Manufacturer, "Fabricante", string.Empty, ["fabricante"]),
            new(Supplier, "Fornecedor", string.Empty, ["fornecedor", "fornecedor principal"]),
            new(Unit, "Unidade", "Como \"Peça\", \"Par\", \"Metro\" ou \"kg\". Em branco nos novos, é \"Unidade\".", ["unidade", "un", "und", "unidade de medida", "medida"]),
            new(Description, "Descrição", string.Empty, ["descricao", "descricao do produto"]),
            new(Cost, "Custo", "Valor unitário de compra, como 24,50.",
                ["custo", "preco de custo", "custo unitario", "valor de custo", "valor unit compra", "valor unitario compra", "valor unitario de compra",
                 "v unit compra", "preco de compra", "valor de compra", "valor compra"]) { IsCost = true },
            new(Price, "Preço de venda", "Valor unitário no varejo, como 59,90.",
                ["preco de venda", "preco", "valor", "valor de venda", "preco venda", "valor unit varejo", "valor unitario varejo", "v unit varejo",
                 "preco de varejo", "preco varejo", "valor varejo", "varejo"]),
            new(PromotionalPrice, "Preço promocional", "Menor que o preço de venda.", ["preco promocional", "promocao", "valor promocional"]),
            new(WholesalePrice, "Preço de atacado", "Valor unitário no atacado. Em branco ou 0, o produto não tem preço de atacado.",
                ["preco de atacado", "preco atacado", "valor unit atacado", "valor unitario atacado", "v unit atacado", "valor atacado", "atacado"]),
            new(WholesaleMinimum, "Quantidade para atacado", "A partir dela, no mesmo item, o atacado vale sozinho. Em branco ou 0, só quando escolhido na venda.",
                ["quantidade para atacado", "qtde p atacado", "qtd p atacado", "qtde para atacado", "qtd para atacado", "qtde atacado", "minimo atacado"]),
            new(PromotionStart, "Início da promoção", "Data, como 01/12/2026.", ["inicio da promocao", "inicio promocao"]),
            new(PromotionEnd, "Fim da promoção", "Data, como 31/12/2026.", ["fim da promocao", "fim promocao", "termino da promocao"]),
            new(Minimum, "Estoque mínimo", "Abaixo dele, o estoque é considerado baixo.", ["estoque minimo", "estoque min", "est min", "minimo", "qtd minima", "quantidade minima"]),
            new(Maximum, "Estoque máximo", string.Empty, ["estoque maximo", "maximo"]),
            new(Location, "Localização", "Onde fica na loja ou no depósito.", ["localizacao", "local", "prateleira"]),
            new(Weight, "Peso (kg)", "Em quilogramas, como 0,250.", ["peso kg", "peso"]),
            new(Dimensions, "Dimensões", string.Empty, ["dimensoes", "medidas"]),
            new(Notes, "Observações", "Internas, não saem na etiqueta.", ["observacoes", "observacao", "obs", "outras informacoes", "informacoes"]),
            new(IsActive, "Produto ativo", "Sim ou Não.", ["produto ativo", "ativo", "situacao", "status"]),
            new(Size, "Tamanho", "Em branco nos produtos sem grade.", ["tamanho", "tam", "numeracao"]),
            new(Color, "Cor", "Em branco nos produtos sem grade.", ["cor", "cores"]),
            new(VariationCode, "Código da variação", "Em branco, o código é criado sozinho.", ["codigo da variacao", "codigo", "sku", "cod", "codigo interno"]),
            new(Barcode, "Código de barras", "EAN ou GTIN da embalagem. Formate a coluna como texto no Excel.", ["codigo de barras", "ean", "gtin", "cod barras", "codbarras", "barras"]),
            new(VariationPrice, "Preço da variação", "Só quando a variação tem preço próprio.", ["preco da variacao"]),
            new(VariationCost, "Custo da variação", "Só quando a variação tem custo próprio.", ["custo da variacao"]) { IsCost = true },
            new(VariationMinimum, "Mínimo da variação", "Só quando a variação tem estoque mínimo próprio.", ["minimo da variacao", "estoque minimo da variacao"]),
            new(VariationActive, "Variação ativa", "Sim ou Não.", ["variacao ativa"]),
            new(Stock, "Estoque", "Saldo inicial das variações novas. O saldo das já cadastradas não muda.", ["estoque", "saldo", "quantidade", "qtd", "qtde", "estoque atual", "estoque inicial"]),
        ];
    }

    /// <summary>Colunas de categorias.</summary>
    public static class Category
    {
        public const string Name = "name";
        public const string Parent = "parent";
        public const string IsActive = "active";

        public static IReadOnlyList<ImportField> All { get; } =
        [
            new(Name, "Categoria", "Obrigatório.", ["categoria", "nome", "subcategoria"]),
            new(Parent, "Categoria principal", "Em branco nas categorias principais. A que não existe é criada.", ["categoria principal", "categoria pai", "pai"]),
            new(IsActive, "Ativa", "Sim ou Não.", ["ativa", "ativo", "situacao"]),
        ];
    }

    /// <summary>Colunas de clientes.</summary>
    public static class Customer
    {
        public const string Kind = "kind";
        public const string Name = "name";
        public const string Document = "document";
        public const string Phone = "phone";
        public const string WhatsApp = "whatsapp";
        public const string Email = "email";
        public const string BirthDate = "birth";
        public const string PostalCode = "postal";
        public const string State = "state";
        public const string City = "city";
        public const string District = "district";
        public const string Street = "street";
        public const string StreetNumber = "number";
        public const string Complement = "complement";
        public const string Notes = "notes";

        public static IReadOnlyList<ImportField> All { get; } =
        [
            new(Kind, "Tipo", "Pessoa física ou Pessoa jurídica. Em branco, vem do CPF ou do CNPJ.", ["tipo", "pessoa", "tipo de pessoa"]),
            new(Name, "Nome", "Nome ou razão social. Obrigatório nos clientes novos.", ["nome", "cliente", "nome do cliente", "nome completo", "razao social"]),
            new(Document, "CPF/CNPJ", "Com ou sem pontuação. Formate a coluna como texto no Excel.", ["cpf cnpj", "cpf", "cnpj", "documento"]),
            new(Phone, "Telefone", "Com DDD.", ["telefone", "fone", "tel", "celular"]),
            new(WhatsApp, "WhatsApp", "Com DDD.", ["whatsapp", "whats", "zap"]),
            new(Email, "E-mail", string.Empty, ["e mail", "email"]),
            new(BirthDate, "Nascimento", "Data, como 25/03/1990.", ["nascimento", "data de nascimento", "aniversario", "data nasc"]),
            new(PostalCode, "CEP", string.Empty, ["cep"]),
            new(State, "UF", "Sigla, como CE.", ["uf", "estado"]),
            new(City, "Cidade", string.Empty, ["cidade", "municipio"]),
            new(District, "Bairro", string.Empty, ["bairro"]),
            new(Street, "Endereço", "Rua, avenida ou praça.", ["endereco", "rua", "logradouro"]),
            new(StreetNumber, "Número", string.Empty, ["numero", "nº", "no", "num"]),
            new(Complement, "Complemento", string.Empty, ["complemento"]),
            new(Notes, "Observações", string.Empty, ["observacoes", "observacao", "obs"]),
        ];
    }

    public static IReadOnlyList<ImportField> For(ImportKind kind) => kind switch
    {
        ImportKind.Categories => Category.All,
        ImportKind.Customers => Customer.All,
        _ => Product.All,
    };

    /// <summary>
    /// Associa cada campo à coluna de mesmo nome ou de um nome conhecido. Sem coluna "Nome", a "Descrição" vira o nome, como em muitos
    /// sistemas de loja.
    /// </summary>
    public static Dictionary<string, int> Suggest(IReadOnlyList<ImportField> fields, IReadOnlyList<string> headers)
    {
        ArgumentNullException.ThrowIfNull(fields);
        ArgumentNullException.ThrowIfNull(headers);
        var simple = headers.Select(CsvValues.Simplify).ToList();
        var columns = new Dictionary<string, int>();
        var used = new HashSet<int>();

        // Primeiro os nomes exatos, depois os conhecidos: "Código" não toma a coluna "Código do produto".
        foreach (var matchesName in new[] { true, false })
        {
            foreach (var field in fields.Where(field => !columns.ContainsKey(field.Key)))
            {
                IReadOnlyList<string> candidates = matchesName ? [CsvValues.Simplify(field.Name)] : field.Synonyms;
                var column = candidates.Select(candidate => simple.FindIndex(header => header == candidate))
                    .FirstOrDefault(index => index >= 0 && !used.Contains(index), -1);
                if (column >= 0)
                {
                    columns[field.Key] = column;
                    used.Add(column);
                }
            }
        }

        if (fields.Any(field => field.Key == Product.Description) && !columns.ContainsKey(Product.Name)
            && columns.Remove(Product.Description, out var description))
        {
            columns[Product.Name] = description;
        }

        return columns;
    }
}
