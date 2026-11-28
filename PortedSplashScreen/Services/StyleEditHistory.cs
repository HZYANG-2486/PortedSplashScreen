namespace PortedSplashScreen.Services;

/// <summary>
/// 设计器的快照式撤销/重做历史。保存的是“改动前”的样式 JSON，
/// 不依赖 Avalonia，便于单元测试。
/// </summary>
public sealed class StyleEditHistory
{
    /// <summary>最多保留的历史步数。</summary>
    public const int MaxSteps = 100;

    private readonly List<string> _undo = [];
    private readonly List<string> _redo = [];

    public int UndoCount => _undo.Count;

    public int RedoCount => _redo.Count;

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    /// <summary>记录一份改动前的快照；与上一步相同或为空时忽略，并清空重做历史。</summary>
    public void Push(string snapshot)
    {
        if (string.IsNullOrEmpty(snapshot))
        {
            return;
        }

        if (_undo.Count > 0 && _undo[^1] == snapshot)
        {
            return;
        }

        _undo.Add(snapshot);
        if (_undo.Count > MaxSteps)
        {
            _undo.RemoveAt(0);
        }

        _redo.Clear();
    }

    /// <summary>撤销：把当前状态放入重做栈，并返回应恢复的快照。</summary>
    public bool TryUndo(string current, out string snapshot)
    {
        snapshot = "";
        if (_undo.Count == 0)
        {
            return false;
        }

        _redo.Add(current);
        if (_redo.Count > MaxSteps)
        {
            _redo.RemoveAt(0);
        }

        snapshot = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        return true;
    }

    /// <summary>重做：把当前状态放回撤销栈，并返回应恢复的快照。</summary>
    public bool TryRedo(string current, out string snapshot)
    {
        snapshot = "";
        if (_redo.Count == 0)
        {
            return false;
        }

        _undo.Add(current);
        if (_undo.Count > MaxSteps)
        {
            _undo.RemoveAt(0);
        }

        snapshot = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        return true;
    }
}
