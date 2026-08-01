using System.Diagnostics;
using System.Runtime.Serialization.Json;
using System.Text;
using Zwcad.ControlMcp.Contracts;

namespace Zwcad.ControlMcp.Server;

internal sealed class ZwcadInstanceRegistry
{
    private readonly string _dataDirectory;

    public ZwcadInstanceRegistry(string dataDirectory)
    {
        _dataDirectory = dataDirectory;
    }

    public IReadOnlyList<InstanceRegistration> ListLive()
    {
        var directory = ControlProtocol.GetInstanceRegistryDirectory(_dataDirectory);
        if (!Directory.Exists(directory))
        {
            return Array.Empty<InstanceRegistration>();
        }

        var registrations = new List<InstanceRegistration>();
        foreach (var path in Directory.EnumerateFiles(directory, "zwcad_*.json"))
        {
            try
            {
                var registration = DeserializeRegistration(
                    File.ReadAllText(path));
                if (registration != null &&
                    registration.ProtocolVersion == ControlProtocol.Version &&
                    IsLive(registration))
                {
                    registrations.Add(registration);
                }
            }
            catch
            {
                // Ignore partial and stale registration files.
            }
        }

        return registrations
            .OrderBy(item => item.ProcessId)
            .ToArray();
    }

    internal static InstanceRegistration? DeserializeRegistration(string json)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        var serializer =
            new DataContractJsonSerializer(typeof(InstanceRegistration));
        return serializer.ReadObject(stream) as InstanceRegistration;
    }

    private static bool IsLive(InstanceRegistration registration)
    {
        try
        {
            using var process = Process.GetProcessById(registration.ProcessId);
            return string.Equals(
                       process.ProcessName,
                       "ZWCAD",
                       StringComparison.OrdinalIgnoreCase) &&
                   process.StartTime.ToUniversalTime().Ticks ==
                   registration.ProcessStartUtcTicks;
        }
        catch
        {
            return false;
        }
    }
}
