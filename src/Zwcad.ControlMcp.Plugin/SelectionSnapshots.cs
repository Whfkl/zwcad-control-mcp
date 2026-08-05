using System.Collections.Generic;
using System.Runtime.Serialization;

namespace Zwcad.ControlMcp.Plugin;

[DataContract]
internal sealed class SelectionSnapshot
{
    [DataMember(Name = "kind", Order = 1)]
    public string Kind { get; set; } = "selection_context";

    [DataMember(Name = "selection_mode", Order = 2)]
    public string SelectionMode { get; set; } = string.Empty;

    [DataMember(Name = "entity_count", Order = 3)]
    public int EntityCount { get; set; }

    [DataMember(Name = "returned_entity_count", Order = 4)]
    public int ReturnedEntityCount { get; set; }

    [DataMember(Name = "truncated", Order = 5)]
    public bool Truncated { get; set; }

    [DataMember(Name = "drawing_units", Order = 6, EmitDefaultValue = false)]
    public string? DrawingUnits { get; set; }

    [DataMember(Name = "bounds_wcs", Order = 7, EmitDefaultValue = false)]
    public BoundsSnapshot? BoundsWcs { get; set; }

    [DataMember(Name = "entities", Order = 8)]
    public List<EntitySnapshot> Entities { get; set; } = new List<EntitySnapshot>();

    [DataMember(Name = "pdf_generated", Order = 9)]
    public bool PdfGenerated { get; set; }

    [DataMember(Name = "pdf_path", Order = 10, EmitDefaultValue = false)]
    public string? PdfPath { get; set; }

    [DataMember(Name = "pdf_bytes", Order = 11)]
    public int PdfBytes { get; set; }

    [DataMember(Name = "selection_id", Order = 12)]
    public string SelectionId { get; set; } = string.Empty;

    [DataMember(Name = "selection_path", Order = 13, EmitDefaultValue = false)]
    public string? SelectionPath { get; set; }

    [DataMember(Name = "document_id", Order = 14)]
    public string DocumentId { get; set; } = string.Empty;

    [DataMember(Name = "revision", Order = 15)]
    public int Revision { get; set; }

    [DataMember(Name = "label", Order = 16, EmitDefaultValue = false)]
    public string? Label { get; set; }

    [DataMember(Name = "missing_handles", Order = 17)]
    public List<string> MissingHandles { get; set; } = new List<string>();

    [DataMember(Name = "pdf_device", Order = 18, EmitDefaultValue = false)]
    public string? PdfDevice { get; set; }

    [DataMember(Name = "pdf_media", Order = 19, EmitDefaultValue = false)]
    public string? PdfMedia { get; set; }

    [DataMember(Name = "pdf_window_dcs", Order = 20, EmitDefaultValue = false)]
    public double[]? PdfWindowDcs { get; set; }

    [DataMember(Name = "live_entity_count", Order = 21)]
    public int LiveEntityCount { get; set; }

    [DataMember(Name = "omitted_entity_count", Order = 22)]
    public int OmittedEntityCount { get; set; }

    [DataMember(Name = "max_entities", Order = 23)]
    public int MaxEntities { get; set; }

    [DataMember(Name = "entity_counts_by_type", Order = 24)]
    public Dictionary<string, int> EntityCountsByType { get; set; } =
        new Dictionary<string, int>();

    [DataMember(Name = "entity_counts_by_layer", Order = 25)]
    public Dictionary<string, int> EntityCountsByLayer { get; set; } =
        new Dictionary<string, int>();
}

[DataContract]
internal sealed class EntitySnapshot
{
    [DataMember(Name = "handle", Order = 1)]
    public string Handle { get; set; } = string.Empty;

    [DataMember(Name = "type", Order = 2)]
    public string Type { get; set; } = string.Empty;

    [DataMember(Name = "layer", Order = 3)]
    public string Layer { get; set; } = string.Empty;

    [DataMember(Name = "color_index", Order = 4)]
    public int ColorIndex { get; set; }

    [DataMember(Name = "linetype", Order = 5)]
    public string Linetype { get; set; } = string.Empty;

    [DataMember(Name = "visible", Order = 6)]
    public bool Visible { get; set; }

    [DataMember(Name = "bounds_wcs", Order = 7, EmitDefaultValue = false)]
    public BoundsSnapshot? BoundsWcs { get; set; }

    [DataMember(Name = "properties", Order = 8)]
    public Dictionary<string, string> Properties { get; set; } =
        new Dictionary<string, string>();

    [DataMember(Name = "vertices", Order = 9)]
    public List<double[]> Vertices { get; set; } = new List<double[]>();
}

[DataContract]
internal sealed class CaptureSnapshot
{
    [DataMember(Name = "kind", Order = 1)]
    public string Kind { get; set; } = "capture";

    [DataMember(Name = "selection_id", Order = 2, EmitDefaultValue = false)]
    public string? SelectionId { get; set; }

    [DataMember(Name = "document_id", Order = 3)]
    public string DocumentId { get; set; } = string.Empty;

    [DataMember(Name = "source", Order = 4)]
    public string Source { get; set; } = string.Empty;
}

[DataContract]
internal sealed class BoundsSnapshot
{
    [DataMember(Name = "min", Order = 1)]
    public double[] Min { get; set; } = new double[3];

    [DataMember(Name = "max", Order = 2)]
    public double[] Max { get; set; } = new double[3];
}
