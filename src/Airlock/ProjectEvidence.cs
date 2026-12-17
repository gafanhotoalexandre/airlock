using System.Text.Json;

namespace Airlock;

internal static class ProjectEvidence
{
    internal static Recognition Recognize(ProcessSample sample)
    {
        string[] argv = ProcessProbe.SplitCommandLine(sample.VerifiedCommandLine);
        if (string.Equals(Path.GetFileName(sample.Image), "node.exe", StringComparison.OrdinalIgnoreCase))
        {
            string? script = argv.ElementAtOrDefault(1)?.Replace('\\', '/');
            if (script?.EndsWith("/vite/bin/vite.js", StringComparison.OrdinalIgnoreCase) == true)
                return new("Vite", null, "Desconhecida", [$"CLI do Vite: {argv[1]}"], null);
            if (script?.EndsWith("/@angular/cli/bin/ng.js", StringComparison.OrdinalIgnoreCase) == true &&
                argv.ElementAtOrDefault(2) == "serve")
                return Angular(sample, argv);
            return new("Node.js", null, "Desconhecida", ["Imagem nativa: node.exe."],
                "Nenhum comando de framework do conjunto testado foi observado.");
        }
        return Dotnet(sample, argv);
    }

    private static Recognition Angular(ProcessSample sample, string[] argv)
    {
        var evidence = new List<string> { $"CLI do Angular: {argv[1]} serve" };
        try
        {
            if (sample.Peb.CurrentDirectory is not { } cwd)
                return Unknown("Diretório de trabalho indisponível.");
            string workspacePath = Path.Combine(cwd, "angular.json");
            using var workspace = ManifestJson.Read(workspacePath);
            evidence.Add($"Workspace no diretório atual: {workspacePath}");
            if (!workspace.RootElement.TryGetProperty("projects", out var projects) || projects.ValueKind != JsonValueKind.Object)
                return Unknown("O workspace não expõe projetos no formato testado.");

            string? explicitProject = argv.ElementAtOrDefault(3);
            if (explicitProject?.StartsWith('-') == true)
                explicitProject = null;
            var matches = projects.EnumerateObject().Where(project =>
                (explicitProject is null || project.NameEquals(explicitProject)) &&
                project.Value.ValueKind == JsonValueKind.Object &&
                (project.Value.TryGetProperty("architect", out var targets) ||
                    project.Value.TryGetProperty("targets", out targets)) &&
                targets.ValueKind == JsonValueKind.Object && targets.TryGetProperty("serve", out _)).ToArray();
            if (matches.Length != 1)
                return Unknown("O target serve não identifica um único projeto.");
            evidence.Add($"Target serve no angular.json: {matches[0].Name}");
            return new("Angular", matches[0].Name, "Provável", [.. evidence],
                "Depende do diretório atual observado pela sonda x64.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            return Unknown($"Workspace indisponível ou inválido ({error.GetType().Name}).");
        }
        Recognition Unknown(string reason) => new("Angular", null, "Desconhecida", [.. evidence], reason);
    }

    private static Recognition Dotnet(ProcessSample sample, string[] argv)
    {
        string? image = sample.Image;
        if (image is null)
            return new(null, null, "Desconhecida", [], "Imagem do processo indisponível.");
        bool muxer = Path.GetFileName(image).Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase);
        string? assembly = muxer ? argv.ElementAtOrDefault(1) : Path.ChangeExtension(image, ".dll");
        if (assembly is null || !assembly.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ||
            (!Path.IsPathFullyQualified(assembly) && sample.Peb.CurrentDirectory is null))
            return new(muxer ? ".NET" : null, null, "Desconhecida", [], "Assembly de entrada indisponível.");

        try
        {
            bool absoluteEntry = Path.IsPathFullyQualified(assembly);
            if (!absoluteEntry)
                assembly = Path.GetFullPath(assembly, sample.Peb.CurrentDirectory!);
            assembly = Path.GetFullPath(assembly);
            string name = Path.GetFileNameWithoutExtension(assembly);
            string runtimeConfig = Path.ChangeExtension(assembly, ".runtimeconfig.json");
            if (!File.Exists(assembly) || !File.Exists(runtimeConfig))
                return new(muxer ? ".NET" : null, null, "Desconhecida", [], "Metadados do assembly não observados.");

            using var config = ManifestJson.Read(runtimeConfig);
            string technology = ".NET";
            if (config.RootElement.TryGetProperty("runtimeOptions", out var options) &&
                options.TryGetProperty("frameworks", out var frameworks) && frameworks.ValueKind == JsonValueKind.Array &&
                frameworks.EnumerateArray().Any(framework => framework.TryGetProperty("name", out var nameProperty) &&
                    nameProperty.ValueKind == JsonValueKind.String && nameProperty.GetString() == "Microsoft.AspNetCore.App"))
                technology = "ASP.NET Core";

            var evidence = new List<string> { muxer ? $"Assembly de entrada: {assembly}" : $"Assembly adjacente: {assembly}", $"Metadados do runtime: {runtimeConfig}" };
            for (var folder = new FileInfo(assembly).Directory; folder is not null; folder = folder.Parent)
            {
                if (!folder.Name.Equals("bin", StringComparison.OrdinalIgnoreCase) || folder.Parent is not { } source)
                    continue;
                string project = Path.Combine(source.FullName, name + ".csproj");
                if (File.Exists(project))
                {
                    var relative = Path.GetRelativePath(folder.FullName, assembly);
                    var segments = relative.Split(Path.DirectorySeparatorChar);
                    bool debug = segments.Length >= 3 && segments[0].Equals("Debug", StringComparison.OrdinalIgnoreCase);
                    return new(technology, name, "Fundamentada", [.. evidence, $"Projeto no layout de build: {project}"],
                        null, muxer && absoluteEntry && debug && technology == "ASP.NET Core");
                }
                break;
            }
            return new(technology, null, "Desconhecida", [.. evidence], "Arquivo de projeto correspondente indisponível.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or JsonException
            or InvalidOperationException)
        {
            return new(muxer ? ".NET" : null, null, "Desconhecida", [], $"Metadados inacessíveis ou inválidos ({error.GetType().Name}).");
        }
    }
}

internal sealed record Recognition(string? Technology, string? Project, string Confidence, string[] Evidence, string? Limitation, bool VerifiedAspNetDebug = false);


