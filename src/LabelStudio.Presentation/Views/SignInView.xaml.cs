using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using LabelStudio.Presentation.ViewModels;

namespace LabelStudio.Presentation.Views;

/// <summary>Tela de entrada. O foco vai para o primeiro campo ao aparecer e a cada troca de etapa.</summary>
public partial class SignInView : UserControl
{
    private SignInViewModel? _viewModel;

    public SignInView()
    {
        InitializeComponent();
        Loaded += (_, _) => FocusFirstField();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        _viewModel?.PropertyChanged -= OnViewModelChanged;
        _viewModel = e.NewValue as SignInViewModel;
        _viewModel?.PropertyChanged += OnViewModelChanged;
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SignInViewModel.Mode))
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, FocusFirstField);
        }
    }

    /// <summary>Com o usuário já preenchido, como depois de um bloqueio, o foco vai direto para a senha.</summary>
    private void FocusFirstField()
    {
        if (_viewModel is { IsSigningIn: true, Login.Length: > 0 })
        {
            var password = FindPassword(Form);
            if (password is not null && password.Focus())
            {
                return;
            }
        }

        Form.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
    }

    private static PasswordBox? FindPassword(DependencyObject parent)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>())
        {
            if (child is PasswordBox { IsVisible: true } box)
            {
                return box;
            }

            if (FindPassword(child) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
