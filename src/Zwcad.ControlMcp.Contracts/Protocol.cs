using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace Zwcad.ControlMcp.Contracts;

public static class ControlProtocol
{
    public const int Version = 4;
    public const string PipeNamePrefix = "zwcad-control-mcp-v4";
    public const int MaxMessageBytes = 64 * 1024 * 1024;

    public static string GetPipeName(int processId) =>
        $"{PipeNamePrefix}-{processId}";

    public static string GetInstanceRegistryDirectory() =>
        System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ZwcadControlMcp",
            "instances");
}

[DataContract]
public sealed class CadRequest
{
    [DataMember(Name = "protocol_version", Order = 1)]
    public int ProtocolVersion { get; set; } = ControlProtocol.Version;

    [DataMember(Name = "request_id", Order = 2)]
    public string RequestId { get; set; } = Guid.NewGuid().ToString("N");

    [DataMember(Name = "operation", Order = 3)]
    public string Operation { get; set; } = string.Empty;

    [DataMember(Name = "code", Order = 4, EmitDefaultValue = false)]
    public string? Code { get; set; }

    [DataMember(Name = "assembly_base64", Order = 5, EmitDefaultValue = false)]
    public string? AssemblyBase64 { get; set; }

    [DataMember(Name = "symbols_base64", Order = 6, EmitDefaultValue = false)]
    public string? SymbolsBase64 { get; set; }

    [DataMember(Name = "prompt", Order = 7, EmitDefaultValue = false)]
    public string? Prompt { get; set; }

    [DataMember(Name = "selection_mode", Order = 8, EmitDefaultValue = false)]
    public string? SelectionMode { get; set; }

    [DataMember(Name = "include_pdf", Order = 9)]
    public bool IncludePdf { get; set; }

    [DataMember(Name = "include_geometry", Order = 10)]
    public bool IncludeGeometry { get; set; } = true;

    [DataMember(Name = "include_properties", Order = 11)]
    public bool IncludeProperties { get; set; } = true;

    [DataMember(Name = "max_entities", Order = 12)]
    public int MaxEntities { get; set; } = 500;

    [DataMember(Name = "interaction_timeout_ms", Order = 13)]
    public int InteractionTimeoutMs { get; set; } = 600000;

    [DataMember(Name = "instance_id", Order = 14, EmitDefaultValue = false)]
    public string? InstanceId { get; set; }

    [DataMember(Name = "document_id", Order = 15, EmitDefaultValue = false)]
    public string? DocumentId { get; set; }

    [DataMember(Name = "selection_id", Order = 16, EmitDefaultValue = false)]
    public string? SelectionId { get; set; }

    [DataMember(Name = "selection_label", Order = 17, EmitDefaultValue = false)]
    public string? SelectionLabel { get; set; }

    [DataMember(Name = "include_png", Order = 18)]
    public bool IncludePng { get; set; }
}

[DataContract]
public sealed class CadResponse
{
    [DataMember(Name = "protocol_version", Order = 1)]
    public int ProtocolVersion { get; set; } = ControlProtocol.Version;

    [DataMember(Name = "request_id", Order = 2)]
    public string RequestId { get; set; } = string.Empty;

    [DataMember(Name = "status", Order = 3)]
    public string Status { get; set; } = "failed";

    [DataMember(Name = "message", Order = 4, EmitDefaultValue = false)]
    public string? Message { get; set; }

    [DataMember(Name = "result_json", Order = 5, EmitDefaultValue = false)]
    public string? ResultJson { get; set; }

    [DataMember(Name = "file_path", Order = 6, EmitDefaultValue = false)]
    public string? FilePath { get; set; }

    [DataMember(Name = "file_mime_type", Order = 7, EmitDefaultValue = false)]
    public string? FileMimeType { get; set; }

    [DataMember(Name = "file_name", Order = 8, EmitDefaultValue = false)]
    public string? FileName { get; set; }

    [DataMember(Name = "output", Order = 9, EmitDefaultValue = false)]
    public List<string>? Output { get; set; }

    [DataMember(Name = "elapsed_ms", Order = 10)]
    public long ElapsedMilliseconds { get; set; }

    [DataMember(Name = "cad_version", Order = 11, EmitDefaultValue = false)]
    public string? CadVersion { get; set; }

    [DataMember(Name = "document", Order = 12, EmitDefaultValue = false)]
    public string? Document { get; set; }

    [DataMember(Name = "cad_install_directory", Order = 13, EmitDefaultValue = false)]
    public string? CadInstallDirectory { get; set; }

    [DataMember(Name = "instance_id", Order = 14, EmitDefaultValue = false)]
    public string? InstanceId { get; set; }

    [DataMember(Name = "document_id", Order = 15, EmitDefaultValue = false)]
    public string? DocumentId { get; set; }
}

[DataContract]
public sealed class InstanceRegistration
{
    [DataMember(Name = "protocol_version", Order = 1)]
    public int ProtocolVersion { get; set; } = ControlProtocol.Version;

    [DataMember(Name = "instance_id", Order = 2)]
    public string InstanceId { get; set; } = string.Empty;

    [DataMember(Name = "process_id", Order = 3)]
    public int ProcessId { get; set; }

    [DataMember(Name = "process_start_utc_ticks", Order = 4)]
    public long ProcessStartUtcTicks { get; set; }

    [DataMember(Name = "pipe_name", Order = 5)]
    public string PipeName { get; set; } = string.Empty;

    [DataMember(Name = "cad_version", Order = 6)]
    public string CadVersion { get; set; } = string.Empty;

    [DataMember(Name = "cad_install_directory", Order = 7)]
    public string CadInstallDirectory { get; set; } = string.Empty;

    [DataMember(Name = "registered_at_utc", Order = 8)]
    public DateTime RegisteredAtUtc { get; set; }
}

[DataContract]
public sealed class CompilationDiagnostic
{
    [DataMember(Name = "id", Order = 1)]
    public string Id { get; set; } = string.Empty;

    [DataMember(Name = "severity", Order = 2)]
    public string Severity { get; set; } = string.Empty;

    [DataMember(Name = "message", Order = 3)]
    public string Message { get; set; } = string.Empty;

    [DataMember(Name = "line", Order = 4)]
    public int Line { get; set; }

    [DataMember(Name = "column", Order = 5)]
    public int Column { get; set; }
}
