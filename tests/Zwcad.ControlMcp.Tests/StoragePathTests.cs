using System;
using System.IO;
using Xunit;
using Zwcad.ControlMcp.Contracts;

namespace Zwcad.ControlMcp.Tests;

public sealed class StoragePathTests
{
    [Fact]
    public void UsesConfiguredDataDirectoryWithChineseApplicationPath()
    {
        var root = Path.Combine(
            Path.GetTempPath(),
            "ZWCAD 控制 MCP 测试 " + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        try
        {
            File.WriteAllText(
                Path.Combine(root, ControlStorage.ConfigurationFileName),
                "{\"data_directory\":\"运行数据\"}");

            var dataDirectory = ControlStorage.GetDataDirectory(root);

            Assert.Equal(
                Path.GetFullPath(Path.Combine(root, "运行数据")),
                dataDirectory);
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, true);
            }
        }
    }

    [Fact]
    public void PluginDirectoryFindsConfigurationInItsParentDirectory()
    {
        var root = Path.Combine(
            Path.GetTempPath(),
            "ZWCAD 控制 MCP 父目录测试 " + Guid.NewGuid().ToString("N"));
        var pluginDirectory = Path.Combine(root, "plugin");
        Directory.CreateDirectory(pluginDirectory);

        try
        {
            File.WriteAllText(
                Path.Combine(root, ControlStorage.ConfigurationFileName),
                "{\"data_directory\":\"data\"}");

            var dataDirectory = ControlStorage.GetDataDirectory(pluginDirectory);

            Assert.Equal(
                Path.GetFullPath(Path.Combine(root, "data")),
                dataDirectory);
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, true);
            }
        }
    }
}
