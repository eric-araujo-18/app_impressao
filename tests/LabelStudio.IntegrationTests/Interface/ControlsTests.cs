using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using LabelStudio.Desktop.Controls;
using LabelStudio.Domain.Enums;
using LabelStudio.IntegrationTests.Support;

namespace LabelStudio.IntegrationTests.Interface;

/// <summary>Controles próprios, com o modelo visual real.</summary>
[Collection(InterfaceGroup.Name)]
public sealed class ControlsTests(InterfaceHost host)
{
    [Theory]
    [InlineData("12,5", 12.5)]
    [InlineData("12.5", 12.5)]
    [InlineData(" 7 ", 7)]
    public Task Campo_numerico_aceita_virgula_e_ponto(string typed, double expected) => WithNumberBoxAsync(() => new NumberBox { Maximum = 100 }, (box, text) =>
    {
        text.Text = typed;
        Assert.Equal(expected, box.Value);
    });

    [Fact]
    public Task Campo_numerico_so_corrige_para_o_limite_ao_sair() => WithNumberBoxAsync(() => new NumberBox { Minimum = 10, Maximum = 50, Value = 20 }, (box, text) =>
    {
        // "4" pode ser o começo de "40": o valor anterior continua valendo até o fim da digitação.
        text.Text = "4";
        Assert.Equal(20, box.Value);
        text.Text = "400";
        Assert.Equal(20, box.Value);
        box.Commit();
        Assert.Equal(50, box.Value);
        Assert.Equal("50", text.Text);
    });

    [Fact]
    public Task Campo_numerico_descarta_o_que_nao_e_numero() => WithNumberBoxAsync(() => new NumberBox { Value = 3 }, (box, text) =>
    {
        text.Text = "abc";
        box.Commit();
        Assert.Equal(3, box.Value);
        Assert.Equal("3", text.Text);
        text.Text = string.Empty;
        box.Commit();
        Assert.Equal("3", text.Text);
    });

    [Fact]
    public Task Campo_numerico_com_texto_para_vazio_aceita_ficar_sem_valor() => WithNumberBoxAsync(
        () => new NumberBox { Value = 3, EmptyText = "Automático" },
        (box, text) =>
        {
            text.Text = string.Empty;
            Assert.Null(box.Value);
            Assert.True(box.IsEmptyShown);
            box.Increment(1);
            Assert.Equal(1, box.Value);
        });

    [Fact]
    public Task Medida_e_mostrada_na_unidade_do_usuario_e_guardada_em_milimetros() => WithNumberBoxAsync(
        () => new NumberBox { IsMeasure = true, Maximum = 200, Value = 50 },
        (box, text) =>
        {
            Assert.Equal(("50", "mm"), (text.Text, box.DisplaySuffix));
            Ui.SetUnit(box, LengthUnit.Centimeter);
            Assert.Equal(("5", "cm"), (text.Text, box.DisplaySuffix));
            text.Text = "4,25";
            Assert.Equal(42.5, box.Value!.Value, 6);
            Ui.SetUnit(box, LengthUnit.Inch);
            Assert.Equal(42.5, box.Value!.Value, 6);

            // Entrar e sair do campo sem digitar não pode mudar a medida por causa do arredondamento da unidade.
            box.Commit();
            Assert.Equal(42.5, box.Value!.Value, 6);
        });

    [Fact]
    public Task Lista_de_opcoes_mantem_a_escolha_quando_as_opcoes_sao_recriadas() => WithWindowAsync(async (window, idle) =>
    {
        var model = new ListModel();
        var combo = new ComboBox { DataContext = model };
        combo.SetBinding(ItemsControl.ItemsSourceProperty, nameof(ListModel.Options));
        combo.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty, nameof(ListModel.Selected));
        window.Content = combo;
        await idle();
        Assert.Equal("B", combo.SelectedItem);

        model.Recreate();
        await idle();
        Assert.Equal("B", combo.SelectedItem);
        Assert.Equal("B", model.Selected);
    });

    private Task WithNumberBoxAsync(Func<NumberBox> create, Action<NumberBox, TextBox> test) => WithWindowAsync(async (window, idle) =>
    {
        var box = create();
        window.Content = box;
        await idle();
        test(box, Assert.IsType<TextBox>(box.Template.FindName("PART_Text", box)));
    });

    private Task WithWindowAsync(Func<Window, Func<Task>, Task> test) => host.RunInInterfaceAsync(async () =>
    {
        var window = new Window { Width = 300, Height = 200, ShowInTaskbar = false };
        window.Show();
        try
        {
            await test(window, async () => await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle));
        }
        finally
        {
            window.Close();
        }
    });

    private sealed class ListModel : System.ComponentModel.INotifyPropertyChanged
    {
        private string? _selected = "B";

        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

        public string[] Options { get; private set; } = ["A", "B", "C"];

        /// <summary>Como nas telas reais, o nulo que a lista informa ao ser recriada é ignorado.</summary>
        public string? Selected
        {
            get => _selected;
            set => _selected = value ?? _selected;
        }

        public void Recreate()
        {
            Options = ["A", "B", "C", "D"];
            PropertyChanged?.Invoke(this, new(nameof(Options)));
        }
    }
}
