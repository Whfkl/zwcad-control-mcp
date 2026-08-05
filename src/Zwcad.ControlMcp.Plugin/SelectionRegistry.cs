using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using ZwSoft.ZwCAD.DatabaseServices;

namespace Zwcad.ControlMcp.Plugin;

internal sealed class SelectionRegistry
{
    private readonly Dictionary<string, SelectionRecord> _records =
        new Dictionary<string, SelectionRecord>(StringComparer.OrdinalIgnoreCase);
    private readonly string _directory;

    public SelectionRegistry(string dataDirectory)
    {
        _directory = Path.Combine(dataDirectory, "selections");
        Directory.CreateDirectory(_directory);
        Load();
    }

    public SelectionRecord CreateOrUpdate(
        DocumentRecord document,
        IEnumerable<string> handles,
        string? label,
        string? existingSelectionId)
    {
        SelectionRecord record;
        if (!string.IsNullOrWhiteSpace(existingSelectionId) &&
            _records.TryGetValue(existingSelectionId!, out var existing))
        {
            EnsureDocument(existing, document);
            record = existing;
            record.Revision++;
        }
        else
        {
            record = new SelectionRecord
            {
                SelectionId = "sel_" + Guid.NewGuid().ToString("N"),
                DocumentId = document.DocumentId,
                DocumentFingerprint = FingerprintText(document),
                CreatedAtUtc = DateTime.UtcNow,
                Revision = 1
            };
            _records.Add(record.SelectionId, record);
        }

        record.DocumentId = document.DocumentId;
        record.DocumentFingerprint = FingerprintText(document);
        record.Label = string.IsNullOrWhiteSpace(label) ? record.Label : label;
        record.Handles = handles
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        record.UpdatedAtUtc = DateTime.UtcNow;
        Save(record);
        return record;
    }

    public SelectionResolution Resolve(
        string selectionId,
        DocumentRecord document)
    {
        if (!_records.TryGetValue(selectionId, out var record))
        {
            throw new InvalidOperationException(
                $"Selection context '{selectionId}' was not found.");
        }

        EnsureDocument(record, document);
        var objectIds = new List<ObjectId>();
        var missing = new List<string>();
        foreach (var handleText in record.Handles)
        {
            try
            {
                var value = long.Parse(
                    handleText,
                    NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture);
                var objectId = document.Document.Database.GetObjectId(
                    false,
                    new Handle(value),
                    0);
                if (objectId.IsNull || objectId.IsErased)
                {
                    missing.Add(handleText);
                }
                else
                {
                    objectIds.Add(objectId);
                }
            }
            catch
            {
                missing.Add(handleText);
            }
        }

        return new SelectionResolution(record, objectIds, missing);
    }

    public SelectionReadView Read(string selectionId)
    {
        if (!_records.TryGetValue(selectionId, out var record))
        {
            throw new InvalidOperationException(
                $"Selection snapshot '{selectionId}' was not found.");
        }

        return new SelectionReadView
        {
            SelectionRef = record.SelectionId,
            DocumentId = record.DocumentId,
            DocumentFingerprint = record.DocumentFingerprint,
            Label = record.Label,
            Revision = record.Revision,
            Handles = record.Handles.ToList(),
            CreatedAtUtc = record.CreatedAtUtc,
            UpdatedAtUtc = record.UpdatedAtUtc,
            Snapshot = record.Snapshot
        };
    }

    public void SaveSnapshot(string selectionId, SelectionSnapshot snapshot)
    {
        if (!_records.TryGetValue(selectionId, out var record))
        {
            throw new InvalidOperationException(
                $"Selection snapshot '{selectionId}' was not found.");
        }

        record.Snapshot = snapshot;
        Save(record);
    }

    public string GetSnapshotPath(string selectionId) =>
        Path.Combine(_directory, selectionId + ".json");

    public SelectionContextListSnapshot List(
        IReadOnlyList<DocumentSnapshot> documents,
        string? documentId)
    {
        var liveDocumentIds = new HashSet<string>(
            documents.Select(item => item.DocumentId),
            StringComparer.OrdinalIgnoreCase);
        var items = _records.Values
            .Where(record =>
                (string.IsNullOrWhiteSpace(documentId) ||
                 string.Equals(
                     record.DocumentId,
                     documentId,
                     StringComparison.OrdinalIgnoreCase)) &&
                liveDocumentIds.Contains(record.DocumentId))
            .OrderByDescending(record => record.UpdatedAtUtc)
            .Select(record => new SelectionContextSummary
            {
                SelectionId = record.SelectionId,
                DocumentId = record.DocumentId,
                Label = record.Label,
                Revision = record.Revision,
                EntityCount = record.Handles.Count,
                UpdatedAtUtc = record.UpdatedAtUtc
            })
            .ToList();
        return new SelectionContextListSnapshot
        {
            Selections = items
        };
    }

    private void Load()
    {
        foreach (var path in Directory.EnumerateFiles(_directory, "sel_*.json"))
        {
            try
            {
                var record = WireJson.Deserialize<SelectionRecord>(
                    File.ReadAllText(path));
                if (!string.IsNullOrWhiteSpace(record.SelectionId))
                {
                    _records[record.SelectionId] = record;
                }
            }
            catch (Exception exception)
            {
                PluginLog.Write(
                    $"Ignoring invalid selection context '{path}': {exception.Message}");
            }
        }
    }

