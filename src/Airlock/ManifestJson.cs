using System.Text.Json;

namespace Airlock;

internal static class ManifestJson
{
    internal static JsonDocument Read(string path)
    {
        const int maxBytes = 1024 * 1024;
        using var stream = File.OpenRead(path);
        long length = stream.Length;
        if (length > maxBytes)
            throw new IOException("Manifesto acima de 1 MiB.");

        var bytes = new byte[(int)length];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1)
            throw new IOException("O manifesto mudou durante a leitura.");

        int offset = bytes.AsSpan().StartsWith(EncodingBom) ? 3 : 0;
        return JsonDocument.Parse(bytes.AsMemory(offset));
    }

    private static ReadOnlySpan<byte> EncodingBom => [0xef, 0xbb, 0xbf];
}
