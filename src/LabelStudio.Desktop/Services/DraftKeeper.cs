using System.Windows.Threading;
using LabelStudio.Application.Editing;
using LabelStudio.Application.Interfaces.Storage;
using LabelStudio.Application.Services;

namespace LabelStudio.Desktop.Services;

/// <summary>Grava a etiqueta em edição pouco depois de cada alteração, para reabri-la na próxima vez.</summary>
public sealed class DraftKeeper
{
    private static readonly TimeSpan SaveDelay = TimeSpan.FromSeconds(1);

    private readonly LabelEditingSession _session;
    private readonly IDraftStore _store;
    private readonly ISettingsService _settings;
    private readonly EditorLoader _loader;
    private readonly DispatcherTimer _timer;
    private bool _isDirty;
    private bool _isTracking;

    public DraftKeeper(LabelEditingSession session, IDraftStore store, ISettingsService settings, EditorLoader loader)
    {
        _session = session;
        _store = store;
        _settings = settings;
        _loader = loader;
        _timer = new DispatcherTimer { Interval = SaveDelay };
        _timer.Tick += async (_, _) =>
        {
            _timer.Stop();
            await SaveAsync();
        };
        _session.Changed += OnSessionChanged;
    }

    /// <summary>Verdadeiro quando a etiqueta aberta veio da sessão anterior.</summary>
    public bool WasRestored { get; private set; }

    /// <summary>Reabre a última etiqueta ou, se não houver, começa uma nova.</summary>
    public async Task LoadAsync()
    {
        var draft = _settings.Current.RestoreDraft ? await _store.LoadAsync() : null;
        if (draft is not null)
        {
            _session.Load(draft.Document, draft.TemplateId, draft.Preferences, isSaved: !draft.HasUnsavedChanges);
            WasRestored = true;
        }
        else
        {
            _session.Load(_loader.CreateNewLabel());
        }

        _isTracking = true;
    }

    /// <summary>Grava o que ainda estiver pendente. Chamado ao fechar o aplicativo.</summary>
    public async Task SaveAsync()
    {
        if (!_isDirty)
        {
            return;
        }

        _isDirty = false;
        if (_settings.Current.RestoreDraft)
        {
            var draft = new LabelDraft(_session.Document, _session.TemplateId, _session.Preferences, _session.HasUnsavedChanges);
            await _store.SaveAsync(draft).ConfigureAwait(false);
        }
        else
        {
            await _store.ClearAsync().ConfigureAwait(false);
        }
    }

    private void OnSessionChanged(object? sender, EventArgs e)
    {
        if (_isTracking)
        {
            _isDirty = true;
            _timer.Stop();
            _timer.Start();
        }
    }
}
