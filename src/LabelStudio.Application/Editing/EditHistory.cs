namespace LabelStudio.Application.Editing;

/// <summary>
/// Pilhas de desfazer e refazer. Alterações seguidas com a mesma chave (digitar em um campo, por exemplo) e tudo que ocorre
/// durante um gesto do mouse contam como uma única etapa.
/// </summary>
internal sealed class EditHistory<T>(TimeProvider clock)
    where T : class
{
    private const int Limit = 200;
    private static readonly TimeSpan MergeWindow = TimeSpan.FromSeconds(1.5);

    private readonly LinkedList<T> _undo = new();
    private readonly Stack<T> _redo = new();
    private string? _lastKey;
    private DateTimeOffset _lastChange;
    private bool _isGestureActive;
    private bool _isGestureRecorded;

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    /// <summary>Guarda o estado anterior a uma alteração.</summary>
    public void Record(T previous, string? mergeKey)
    {
        _redo.Clear();
        if (_isGestureActive)
        {
            if (!_isGestureRecorded)
            {
                Push(previous);
                _isGestureRecorded = true;
            }

            return;
        }

        var now = clock.GetUtcNow();
        var merges = mergeKey is not null && mergeKey == _lastKey && CanUndo && now - _lastChange < MergeWindow;
        if (!merges)
        {
            Push(previous);
        }

        _lastKey = mergeKey;
        _lastChange = now;
    }

    public void BeginGesture()
    {
        _isGestureActive = true;
        _isGestureRecorded = false;
        _lastKey = null;
    }

    public void EndGesture() => _isGestureActive = false;

    /// <summary>Encerra o gesto e devolve o estado de antes dele, ou nulo quando nada mudou.</summary>
    public T? CancelGesture()
    {
        var hadChange = _isGestureActive && _isGestureRecorded;
        _isGestureActive = false;
        return hadChange ? Pop() : null;
    }

    public T? Undo(T current)
    {
        if (_isGestureActive || !CanUndo)
        {
            return null;
        }

        _redo.Push(current);
        _lastKey = null;
        return Pop();
    }

    public T? Redo(T current)
    {
        if (_isGestureActive || !CanRedo)
        {
            return null;
        }

        Push(current);
        _lastKey = null;
        return _redo.Pop();
    }

    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
        _lastKey = null;
        _isGestureActive = false;
    }

    private void Push(T state)
    {
        _undo.AddLast(state);
        if (_undo.Count > Limit)
        {
            _undo.RemoveFirst();
        }
    }

    private T Pop()
    {
        var state = _undo.Last!.Value;
        _undo.RemoveLast();
        return state;
    }
}
