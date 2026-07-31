using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;

namespace Zwcad.ControlMcp.Plugin;

internal static class WireJson
{
    private static readonly DataContractJsonSerializerSettings Settings =
        new DataContractJsonSerializerSettings
        {
            UseSimpleDictionaryFormat = true
        };

    public static string Serialize<T>(T value)
    {
        using var stream = new MemoryStream();
        CreateSerializer<T>().WriteObject(stream, value);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public static T Deserialize<T>(string json)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        return (T)CreateSerializer<T>().ReadObject(stream);
    }

    private static DataContractJsonSerializer CreateSerializer<T>() =>
        new DataContractJsonSerializer(typeof(T), Settings);
}

