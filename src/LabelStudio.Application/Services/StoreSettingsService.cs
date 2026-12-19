using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Interfaces.Storage;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.Services;

/// <summary>O que o administrador altera na tela de configurações do StockManager, gravado de uma vez.</summary>
public sealed record StoreOptions
{
    public StoreProfile Profile { get; init; } = new();

    /// <summary>Maior desconto, em percentual, que dispensa autorização.</summary>
    public decimal MaxDiscountPercent { get; init; }

    public IReadOnlyList<PaymentMethod> PaymentMethods { get; init; } = [];

    public bool AllowsNegativeStock { get; init; }

    /// <summary>Só deixa registrar vendas com o caixa aberto.</summary>
    public bool RequiresOpenCashRegister { get; init; }

    public bool GeneratesBarcodes { get; init; }

    public bool UsesCategories { get; init; }

    public ReceiptPaper ReceiptPaper { get; init; } = ReceiptPaper.Roll80;

    public string ReceiptMessage { get; init; } = string.Empty;

    public static StoreOptions From(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new()
        {
            Profile = StoreProfile.From(settings),
            MaxDiscountPercent = settings.Store.MaxDiscountPercent,
            PaymentMethods = settings.Store.PaymentMethods,
            AllowsNegativeStock = settings.Store.AllowsNegativeStock,
            RequiresOpenCashRegister = settings.Store.RequiresOpenCashRegister,
            GeneratesBarcodes = settings.Store.GeneratesBarcodes,
            UsesCategories = settings.Store.UsesCategories,
            ReceiptPaper = settings.Store.ReceiptPaper,
            ReceiptMessage = settings.Store.ReceiptMessage,
        };
    }
}

/// <summary>Dados e regras da loja, logotipo e pasta de dados. Só quem tem a permissão de cada ação as altera.</summary>
public interface IStoreSettingsService
{
    /// <summary>Grava os dados e as regras da loja. Com qualquer problema, nada é gravado.</summary>
    Task<OperationResult<StoreOptions>> SaveAsync(StoreOptions options, CancellationToken cancellationToken = default);

    /// <summary>Logotipo atual; nulo quando a loja não tem.</summary>
    Task<byte[]?> GetLogoAsync(CancellationToken cancellationToken = default);

    /// <summary>Troca o logotipo; sem conteúdo, o retira.</summary>
    Task<OperationResult> SetLogoAsync(byte[]? content, CancellationToken cancellationToken = default);

    /// <summary>Passa a usar outra pasta de dados a partir da próxima abertura, levando os dados atuais para ela.</summary>
    Task<OperationResult> MoveDataAsync(string folder, CancellationToken cancellationToken = default);
}