    private void Save(SelectionRecord record)
    {
        var path = GetSnapshotPath(record.SelectionId);
        File.WriteAllText(path, WireJson.Serialize(record));
    }

    private static void EnsureDocument(
        SelectionRecord record,
        DocumentRecord document)
    {
        var fingerprint = FingerprintText(document);
        var sameFingerprint =
            !string.IsNullOrWhiteSpace(record.DocumentFingerprint) &&
            !string.IsNullOrWhiteSpace(fingerprint) &&
            string.Equals(
                record.DocumentFingerprint,
                fingerprint,
                StringComparison.OrdinalIgnoreCase);
        var sameSession = string.Equals(
            record.DocumentId,
            document.DocumentId,
            StringComparison.OrdinalIgnoreCase);
        if (!sameFingerprint && !sameSession)
        {
            throw new InvalidOperationException(
                $"Selection '{record.SelectionId}' belongs to another drawing.");
        }
    }

    private static string? FingerprintText(DocumentRecord document) =>
        document.Fingerprint == Guid.Empty
            ? null
            : document.Fingerprint.ToString("D");
}

internal sealed class SelectionResolution
{
    public SelectionResolution(
        SelectionRecord record,
        IReadOnlyList<ObjectId> objectIds,
        IReadOnlyList<string> missingHandles)
    {
        Record = record;
        ObjectIds = objectIds;
        MissingHandles = missingHandles;
    }

    public SelectionRecord Record { get; }

    public IReadOnlyList<ObjectId> ObjectIds { get; }

    public IReadOnlyList<string> MissingHandles { get; }
}

[DataContract]
internal sealed class SelectionRecord
{
    [DataMember(Name = "selection_id", Order = 1)]
    public string SelectionId { get; set; } = string.Empty;

    [DataMember(Name = "document_id", Order = 2)]
    public string DocumentId { get; set; } = string.Empty;

    [DataMember(Name = "document_fingerprint", Order = 3, EmitDefaultValue = false)]
    public string? DocumentFingerprint { get; set; }

    [DataMember(Name = "label", Order = 4, EmitDefaultValue = false)]
    public string? Label { get; set; }

    [DataMember(Name = "revision", Order = 5)]
    public int Revision { get; set; }

    [DataMember(Name = "handles", Order = 6)]
    public List<string> Handles { get; set; } = new List<string>();

    [DataMember(Name = "created_at_utc", Order = 7)]
    public DateTime CreatedAtUtc { get; set; }

    [DataMember(Name = "updated_at_utc", Order = 8)]
    public DateTime UpdatedAtUtc { get; set; }

    [DataMember(Name = "snapshot", Order = 9, EmitDefaultValue = false)]
    public SelectionSnapshot? Snapshot { get; set; }
}

[DataContract]
internal sealed class SelectionReadView
{
    [DataMember(Name = "selection_id", Order = 1)]
    public string SelectionRef { get; set; } = string.Empty;

    [DataMember(Name = "document_id", Order = 2)]
    public string DocumentId { get; set; } = string.Empty;

    [DataMember(Name = "document_fingerprint", Order = 3, EmitDefaultValue = false)]
    public string? DocumentFingerprint { get; set; }

    [DataMember(Name = "label", Order = 4, EmitDefaultValue = false)]
    public string? Label { get; set; }

    [DataMember(Name = "revision", Order = 5)]
    public int Revision { get; set; }

    [DataMember(Name = "handles", Order = 6)]
    public List<string> Handles { get; set; } = new List<string>();

    [DataMember(Name = "created_at_utc", Order = 7)]
    public DateTime CreatedAtUtc { get; set; }

    [DataMember(Name = "updated_at_utc", Order = 8)]
    public DateTime UpdatedAtUtc { get; set; }

    [DataMember(Name = "snapshot", Order = 9, EmitDefaultValue = false)]
    public SelectionSnapshot? Snapshot { get; set; }
}

[DataContract]
internal sealed class SelectionContextListSnapshot
{
    [DataMember(Name = "kind", Order = 1)]
    public string Kind { get; set; } = "selection_context_list";

    [DataMember(Name = "selections", Order = 2)]
    public List<SelectionContextSummary> Selections { get; set; } =
        new List<SelectionContextSummary>();
}

[DataContract]
internal sealed class SelectionContextSummary
{
    [DataMember(Name = "selection_id", Order = 1)]
    public string SelectionId { get; set; } = string.Empty;

    [DataMember(Name = "document_id", Order = 2)]
    public string DocumentId { get; set; } = string.Empty;

    [DataMember(Name = "label", Order = 3, EmitDefaultValue = false)]
    public string? Label { get; set; }

    [DataMember(Name = "revision", Order = 4)]
    public int Revision { get; set; }

    [DataMember(Name = "entity_count", Order = 5)]
    public int EntityCount { get; set; }

    [DataMember(Name = "updated_at_utc", Order = 6)]
    public DateTime UpdatedAtUtc { get; set; }
}
