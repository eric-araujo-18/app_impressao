using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.Editing;

/// <summary>Ajustes de impressão guardados no modelo de etiqueta; nulo usa a configuração da impressora.</summary>
public sealed record PrintPreferences(int? SpeedIps = null, int? Darkness = null)
{
    public static PrintPreferences Default { get; } = new();
}

/// <summary>
/// Etiqueta em edição. Toda alteração passa por aqui: os elementos são mantidos dentro dos limites físicos e cada etapa
/// pode ser desfeita. Os documentos publicados nunca são modificados, portanto podem ser lidos em outra linha de execução.
/// </summary>
public sealed partial class LabelEditingSession(TimeProvider clock)
{
    private sealed record State(LabelDocument Document, PrintPreferences Preferences);

    private readonly EditHistory<State> _history = new(clock);
    private State _state = new(new LabelDocument(), PrintPreferences.Default);
    private State? _saved;
    private string _name = string.Empty;

    /// <summary>Disparado depois de qualquer mudança no documento, na seleção ou nas preferências.</summary>
    public event EventHandler? Changed;

    public LabelDocument Document { get; private set; } = new();

    public PrintPreferences Preferences => _state.Preferences;

    /// <summary>Modelo salvo do qual a etiqueta partiu, quando houver.</summary>
    public int? TemplateId { get; private set; }

    /// <summary>
    /// Verdadeiro quando o desenho tem alterações ainda não gravadas em um modelo. Os dados dos produtos não contam, porque
    /// não fazem parte do modelo.
    /// </summary>
    public bool HasUnsavedChanges
    {
        get
        {
            if (_saved is null)
            {
                return true;
            }

            var (current, saved) = (_state.Document, _saved.Document);
            return !ReferenceEquals(current.Elements, saved.Elements)
                || current.LabelSize != saved.LabelSize
                || current.Margins != saved.Margins
                || current.Orientation != saved.Orientation
                || current.Composition != saved.Composition
                || _state.Preferences != _saved.Preferences;
        }
    }

    public bool CanUndo => _history.CanUndo;

    public bool CanRedo => _history.CanRedo;

    /// <summary>Começa a editar outro documento e descarta o histórico de alterações.</summary>
    /// <param name="document">Documento inicial.</param>
    /// <param name="templateId">Modelo de origem.</param>
    /// <param name="preferences">Ajustes de impressão do modelo.</param>
    /// <param name="isSaved">Falso quando o documento contém alterações que o modelo ainda não tem, como em um rascunho.</param>
    public void Load(LabelDocument document, int? templateId = null, PrintPreferences? preferences = null, bool isSaved = true)
    {
        ArgumentNullException.ThrowIfNull(document);
        _history.Clear();
        _name = document.Name;
        _state = new State(document.DeepClone(), preferences ?? PrintPreferences.Default);
        _saved = isSaved ? _state : null;
        TemplateId = templateId;
        SelectedIds = [];
        ActiveContentIndex = 0;
        Publish();
    }

    /// <summary>Registra que o estado atual foi gravado como modelo.</summary>
    public void MarkSaved(int templateId, string name)
    {
        TemplateId = templateId;
        _name = name;
        _saved = _state;
        Publish();
    }

    /// <summary>Desfaz o vínculo com um modelo excluído; a etiqueta em edição permanece.</summary>
    public void DetachTemplate()
    {
        TemplateId = null;
        _name = string.Empty;
        _saved = null;
        Publish();
    }

    /// <summary>Acompanha a troca de nome do modelo feita em outra tela.</summary>
    public void RenameTemplate(string name)
    {
        _name = name;
        Publish();
    }

    /// <summary>Copia aparência e ajustes de impressão para um modelo.</summary>
    public void CopyTo(LabelTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        template.ApplyDocument(Document);
        template.PreferredSpeedIps = Preferences.SpeedIps;
        template.PreferredDarkness = Preferences.Darkness;
    }

    public void Undo() => Restore(_history.Undo(_state));

    public void Redo() => Restore(_history.Redo(_state));

    /// <summary>Agrupa em uma única etapa tudo que acontecer até <see cref="EndGesture"/>.</summary>
    public void BeginGesture() => _history.BeginGesture();

    public void EndGesture() => _history.EndGesture();

    /// <summary>Encerra o gesto e volta ao estado de antes dele.</summary>
    public void CancelGesture() => Restore(_history.CancelGesture());

    public void SetPreferences(PrintPreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        if (preferences != _state.Preferences)
        {
            Commit(_state with { Preferences = preferences }, mergeKey: "preferences");
        }
    }

    private void Commit(LabelDocument document, string? mergeKey = null) =>
        Commit(_state with { Document = document }, mergeKey);

    private void Commit(State next, string? mergeKey)
    {
        _history.Record(_state, mergeKey);
        _state = next;
        Publish();
    }

    private void Restore(State? state)
    {
        if (state is not null)
        {
            _state = state;
            Publish();
        }
    }

    private void Publish()
    {
        Document = _state.Document with { Name = _name };
        var visible = Document.Elements.Where(element => element.IsVisible).Select(element => element.Id).ToHashSet();
        if (SelectedIds.Any(id => !visible.Contains(id)))
        {
            SelectedIds = [.. SelectedIds.Where(visible.Contains)];
        }

        ActiveContentIndex = Document.Composition.ContentMode == ContentMode.Repeat
            ? 0
            : Math.Clamp(ActiveContentIndex, 0, Math.Max(0, Document.Contents.Count - 1));
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
