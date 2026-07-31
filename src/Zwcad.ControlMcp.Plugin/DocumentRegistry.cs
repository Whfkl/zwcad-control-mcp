using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using ZwSoft.ZwCAD.ApplicationServices;
using CadApplication = ZwSoft.ZwCAD.ApplicationServices.Application;

namespace Zwcad.ControlMcp.Plugin;

internal sealed class DocumentRegistry
{
    private readonly Dictionary<Document, DocumentRecord> _records =
        new Dictionary<Document, DocumentRecord>(ReferenceComparer<Document>.Instance);

    public IReadOnlyList<DocumentSnapshot> List()
    {
        Reconcile();
        var active = CadApplication.DocumentManager.MdiActiveDocument;
        return _records.Values
            .Select(record => CreateSnapshot(record, ReferenceEquals(record.Document, active)))
            .OrderByDescending(item => item.IsActive)
            .ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public DocumentRecord? GetActive()
    {
        Reconcile();
        var active = CadApplication.DocumentManager.MdiActiveDocument;
        return active != null && _records.TryGetValue(active, out var record)
            ? record
            : null;
    }

    public DocumentRecord? Resolve(string? documentId)
    {
        Reconcile();
        if (string.IsNullOrWhiteSpace(documentId))
        {
            return GetActive();
        }

        return _records.Values.FirstOrDefault(record =>
            string.Equals(
                record.DocumentId,
                documentId,
                StringComparison.OrdinalIgnoreCase));
    }

    private void Reconcile()
    {
        var documents = CadApplication.DocumentManager
            .Cast<Document>()
            .ToArray();
        var live = new HashSet<Document>(
            documents,
            ReferenceComparer<Document>.Instance);

        foreach (var stale in _records.Keys.Where(item => !live.Contains(item)).ToArray())
        {
            _records.Remove(stale);
        }

        foreach (var document in documents)
        {
            if (!_records.ContainsKey(document))
            {
                var fingerprint = ReadFingerprint(document);
                var identity = fingerprint == Guid.Empty
                    ? Guid.NewGuid().ToString("N")
                    : fingerprint.ToString("N");
                _records.Add(
                    document,
                    new DocumentRecord(
                        "doc_" + identity,
                        fingerprint,
                        document));
            }
        }
    }

    private static DocumentSnapshot CreateSnapshot(
        DocumentRecord record,
        bool isActive)
    {
        var filename = record.Document.Database.Filename;
        return new DocumentSnapshot
        {
            DocumentId = record.DocumentId,
            Name = record.Document.Name,
            Path = string.IsNullOrWhiteSpace(filename)
                ? null
                : Path.GetFullPath(filename),
            Fingerprint = record.Fingerprint == Guid.Empty
                ? null
                : record.Fingerprint.ToString("D"),
            IsActive = isActive,
            IsSaved = !string.IsNullOrWhiteSpace(filename)
        };
    }

    private static Guid ReadFingerprint(Document document)
    {
        try
        {
            var value = Convert.ToString(
                document.Database.FingerprintGuid,
                System.Globalization.CultureInfo.InvariantCulture);
            return Guid.TryParse(value, out var fingerprint)
                ? fingerprint
                : Guid.Empty;
        }
        catch
        {
            return Guid.Empty;
        }
    }
}

internal sealed class DocumentRecord
{
    public DocumentRecord(
        string documentId,
        Guid fingerprint,
        Document document)
    {
        DocumentId = documentId;
        Fingerprint = fingerprint;
        Document = document;
    }

    public string DocumentId { get; }

    public Guid Fingerprint { get; }

    public Document Document { get; }
}

[DataContract]
internal sealed class DocumentListSnapshot
{
    [DataMember(Name = "kind", Order = 1)]
    public string Kind { get; set; } = "document_list";

    [DataMember(Name = "documents", Order = 2)]
    public List<DocumentSnapshot> Documents { get; set; } =
        new List<DocumentSnapshot>();
}

[DataContract]
internal sealed class DocumentSnapshot
{
    [DataMember(Name = "document_id", Order = 1)]
    public string DocumentId { get; set; } = string.Empty;

    [DataMember(Name = "name", Order = 2)]
    public string Name { get; set; } = string.Empty;

    [DataMember(Name = "path", Order = 3, EmitDefaultValue = false)]
    public string? Path { get; set; }

    [DataMember(Name = "fingerprint", Order = 4, EmitDefaultValue = false)]
    public string? Fingerprint { get; set; }

    [DataMember(Name = "is_active", Order = 5)]
    public bool IsActive { get; set; }

    [DataMember(Name = "is_saved", Order = 6)]
    public bool IsSaved { get; set; }
}

internal sealed class ReferenceComparer<T> : IEqualityComparer<T>
    where T : class
{
    public static ReferenceComparer<T> Instance { get; } =
        new ReferenceComparer<T>();

    public bool Equals(T? x, T? y) => ReferenceEquals(x, y);

    public int GetHashCode(T obj) => RuntimeHelpers.GetHashCode(obj);
}
