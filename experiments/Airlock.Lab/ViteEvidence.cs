using System.Text.Json;

namespace Airlock.Lab;

internal sealed record Recognition(string? Technology, string? Project, string Confidence, string[] Evidence, string? Limitation);

internal static class ViteEvidence
{
    private static readonly string[] ConfigNames = [
        "vite.config.js", "vite.config.ts", "vite.config.mjs", "vite.config.mts", "vite.config.cjs", "vite.config.cts"
    ];

    internal static Recognition Recognize(ProcessSample sample, string[] argv)
    {
        var evidence = new List<string> { $"CLI do Vite: {argv[1]}" };
        if (!TryReadRootArgument(argv.AsSpan(2), out var rootArgument, out string? customConfig))
            return Unknown("A linha de comando usa uma forma fora do conjunto testado.");
        if (sample.Peb.CurrentDirectory is { } cwd)
            evidence.Add($"Diretório atual observado pela sonda x64: {cwd}");
        if (rootArgument is not null)
            evidence.Add($"Raiz informada ao CLI: {rootArgument}");
        if (customConfig is not null)
            return Unknown($"Configuração explícita observada ({customConfig}); efeito sobre a raiz não verificado.");

        string root;
        try
        {
            if (rootArgument is not null && Path.IsPathFullyQualified(rootArgument))
                root = Path.GetFullPath(rootArgument);
            else if (sample.Peb.CurrentDirectory is { } basePath &&
                (rootArgument is null || !Path.IsPathRooted(rootArgument)))
                root = Path.GetFullPath(rootArgument ?? ".", basePath);
            else
                return Unknown("Falta uma base confiável para a raiz padrão ou relativa.");

            // Enumerar distingue acesso negado de uma pasta que realmente não contém configuração.
            var files = Directory.GetFiles(root).Select(Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (files.Contains("package.json"))
                evidence.Add($"Manifesto ao lado da raiz candidata: {Path.Combine(root, "package.json")}");
            var configs = ConfigNames.Where(name => files.Contains(name)).ToArray();
            if (configs.Length > 0)
                return Unknown($"Configuração observada em {root}: {string.Join(", ", configs)}. Raiz efetiva não demonstrada.");
            if (!files.Contains("package.json"))
                return Unknown("A raiz candidata não contém um manifesto local.");
            using var file = File.OpenRead(Path.Combine(root, "package.json"));
            using var manifest = JsonDocument.Parse(file);
            if (manifest.RootElement.ValueKind != JsonValueKind.Object ||
                !manifest.RootElement.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(name.GetString()))
                return Unknown("O manifesto da raiz candidata não tem um nome utilizável.");

            return new("Vite", name.GetString(), rootArgument is not null && Path.IsPathFullyQualified(rootArgument)
                ? "Fundamentada" : "Provável", [.. evidence], rootArgument is null || !Path.IsPathFullyQualified(rootArgument)
                ? "Depende do diretório atual observado e da resolução padrão do Vite." : null);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or JsonException)
        {
            return Unknown($"Raiz ou manifesto inacessível/inválido ({error.GetType().Name}).");
        }

        Recognition Unknown(string limitation) => new("Vite", null, "Desconhecida", [.. evidence], limitation);
    }

    private static bool TryReadRootArgument(ReadOnlySpan<string> args, out string? root, out string? config)
    {
        root = null;
        config = null;
        if (args is ["dev" or "serve", ..])
            args = args[1..];
        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            var flag = arg.Split('=', 2);
            switch (flag[0])
            {
                case "--host":
                case "--port":
                case "--mode":
                case "--config":
                case "-c":
                    string? value = flag.Length == 2 ? flag[1] : i + 1 < args.Length ? args[++i] : null;
                    if (string.IsNullOrWhiteSpace(value) || value.StartsWith('-'))
                        return false;
                    if (flag[0] is "--config" or "-c")
                        config = value;
                    break;
                case "--strictPort":
                case "--clearScreen":
                    if (flag.Length != 1)
                        return false;
                    break;
                default:
                    if (arg.StartsWith('-') || root is not null || arg is "build" or "preview" or "optimize")
                        return false;
                    root = arg;
                    break;
            }
        }
        return true;
    }
}
