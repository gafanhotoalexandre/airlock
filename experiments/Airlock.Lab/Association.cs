using System.Text.Json;

namespace Airlock.Lab;

internal sealed record Association(string Name, string Directory, string Evidence)
{
    internal static Association? Read(string? directory)
    {
        if (directory is null || !Path.IsPathFullyQualified(directory)) return null;
        try
        {
            string path = Path.Combine(directory, "package.json");
            using var stream = File.OpenRead(path);
            using var manifest = JsonDocument.Parse(stream);
            if (manifest.RootElement.ValueKind != JsonValueKind.Object ||
                !manifest.RootElement.TryGetProperty("name", out var field) ||
                field.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(field.GetString())) return null;
            return new(field.GetString()!, directory, $"Associado ao diretório de trabalho pelo manifesto {path}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            return null;
        }
    }
}
