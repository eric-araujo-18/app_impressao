using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.DTOs;

/// <summary>Tamanho gravado pelo usuário para reutilizar.</summary>
public sealed record CustomLabelSize(SizeMm Size, int Columns);

/// <summary>Preferências do aplicativo. São gravadas automaticamente a cada alteração.</summary>
public sealed record AppSettings
{
    public AppTheme Theme { get; init; } = AppTheme.System;

    /// <summary>Unidade exibida nos campos de medida; o armazenamento é sempre em milímetros.</summary>
    public LengthUnit Unit { get; init; } = LengthUnit.Millimeter;

    public SizeMm DefaultLabelSize { get; init; } = new(50, 30);

    public double DefaultMarginMm { get; init; } = 1.5;

    public double DefaultSpacingMm { get; init; } = 2;

    /// <summary>Nome da loja preenchido nas etiquetas novas.</summary>
    public string DefaultStoreName { get; init; } = string.Empty;

    public string DefaultFontFamily { get; init; } = LabelElement.DefaultFontFamily;

    /// <summary>Mostra a visualização de impressão antes de cada envio.</summary>
    public bool ReviewBeforePrinting { get; init; } = true;

    /// <summary>Aproxima os elementos arrastados de margens e alinhamentos.</summary>
    public bool SnapToGuides { get; init; } = true;

    /// <summary>Mostra a grade milimetrada no editor.</summary>
    public bool ShowGrid { get; init; }

    /// <summary>Reabre a última etiqueta em edição ao iniciar.</summary>
    public bool RestoreDraft { get; init; } = true;

    public IReadOnlyList<CustomLabelSize> CustomSizes { get; init; } = [];

    /// <summary>Dados da loja e regras do StockManager. O nome da loja é <see cref="DefaultStoreName"/>, o mesmo das etiquetas.</summary>
    public StoreSettings Store { get; init; } = new();
}

/// <summary>Configurações do StockManager.</summary>
public sealed record StoreSettings
{
    public const decimal DefaultMaxDiscountPercent = 10;
    public const int DefaultBackupsToKeep = 15;
    public const int MaxBackupsToKeep = 365;
    public const int DefaultLockAfterMinutes = 30;
    public const int MaxLockAfterMinutes = 480;
    public const int ReceiptMessageMaxLength = 200;
    public const string DefaultReceiptMessage = "Obrigado pela preferência!";

    public string TradeName { get; init; } = string.Empty;

    /// <summary>CNPJ sem pontuação; opcional.</summary>
    public string Document { get; init; } = string.Empty;

    public string Phone { get; init; } = string.Empty;

    public string WhatsApp { get; init; } = string.Empty;

    public string Address { get; init; } = string.Empty;

    /// <summary>Logotipo, guardado com as fotos dos produtos.</summary>
    public int? LogoId { get; init; }

    /// <summary>Maior desconto, em percentual, que dispensa autorização.</summary>
    public decimal MaxDiscountPercent { get; init; } = DefaultMaxDiscountPercent;

    /// <summary>O que os funcionários podem fazer sem pedir autorização. Os administradores podem tudo.</summary>
    public IReadOnlyList<AccessRight> EmployeePermissions { get; init; } = AccessRules.EmployeeDefaults;

    /// <summary>Minutos sem uso até o StockManager pedir a senha de novo; zero não bloqueia.</summary>
    public int LockAfterMinutes { get; init; } = DefaultLockAfterMinutes;

    public bool AllowsNegativeStock { get; init; }

    /// <summary>Só deixa registrar vendas com o caixa aberto.</summary>
    public bool RequiresOpenCashRegister { get; init; }

    /// <summary>Numera com código interno os produtos sem código de barras.</summary>
    public bool GeneratesBarcodes { get; init; } = true;

    /// <summary>Mostra as categorias no cadastro, nas listas e nos relatórios. Desligado, as já criadas ficam guardadas, sem aparecer.</summary>
    public bool UsesCategories { get; init; }

    public ReceiptPaper ReceiptPaper { get; init; } = ReceiptPaper.Roll80;

    /// <summary>Texto no fim do comprovante da venda; pode ficar vazio.</summary>
    public string ReceiptMessage { get; init; } = DefaultReceiptMessage;

    public IReadOnlyList<PaymentMethod> PaymentMethods { get; init; } = Enum.GetValues<PaymentMethod>();

    /// <summary>Pasta das cópias de segurança; vazia usa a subpasta dos dados.</summary>
    public string BackupFolder { get; init; } = string.Empty;

    public BackupFrequency BackupFrequency { get; init; } = BackupFrequency.Daily;

    /// <summary>Quantas cópias automáticas manter. As manuais nunca são apagadas.</summary>
    public int BackupsToKeep { get; init; } = DefaultBackupsToKeep;
}
