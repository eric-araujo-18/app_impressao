using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using LabelStudio.Domain.Enums;
using Microsoft.Win32;

namespace LabelStudio.Presentation.Services;

/// <summary>Cores próprias de um aplicativo, aplicadas por cima das do tema comum.</summary>
/// <param name="Source">Endereço dos dicionários sem o final: ".Light.xaml" ou ".Dark.xaml" é acrescentado conforme o tema.</param>
public sealed record ThemePalette(string Source);

/// <summary>Aplica o tema claro ou escuro e acompanha a preferência do Windows quando o usuário escolhe "Sistema".</summary>
public sealed partial class ThemeService : IDisposable
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const int DarkTitleBarAttribute = 20;
    private const int CaptionColorAttribute = 35;
    private const int CaptionTextAttribute = 36;

    private readonly List<WeakReference<Window>> _windows = [];
    private readonly ThemePalette? _palette;
    private AppTheme _theme = AppTheme.System;
    private ResourceDictionary? _current;

    /// <param name="palettes">Cores do aplicativo, quando ele tem as suas; vale a última registrada.</param>
    public ThemeService(IEnumerable<ThemePalette> palettes)
    {
        ArgumentNullException.ThrowIfNull(palettes);
        _palette = palettes.LastOrDefault();
        SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
    }

    /// <summary>Disparado depois que as cores mudam, para os controles que desenham por conta própria.</summary>
    public event EventHandler? Changed;

    public bool IsDark { get; private set; }

    public void Apply(AppTheme theme)
    {
        _theme = theme;
        var isDark = theme == AppTheme.Dark || (theme == AppTheme.System && IsSystemDark());
        if (_current is not null && isDark == IsDark)
        {
            return;
        }

        IsDark = isDark;
        var dictionaries = System.Windows.Application.Current.Resources.MergedDictionaries;
        var variant = isDark ? "Dark" : "Light";
        var next = Load($"/LabelStudio.Presentation;component/Resources/Theme.{variant}.xaml");
        if (_palette is not null)
        {
            // Entre dicionários reunidos vale o último: as cores do aplicativo substituem as do tema e o resto continua igual.
            var combined = new ResourceDictionary();
            combined.MergedDictionaries.Add(next);
            combined.MergedDictionaries.Add(Load($"{_palette.Source}.{variant}.xaml"));
            next = combined;
        }
        var index = _current is null ? FindInitialTheme(dictionaries) : dictionaries.IndexOf(_current);
        if (index >= 0)
        {
            dictionaries[index] = next;
        }
        else
        {
            dictionaries.Insert(0, next);
        }

        _current = next;
        foreach (var reference in _windows)
        {
            if (reference.TryGetTarget(out var window))
            {
                ApplyTitleBar(window);
            }
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Mantém a barra de título da janela na mesma cor da navegação.</summary>
    public void Register(Window window)
    {
        _windows.Add(new WeakReference<Window>(window));
        if (new WindowInteropHelper(window).Handle != 0)
        {
            ApplyTitleBar(window);
        }
        else
        {
            window.SourceInitialized += (_, _) => ApplyTitleBar(window);
        }
    }

    public void Dispose() => SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;

    private static int FindInitialTheme(Collection<ResourceDictionary> dictionaries)
    {
        for (var index = 0; index < dictionaries.Count; index++)
        {
            if (dictionaries[index].Source?.OriginalString.Contains("Theme.", StringComparison.Ordinal) == true)
            {
                return index;
            }
        }

        return -1;
    }

    private static ResourceDictionary Load(string source) => new() { Source = new Uri(source, UriKind.Relative) };

    private static bool IsSystemDark()
    {
        using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
        return key?.GetValue("AppsUseLightTheme") is 0;
    }

    private static void ApplyTitleBar(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == 0 || window.TryFindResource("Brush.Sidebar") is not SolidColorBrush sidebar)
        {
            return;
        }

        // A barra é sempre escura, como a navegação. Cores próprias existem a partir do Windows 11; antes disso a chamada
        // devolve erro e fica valendo a barra escura padrão.
        var isDark = 1;
        _ = DwmSetWindowAttribute(handle, DarkTitleBarAttribute, ref isDark, sizeof(int));
        var caption = ToColorRef(sidebar.Color);
        _ = DwmSetWindowAttribute(handle, CaptionColorAttribute, ref caption, sizeof(int));
        var text = ToColorRef(Colors.White);
        _ = DwmSetWindowAttribute(handle, CaptionTextAttribute, ref text, sizeof(int));
    }

    private static int ToColorRef(Color color) => color.R | (color.G << 8) | (color.B << 16);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);

    private void OnPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.General && _theme == AppTheme.System)
        {
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => Apply(AppTheme.System));
        }
    }
}
