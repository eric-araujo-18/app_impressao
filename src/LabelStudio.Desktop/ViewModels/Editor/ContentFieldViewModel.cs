using CommunityToolkit.Mvvm.ComponentModel;
using LabelStudio.Application.Editing;
using LabelStudio.Application.Services;
using LabelStudio.Desktop.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Desktop.ViewModels.Editor;

/// <summary>Um dos campos de dados: se aparece na etiqueta e o valor na etiqueta ativa.</summary>
public sealed class ContentFieldViewModel(ElementKind kind, LabelEditingSession session, NotificationService notifications)
    : ObservableObject
{
    private string _priceText = string.Empty;

    public ElementKind Kind => kind;

    public string Label => kind.ToDisplayName();

    public string Watermark => kind switch
    {
        ElementKind.StoreName => "Ex.: Loja Central",
        ElementKind.ProductName => "Ex.: Camiseta básica",
        ElementKind.ProductCode => "Ex.: CAM-001",
        ElementKind.Price => "Ex.: 59,90",
        ElementKind.Size => "Ex.: M",
        ElementKind.Color => "Ex.: Azul",
        ElementKind.Barcode => "Ex.: 7891234567895",
        _ => string.Empty,
    };

    public int MaxLength => kind switch
    {
        ElementKind.ProductCode => Product.CodeMaxLength,
        ElementKind.Size => Product.SizeMaxLength,
        ElementKind.Color => Product.ColorMaxLength,
        ElementKind.Barcode => Product.BarcodeMaxLength,
        ElementKind.Price => 16,
        _ => Product.NameMaxLength,
    };

    /// <summary>Mostra ou oculta o campo na etiqueta, sem perder o que foi digitado.</summary>
    public bool IsActive
    {
        get => session.IsFieldActive(kind);
        set
        {
            if (value != IsActive && !session.SetFieldActive(kind, value))
            {
                notifications.ShowInfo(
                    $"{Label} foi colocado sobre outros campos por falta de espaço.",
                    "Organizar automaticamente",
                    session.ArrangeAutomatically);
            }
        }
    }

    public string Value
    {
        get => kind == ElementKind.Price ? _priceText : Read(session.ActiveContent);
        set
        {
            if (kind == ElementKind.Price)
            {
                WritePrice(value);
            }
            else if (kind == ElementKind.StoreName)
            {
                session.SetStoreName(value);
            }
            else
            {
                session.UpdateActiveContent(content => Write(content, value), kind.ToString());
            }

            ActivateWhenFilled(value);
        }
    }

    /// <summary>Explica por que o valor digitado não pode ser usado.</summary>
    public string Problem { get; private set; } = string.Empty;

    public bool HasProblem => Problem.Length > 0;

    public void Refresh()
    {
        if (kind == ElementKind.Price)
        {
            RefreshPrice();
        }

        OnPropertyChanged(nameof(IsActive));
        OnPropertyChanged(nameof(Value));
        OnPropertyChanged(nameof(Problem));
        OnPropertyChanged(nameof(HasProblem));
    }

    public void SetProblem(string problem) => Problem = problem;

    /// <summary>Texto que os leitores de tela anunciam quando o item aparece em uma lista.</summary>
    public override string ToString() => Label;

    /// <summary>Digitar em um campo desligado mostra que ele é desejado na etiqueta.</summary>
    private void ActivateWhenFilled(string value)
    {
        if (!IsActive && !string.IsNullOrWhiteSpace(value) && !session.Document.Elements.Any(element => element.Kind == kind))
        {
            IsActive = true;
        }
    }

    private void WritePrice(string value)
    {
        _priceText = value;
        if (!ElementTextResolver.TryParsePrice(value, out var price))
        {
            Problem = "Digite o preço em números, como 59,90.";
            OnPropertyChanged(nameof(Problem));
            OnPropertyChanged(nameof(HasProblem));
            return;
        }

        Problem = price is < 0 or > Product.MaxPrice ? "Este preço está fora do limite aceito." : string.Empty;
        if (Problem.Length == 0)
        {
            session.UpdateActiveContent(content => content with { Price = price }, nameof(ElementKind.Price));
        }

        OnPropertyChanged(nameof(Problem));
        OnPropertyChanged(nameof(HasProblem));
    }

    /// <summary>Mantém o texto como foi digitado ("59,9") enquanto ele representar o mesmo preço do documento.</summary>
    private void RefreshPrice()
    {
        var price = session.ActiveContent.Price;
        if (!ElementTextResolver.TryParsePrice(_priceText, out var typed) || typed != price)
        {
            _priceText = price is { } value ? ElementTextResolver.FormatPrice(value) : string.Empty;
            Problem = string.Empty;
        }
    }

    private string Read(LabelContent content) => kind switch
    {
        ElementKind.StoreName => content.StoreName,
        ElementKind.ProductName => content.ProductName,
        ElementKind.ProductCode => content.ProductCode,
        ElementKind.Size => content.Size,
        ElementKind.Color => content.Color,
        ElementKind.Barcode => content.Barcode,
        _ => string.Empty,
    };

    private LabelContent Write(LabelContent content, string value) => kind switch
    {
        ElementKind.ProductName => content with { ProductName = value },
        ElementKind.ProductCode => content with { ProductCode = value },
        ElementKind.Size => content with { Size = value },
        ElementKind.Color => content with { Color = value },
        ElementKind.Barcode => content with { Barcode = value },
        _ => content,
    };
}
