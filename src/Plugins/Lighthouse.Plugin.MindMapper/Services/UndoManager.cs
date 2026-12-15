using System.Text.Json;
using MindMapper.Models;

namespace MindMapper.Services;

public sealed record UndoSnapshot(MindMapDocument Document, string? SelectedNodeId);

public sealed class UndoManager
{
    private const int MaxHistory = 100;
    private readonly List<string> _undoStack = new();
    private readonly List<string> _redoStack = new();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false
    };

    public bool CanUndo => _undoStack.Count > 0;
    public bool CanRedo => _redoStack.Count > 0;

    public void Clear()
    {
        _undoStack.Clear();
        _redoStack.Clear();
    }

    public void RecordSnapshot(MindMapDocument doc, string? selectedNodeId)
    {
        var json = Serialize(doc, selectedNodeId);
        _undoStack.Add(json);
        if (_undoStack.Count > MaxHistory)
        {
            _undoStack.RemoveAt(0);
        }
        _redoStack.Clear();
    }

    public UndoSnapshot? Undo(MindMapDocument currentDoc, string? currentSelectedId)
    {
        if (_undoStack.Count == 0) return null;

        _redoStack.Add(Serialize(currentDoc, currentSelectedId));
        var prevJson = _undoStack[^1];
        _undoStack.RemoveAt(_undoStack.Count - 1);
        return Deserialize(prevJson);
    }

    public UndoSnapshot? Redo(MindMapDocument currentDoc, string? currentSelectedId)
    {
        if (_redoStack.Count == 0) return null;

        _undoStack.Add(Serialize(currentDoc, currentSelectedId));
        var nextJson = _redoStack[^1];
        _redoStack.RemoveAt(_redoStack.Count - 1);
        return Deserialize(nextJson);
    }

    private static string Serialize(MindMapDocument doc, string? selectedId) =>
        JsonSerializer.Serialize(new UndoSnapshot(doc, selectedId), JsonOptions);

    private static UndoSnapshot Deserialize(string json) =>
        JsonSerializer.Deserialize<UndoSnapshot>(json, JsonOptions)
        ?? throw new InvalidOperationException("Failed to deserialize undo snapshot.");
}
