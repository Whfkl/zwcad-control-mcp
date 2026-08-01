using System;
using System.Diagnostics;
using System.IO;
using Zwcad.ControlMcp.Contracts;
using CadApplication = ZwSoft.ZwCAD.ApplicationServices.Application;

namespace Zwcad.ControlMcp.Plugin;

internal sealed class InstanceRegistrationHost : IDisposable
{
    private readonly string _registrationPath;

    public InstanceRegistrationHost(string dataDirectory)
    {
        var process = Process.GetCurrentProcess();
        var startTicks = process.StartTime.ToUniversalTime().Ticks;
        InstanceId = $"zwcad_{process.Id}_{startTicks}";
        PipeName = ControlProtocol.GetPipeName(process.Id);

        var directory = ControlProtocol.GetInstanceRegistryDirectory(dataDirectory);
        Directory.CreateDirectory(directory);
        _registrationPath = Path.Combine(directory, InstanceId + ".json");
        var registration = new InstanceRegistration
        {
            ProtocolVersion = ControlProtocol.Version,
            InstanceId = InstanceId,
            ProcessId = process.Id,
            ProcessStartUtcTicks = startTicks,
            PipeName = PipeName,
            CadVersion =
                typeof(CadApplication).Assembly.GetName().Version?.ToString()
                ?? string.Empty,
            CadInstallDirectory =
                Path.GetDirectoryName(typeof(CadApplication).Assembly.Location)
                ?? string.Empty,
            RegisteredAtUtc = DateTime.UtcNow
        };
        File.WriteAllText(_registrationPath, WireJson.Serialize(registration));
    }

    public string InstanceId { get; }

    public string PipeName { get; }

    public void Dispose()
    {
        try
        {
            if (File.Exists(_registrationPath))
            {
                File.Delete(_registrationPath);
            }
        }
        catch (Exception exception)
        {
            PluginLog.Write(
                "Failed to remove the ZWCAD instance registration: " + exception);
        }
    }
}
