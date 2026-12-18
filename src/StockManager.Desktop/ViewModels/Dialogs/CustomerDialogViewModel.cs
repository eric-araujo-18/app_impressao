using CommunityToolkit.Mvvm.ComponentModel;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.Validators;

namespace StockManager.Desktop.ViewModels.Dialogs;

/// <summary>Cadastro de cliente. Só o nome é obrigatório: a loja guarda apenas o que usa.</summary>
public sealed partial class CustomerDialogViewModel : EditorDialogViewModel<Customer>
{
    private readonly Customer _original;
    private readonly ICustomerService _customers;

    public CustomerDialogViewModel(Customer customer, ICustomerService customers, DialogService dialogs)
        : base(dialogs)
    {
        ArgumentNullException.ThrowIfNull(customer);
        _original = customer;
        _customers = customers;
        Kind = Kinds.Single(kind => kind.Value == customer.Kind);
        Name = customer.Name;
        Document = TaxDocument.Format(customer.Document);
        Phone = BrazilianFormat.Phone(customer.Phone);
        WhatsApp = BrazilianFormat.Phone(customer.WhatsApp);
        Email = customer.Email;
        BirthDate = customer.BirthDate;
        PostalCode = BrazilianFormat.PostalCode(customer.PostalCode);
        State = customer.State;
        City = customer.City;
        District = customer.District;
        Street = customer.Street;
        StreetNumber = customer.StreetNumber;
        Complement = customer.Complement;
        Notes = customer.Notes;
        TrackChanges();
    }

    public override string Title => IsNew ? "Novo cliente" : _original.Name;

    public override double Width => 780;

    public static IReadOnlyList<Choice<CustomerKind>> Kinds { get; } =
        [.. Enum.GetValues<CustomerKind>().Select(kind => new Choice<CustomerKind>(kind, kind.ToDisplayName()))];

    public static IReadOnlyList<string> States => CustomerValidator.States;

    public bool IsNew => _original.Id == 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCompany), nameof(NameLabel), nameof(DocumentLabel))]
    public partial Choice<CustomerKind> Kind { get; set; }

    public bool IsCompany => Kind.Value == CustomerKind.Company;

    public string NameLabel => IsCompany ? "Razão social" : "Nome";

    public string DocumentLabel => IsCompany ? "CNPJ" : "CPF";

    [ObservableProperty]
    public partial string Name { get; set; }

    [ObservableProperty]
    public partial string Document { get; set; }

    [ObservableProperty]
    public partial string Phone { get; set; }

    [ObservableProperty]
    public partial string WhatsApp { get; set; }

    [ObservableProperty]
    public partial string Email { get; set; }

    [ObservableProperty]
    public partial DateOnly? BirthDate { get; set; }

    [ObservableProperty]
    public partial string PostalCode { get; set; }

    [ObservableProperty]
    public partial string State { get; set; }

    [ObservableProperty]
    public partial string City { get; set; }

    [ObservableProperty]
    public partial string District { get; set; }

    [ObservableProperty]
    public partial string Street { get; set; }

    [ObservableProperty]
    public partial string StreetNumber { get; set; }

    [ObservableProperty]
    public partial string Complement { get; set; }

    [ObservableProperty]
    public partial string Notes { get; set; }

    protected override Task<OperationResult<Customer>> SubmitAsync()
    {
        var customer = _original.Clone();
        customer.Kind = Kind.Value;
        customer.Name = Name;
        customer.Document = Document;
        customer.Phone = Phone;
        customer.WhatsApp = WhatsApp;
        customer.Email = Email;
        customer.BirthDate = IsCompany ? null : BirthDate;
        customer.PostalCode = PostalCode;
        customer.State = State;
        customer.City = City;
        customer.District = District;
        customer.Street = Street;
        customer.StreetNumber = StreetNumber;
        customer.Complement = Complement;
        customer.Notes = Notes;
        return _customers.SaveAsync(customer);
    }
}
