using Zwcad.ControlMcp.Server;
using Xunit;

namespace Zwcad.ControlMcp.Tests;

public sealed class RoslynCompilerTests
{
    [Fact]
    public void CompilesCodeAgainstZwcadAndPluginContracts()
    {
        var repositoryRoot = FindRepositoryRoot();
        var configuration = new DirectoryInfo(AppContext.BaseDirectory)
            .Parent?
            .Name ?? "Debug";
        var pluginPath = Path.Combine(
            repositoryRoot,
            "src",
            "Zwcad.ControlMcp.Plugin",
            "bin",
            configuration,
            "net48",
            "Zwcad.ControlMcp.Plugin.dll");
        Environment.SetEnvironmentVariable("ZWCAD_CONTROL_PLUGIN_PATH", pluginPath);

        var result = new RoslynCompiler().Compile(
            "Cad.WriteLine(Cad.Document.Name); return Cad.Database.Filename;");

        Assert.True(
            result.Success,
            string.Join(
                Environment.NewLine,
                result.Diagnostics.Select(item => $"{item.Id}: {item.Message}")));
        Assert.NotNull(result.Assembly);
        Assert.NotEmpty(result.Assembly!);
    }

    [Fact]
    public void CompilesCodeAgainstInstalledZwcad2024Runtime()
    {
        const string zwcad2024 =
            @"C:\Program Files\ZWSOFT\ZWCAD 2024";
        if (!File.Exists(Path.Combine(zwcad2024, "ZwManaged.dll")))
        {
            return;
        }

        var result = new RoslynCompiler().Compile(
            "var point = Cad.Editor.PointToScreen(new Point3d(0, 0, 0), 2); " +
            "return point.X;",
            zwcad2024);

        Assert.True(
            result.Success,
            string.Join(
                Environment.NewLine,
                result.Diagnostics.Select(item => $"{item.Id}: {item.Message}")));
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "zwcad-control-mcp.slnx")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Cannot find the repository root.");
    }
}
