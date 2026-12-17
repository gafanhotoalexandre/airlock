using Xunit;

namespace Airlock.Tests;

public sealed class DevelopmentEvidenceTests : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("airlock-evidence-");

    [Theory]
    [InlineData("Release", false, false)]
    [InlineData("Debug", true, false)]
    [InlineData("Debug", false, true)]
    [InlineData("Debug", false, false, true)]
    public void AspNetRequiresAbsoluteEntryInProjectDebugOutput(string configuration, bool relative, bool expected, bool appHost = false)
    {
        var project = Path.Combine(root.FullName, "bin", "Debug", "Example");
        var output = Directory.CreateDirectory(Path.Combine(project, "bin", configuration, "net10.0"));
        var assembly = Path.Combine(output.FullName, "Example.dll");
        File.WriteAllText(assembly, "");
        File.WriteAllText(Path.Combine(project, "Example.csproj"), "<Project/>");
        File.WriteAllText(Path.ChangeExtension(assembly, ".runtimeconfig.json"),
            """{"runtimeOptions":{"frameworks":[{"name":"Microsoft.AspNetCore.App"}]}}""");
        string image = appHost ? Path.ChangeExtension(assembly, ".exe") : "dotnet.exe";
        Assert.Equal(expected, Eligible(image, appHost ? "--urls" : relative ? "Example.dll" : assembly, output.FullName));
    }

    [Theory]
    [InlineData("unrelated", "bin/vite.js", false)]
    [InlineData("vite", "bin/other.js", false)]
    [InlineData("vite", "bin/vite.js", true)]
    public void ViteRequiresMatchingPackageAndBin(string name, string bin, bool expected)
    {
        var package = Path.Combine(root.FullName, "node_modules", "vite");
        var folder = Directory.CreateDirectory(Path.Combine(package, "bin"));
        var script = Path.Combine(folder.FullName, "vite.js");
        File.WriteAllText(script, "");
        File.WriteAllText(Path.Combine(package, "package.json"),
            System.Text.Json.JsonSerializer.Serialize(new { name, bin = new { vite = bin } }));
        Assert.Equal(expected, Eligible("node.exe", script, root.FullName));
    }

    private static bool Eligible(string image, string entry, string cwd)
    {
        var created = DateTimeOffset.UnixEpoch;
        var sample = new ProcessSample(1, image, created, true, null,
            new($"{image} \"{entry}\"", image, created, null), new(cwd, null));
        return StopAction.Development(sample, ProjectEvidence.Recognize(sample));
    }

    public void Dispose() => root.Delete(true);
}
