using LabelStudio.Application.DTOs;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.Validators;
using Columns = LabelStudio.Application.Exchange.ImportFields.Customer;

namespace LabelStudio.Application.Exchange;

/// <summary>
/// Prévia da importação de clientes. O cliente é reconhecido pelo CPF ou CNPJ; sem documento, pelo nome, desde que só um cliente o tenha.
/// Células vazias mantêm o que está cadastrado. Só os campos do cadastro são importados, nada além do que a loja já guarda.
/// </summary>
internal sealed class CustomerImportPlanner(
    ImportRequest request, IReadOnlyList<ImportField> fields, ImportSettings settings, IReadOnlyList<Customer> customers)
{
    private const string ExcelZerosCode = "import.customer.zeros";

    public ImportPlan Plan()
    {
        var stored = customers.Where(customer => !customer.IsAnonymized).ToList();
        var byDocument = stored.Where(customer => customer.Document.Length > 0).ToLookup(customer => customer.Document);
        var byName = stored.ToLookup(customer => CsvValues.Simplify(customer.Name));
        var documents = new Dictionary<string, int>();
        var matched = new Dictionary<int, int>();
        var rows = new List<ImportRow>();
        var written = new List<Customer>();
        foreach (var row in request.Table.Rows)
        {
            var values = new ImportLine(row, request.Columns, fields);
            var data = Read(values);
            var item = data.Name ?? (data.Document is { } shown ? TaxDocument.Format(shown) : "(sem nome)");
            var current = Locate(data, values, byDocument, byName, documents);
            if (current is not null && !matched.TryAdd(current.Id, row.Line))
            {
                values.Error("import.customer.repeated", $"Repete o cliente da linha {matched[current.Id]}.");
            }

            rows.Add(values.HasErrors
                ? new ImportRow(row.Line, item, ImportAction.Error, string.Empty, values.Issues)
                : Plan(current, data, values, item, written));
        }

        return new ImportPlan(rows, new ImportBatch { Customers = written });
    }

    private static CustomerKind? FindKind(string text) => CsvValues.Simplify(text) switch
    {
        "pessoa fisica" or "fisica" or "pf" or "f" or "cpf" => CustomerKind.Individual,
        "pessoa juridica" or "juridica" or "pj" or "j" or "cnpj" or "empresa" => CustomerKind.Company,
        _ => null,
    };

    private static Data Read(ImportLine values) => new()
    {
        Kind = values.Choice(Columns.Kind, FindKind, "Pessoa física ou Pessoa jurídica"),
        Name = values.Text(Columns.Name),
        Document = ReadDocument(values),
        Phone = values.Code(Columns.Phone),
        WhatsApp = values.Code(Columns.WhatsApp),
        Email = values.Text(Columns.Email),
        BirthDate = values.Date(Columns.BirthDate),
        PostalCode = ReadPostalCode(values),
        State = values.Text(Columns.State),
        City = values.Text(Columns.City),
        District = values.Text(Columns.District),
        Street = values.Text(Columns.Street),
        StreetNumber = values.Text(Columns.StreetNumber),
        Complement = values.Text(Columns.Complement),
        Notes = values.Text(Columns.Notes),
    };

    /// <summary>CPF e CNPJ sem pontuação. Os zeros à esquerda que o Excel apaga são repostos quando o documento fica válido com eles.</summary>
    private static string? ReadDocument(ImportLine values)
    {
        if (values.Code(Columns.Document) is not { } text)
        {
            return null;
        }

        var document = TaxDocument.Clean(text);
        if (document.All(char.IsAsciiDigit) && document.Length < TaxDocument.CnpjLength)
        {
            foreach (var (length, name, isValid) in new (int, string, Func<string, bool>)[]
            {
                (TaxDocument.CpfLength, "CPF", TaxDocument.IsCpf),
                (TaxDocument.CnpjLength, "CNPJ", TaxDocument.IsCnpj),
            })
            {
                if (document.Length < length && document.Length >= length - 2 && isValid(document.PadLeft(length, '0')))
                {
                    values.Warning(ExcelZerosCode, $"O {name} veio sem os zeros do início, que o Excel costuma apagar; eles foram repostos.");
                    return document.PadLeft(length, '0');
                }
            }
        }

        return document;
    }

    private static string? ReadPostalCode(ImportLine values)
    {
        if (values.Code(Columns.PostalCode) is not { } text)
        {
            return null;
        }

        var digits = TextCleaner.Digits(text);
        if (digits.Length == 7)
        {
            values.Warning(ExcelZerosCode, "O CEP veio sem o zero do início, que o Excel costuma apagar; ele foi reposto.");
            return "0" + digits;
        }

        return digits;
    }

    private static Customer? Locate(
        Data data, ImportLine values, ILookup<string, Customer> byDocument, ILookup<string, Customer> byName, Dictionary<string, int> documents)
    {
        if (data.Document is { Length: > 0 } document)
        {
            if (!documents.TryAdd(document, values.Number))
            {
                values.Error("import.customer.repeated", $"Repete o CPF ou CNPJ da linha {documents[document]}.");
            }

            return byDocument[document].FirstOrDefault();
        }

        if (data.Name is not { } name)
        {
            values.Error("import.customer.key", "Informe o nome ou o CPF/CNPJ do cliente.");
            return null;
        }

        var named = byName[CsvValues.Simplify(name)].ToList();
        if (named.Count > 1)
        {
            values.Error(
                "import.customer.name",
                $"Há {named.Count} clientes chamados \"{name}\". Informe o CPF ou o CNPJ para saber qual atualizar.");
            return null;
        }

        return named.FirstOrDefault();
    }

    private ImportRow Plan(Customer? stored, Data data, ImportLine values, string item, List<Customer> written)
    {
        if (stored is null && request.Mode == ImportMode.UpdateOnly)
        {
            return new ImportRow(values.Number, item, ImportAction.Skip, "Cliente não cadastrado. No modo \"Só atualizar\", nada é incluído.", values.Issues);
        }

        if (stored is not null && request.Mode == ImportMode.AddOnly)
        {
            return new ImportRow(values.Number, stored.Name, ImportAction.Skip, "Já cadastrado. No modo \"Só incluir novos\", nada muda.", values.Issues);
        }

        var customer = stored?.Clone() ?? new Customer { CreatedAtUtc = settings.NowUtc };
        Apply(customer, data);
        customer.Normalize();
        values.Issues.AddRange(CustomerValidator.Validate(customer, settings.Today));
        if (values.HasErrors)
        {
            return new ImportRow(values.Number, item, ImportAction.Error, string.Empty, values.Issues);
        }

        customer.UpdatedAtUtc = settings.NowUtc;
        if (stored is null)
        {
            written.Add(customer);
            var details = customer.Document.Length > 0 ? $"Cliente novo, {Document(customer)}." : "Cliente novo.";
            return new ImportRow(values.Number, customer.Name, ImportAction.Add, details, values.Issues);
        }

        var changes = Compare(stored, customer);
        if (changes.Count == 0)
        {
            return new ImportRow(values.Number, customer.Name, ImportAction.Unchanged, "Nada muda.", values.Issues);
        }

        written.Add(customer);
        return new ImportRow(values.Number, stored.Name, ImportAction.Update, changes.ToString(), values.Issues);
    }

    /// <summary>Copia o que veio preenchido. Sem a coluna Tipo, o tipo vem do documento: CNPJ é pessoa jurídica.</summary>
    private static void Apply(Customer customer, Data data)
    {
        customer.Name = data.Name ?? customer.Name;
        customer.Document = data.Document ?? customer.Document;
        customer.Kind = data.Kind
            ?? (data.Document is { } document ? (document.Length == TaxDocument.CnpjLength ? CustomerKind.Company : CustomerKind.Individual) : customer.Kind);
        customer.Phone = data.Phone ?? customer.Phone;
        customer.WhatsApp = data.WhatsApp ?? customer.WhatsApp;
        customer.Email = data.Email ?? customer.Email;
        customer.BirthDate = data.BirthDate ?? customer.BirthDate;
        customer.PostalCode = data.PostalCode ?? customer.PostalCode;
        customer.State = data.State ?? customer.State;
        customer.City = data.City ?? customer.City;
        customer.District = data.District ?? customer.District;
        customer.Street = data.Street ?? customer.Street;
        customer.StreetNumber = data.StreetNumber ?? customer.StreetNumber;
        customer.Complement = data.Complement ?? customer.Complement;
        customer.Notes = data.Notes ?? customer.Notes;
    }

    private static ChangeList Compare(Customer before, Customer after)
    {
        var changes = new ChangeList();
        changes.Add("Tipo", before.Kind.ToDisplayName(), after.Kind.ToDisplayName());
        changes.Add("Nome", before.Name, after.Name);
        changes.Add("CPF/CNPJ", Document(before), Document(after));
        changes.Add("Telefone", BrazilianFormat.Phone(before.Phone), BrazilianFormat.Phone(after.Phone));
        changes.Add("WhatsApp", BrazilianFormat.Phone(before.WhatsApp), BrazilianFormat.Phone(after.WhatsApp));
        changes.Add("E-mail", before.Email, after.Email);
        changes.Add("Nascimento", BrazilianFormat.Date(before.BirthDate), BrazilianFormat.Date(after.BirthDate));
        changes.Add("CEP", BrazilianFormat.PostalCode(before.PostalCode), BrazilianFormat.PostalCode(after.PostalCode));
        changes.Add("UF", before.State, after.State);
        changes.Add("Cidade", before.City, after.City);
        changes.Add("Bairro", before.District, after.District);
        changes.Add("Endereço", before.Street, after.Street);
        changes.Add("Número", before.StreetNumber, after.StreetNumber);
        changes.Add("Complemento", before.Complement, after.Complement);
        changes.Add("Observações", before.Notes.Length <= 40 ? before.Notes : before.Notes[..37] + "...", after.Notes.Length <= 40 ? after.Notes : after.Notes[..37] + "...");
        return changes;
    }

    private static string Document(Customer customer) =>
        customer.Document.Length == 0 ? string.Empty : $"{(customer.Kind == CustomerKind.Company ? "CNPJ" : "CPF")} {TaxDocument.Format(customer.Document)}";

    /// <summary>Uma linha lida. Os valores nulos mantêm o que está cadastrado.</summary>
    private sealed record Data
    {
        public CustomerKind? Kind { get; init; }

        public string? Name { get; init; }

        public string? Document { get; init; }

        public string? Phone { get; init; }

        public string? WhatsApp { get; init; }

        public string? Email { get; init; }

        public DateOnly? BirthDate { get; init; }

        public string? PostalCode { get; init; }

        public string? State { get; init; }

        public string? City { get; init; }

        public string? District { get; init; }

        public string? Street { get; init; }

        public string? StreetNumber { get; init; }

        public string? Complement { get; init; }

        public string? Notes { get; init; }
    }
}
