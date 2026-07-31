using System;
using System.Collections.Generic;
using System.Threading;
using ZwSoft.ZwCAD.ApplicationServices;
using ZwSoft.ZwCAD.DatabaseServices;
using ZwSoft.ZwCAD.EditorInput;

namespace Zwcad.ControlMcp.Plugin;

public interface IZwcadScript
{
    object? Execute(ZwcadScriptContext Cad);
}

public sealed class ZwcadScriptContext
{
    private readonly List<string> _output;

    internal ZwcadScriptContext(
        Document document,
        CancellationToken cancellationToken,
        List<string> output,
        ZwcadSelectionContext selection)
    {
        Document = document;
        CancellationToken = cancellationToken;
        _output = output;
        Selection = selection;
    }

    public Document Document { get; }

    public Database Database => Document.Database;

    public Editor Editor => Document.Editor;

    public CancellationToken CancellationToken { get; }

    public ZwcadSelectionContext Selection { get; }

    public void WriteLine(object? value)
    {
        var text = value?.ToString() ?? "null";
        _output.Add(text);
        Editor.WriteMessage("\n[MCP] " + text);
    }

    public void ThrowIfCancellationRequested() =>
        CancellationToken.ThrowIfCancellationRequested();
}

public sealed class ZwcadSelectionContext
{
    internal ZwcadSelectionContext(
        string? selectionId,
        IReadOnlyList<ObjectId> objectIds,
        IReadOnlyList<string> missingHandles)
    {
        SelectionId = selectionId;
        ObjectIds = objectIds;
        MissingHandles = missingHandles;
    }

    public string? SelectionId { get; }

    public IReadOnlyList<ObjectId> ObjectIds { get; }

    public IReadOnlyList<string> MissingHandles { get; }

    public int Count => ObjectIds.Count;
}