/// <inheritdoc cref="IStoreSettingsService"/>
public sealed class StoreSettingsService(
    ISettingsService settings, IPictureRepository pictures, IDataLocation location, AccessControl access, TimeProvider clock)
    : IStoreSettingsService
{
    /// <summary>As imagens são reduzidas antes de chegar aqui; o limite só evita que um arquivo enorme pese nas cópias de segurança.</summary>
    public const int MaxLogoBytes = 2 * 1024 * 1024;

    private const int MinPhoneDigits = 10;
    private const int MaxPhoneDigits = 13;

    public async Task<OperationResult<StoreOptions>> SaveAsync(StoreOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (await access.DemandAsync(AccessRight.ManageSettings, cancellationToken) is { Succeeded: false } denied)
        {
            return Operation.Failure<StoreOptions>(denied.Issues);
        }

        var prepared = options with
        {
            Profile = options.Profile.Normalize(),
            MaxDiscountPercent = Math.Round(options.MaxDiscountPercent, 2),
            ReceiptMessage = TextCleaner.Paragraph(options.ReceiptMessage),
            ReceiptPaper = Enum.IsDefined(options.ReceiptPaper) ? options.ReceiptPaper : ReceiptPaper.Roll80,

            // Na ordem de sempre, para que a venda mostre as formas na mesma sequência.
            PaymentMethods = [.. Enum.GetValues<PaymentMethod>().Where(options.PaymentMethods.Contains)],
        };
        var issues = Validate(prepared);
        if (issues.HasErrors())
        {
            return Operation.Failure<StoreOptions>(issues);
        }

        var profile = prepared.Profile;
        await settings.UpdateAsync(
            current => current with
            {
                DefaultStoreName = profile.Name,
                Store = current.Store with
                {
                    TradeName = profile.TradeName,
                    Document = profile.Document,
                    Phone = profile.Phone,
                    WhatsApp = profile.WhatsApp,
                    Address = profile.Address,
                    MaxDiscountPercent = prepared.MaxDiscountPercent,
                    PaymentMethods = prepared.PaymentMethods,
                    AllowsNegativeStock = prepared.AllowsNegativeStock,
                    RequiresOpenCashRegister = prepared.RequiresOpenCashRegister,
                    GeneratesBarcodes = prepared.GeneratesBarcodes,
                    UsesCategories = prepared.UsesCategories,
                    ReceiptPaper = prepared.ReceiptPaper,
                    ReceiptMessage = prepared.ReceiptMessage,
                },
            },
            cancellationToken);
        return Operation.Success(prepared);
    }

    public async Task<byte[]?> GetLogoAsync(CancellationToken cancellationToken = default) =>
        settings.Current.Store.LogoId is { } id ? await pictures.GetAsync(id, cancellationToken) : null;

    public async Task<OperationResult> SetLogoAsync(byte[]? content, CancellationToken cancellationToken = default)
    {
        if (await access.DemandAsync(AccessRight.ManageSettings, cancellationToken) is { Succeeded: false } denied)
        {
            return denied;
        }

        if (content is { Length: > MaxLogoBytes })
        {
            return OperationResult.Failure("store.logo.size", "O logotipo pode ter até 2 MB. Escolha uma imagem menor.");
        }

        var previous = settings.Current.Store.LogoId;
        int? added = content is { Length: > 0 } ? await pictures.AddAsync(content, clock.GetUtcNow().UtcDateTime, cancellationToken) : null;
        await settings.UpdateAsync(current => current with { Store = current.Store with { LogoId = added } }, cancellationToken);

        // A imagem antiga só sai depois que a configuração aponta para a nova: uma falha no meio deixa uma imagem sobrando, nunca a loja sem logotipo.
        if (previous is { } old && old != added)
        {
            await pictures.RemoveAsync(old, cancellationToken);
        }

        return OperationResult.Success;
    }

    public async Task<OperationResult> MoveDataAsync(string folder, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        if (await access.DemandAsync(AccessRight.RestoreData, cancellationToken) is { Succeeded: false } denied)
        {
            return denied;
        }

        try
        {
            await location.MoveToAsync(folder, cancellationToken);
            return OperationResult.Success;
        }
        catch (DataStoreException exception)
        {
            return OperationResult.Failure("store.folder", exception.Message);
        }
    }

    private static List<ValidationIssue> Validate(StoreOptions options)
    {
        var issues = new List<ValidationIssue>();
        var profile = options.Profile;
        if (profile.Name.Length == 0)
        {
            issues.Add(ValidationIssue.Error("store.name.required", "Informe o nome da loja."));
        }

        CheckLength(issues, "store.name.length", "O nome da loja", profile.Name, StoreProfile.NameMaxLength);
        CheckLength(issues, "store.tradename.length", "A razão social", profile.TradeName, StoreProfile.NameMaxLength);
        CheckLength(issues, "store.address.length", "O endereço", profile.Address, StoreProfile.AddressMaxLength);
        if (profile.Document.Length > 0 && !TaxDocument.IsCnpj(profile.Document))
        {
            issues.Add(ValidationIssue.Error("store.document.cnpj", "Este CNPJ não é válido. Confira os caracteres."));
        }

        CheckPhone(issues, "store.phone.length", "O telefone", profile.Phone);
        CheckPhone(issues, "store.whatsapp.length", "O WhatsApp", profile.WhatsApp);
        if (options.MaxDiscountPercent is < 0 or > 100)
        {
            issues.Add(ValidationIssue.Error("store.discount.range", "O limite de desconto vai de 0% a 100%."));
        }

        if (options.PaymentMethods.Count == 0)
        {
            issues.Add(ValidationIssue.Error("store.payment.required", "Deixe pelo menos uma forma de pagamento aceita."));
        }

        CheckLength(issues, "store.receipt.length", "A mensagem do comprovante", options.ReceiptMessage, StoreSettings.ReceiptMessageMaxLength);

        return issues;
    }

    private static void CheckLength(List<ValidationIssue> issues, string code, string field, string value, int maximum)
    {
        if (value.Length > maximum)
        {
            issues.Add(ValidationIssue.Error(code, $"{field} pode ter até {maximum} caracteres."));
        }
    }

    private static void CheckPhone(List<ValidationIssue> issues, string code, string field, string digits)
    {
        if (digits.Length > 0 && digits.Length is < MinPhoneDigits or > MaxPhoneDigits)
        {
            issues.Add(ValidationIssue.Error(code, $"{field} precisa do DDD e do número, como (11) 3456-7890."));
        }
    }
}
