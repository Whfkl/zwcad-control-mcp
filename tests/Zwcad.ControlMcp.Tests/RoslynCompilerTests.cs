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
