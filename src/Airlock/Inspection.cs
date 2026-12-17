namespace Airlock;

internal readonly record struct Instance(int Pid, DateTimeOffset? Created);
internal sealed record Details(string? Image, string? Project, string? Technology, string Explanation, bool Development = false, InspectorData? Inspector = null);
internal sealed record InspectorData(string Identification, string Evidence, string? Directory, string? Command, string[] Ancestors, string? Origin, bool Supervisor);
internal enum ServiceView { Desenvolvimento, Aplicativos, Todos }
internal sealed record Service(Instance Key, Listener[] Endpoints, Details? Info = null)
{
    public string Title => Info?.Project ?? Path.GetFileName(Info?.Image) ?? $"PID {Key.Pid}";
    public string Subtitle => $"{Info?.Technology ?? Path.GetFileName(Info?.Image) ?? "Processo"} · PID {Key.Pid}";
    public string Ports => string.Join("  ", Endpoints.Select(x => x.Port).Distinct().Order().Select(x => $":{x}"));
    internal bool IsSystem => Key.Pid <= 4 || Info?.Image?.StartsWith(
        Environment.SystemDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) == true;

    internal bool Recognized => Info?.Technology is "Vite" or "Angular" or "ASP.NET Core";
    internal bool InView(ServiceView view) => view switch
    {
        ServiceView.Desenvolvimento => Recognized,
        ServiceView.Aplicativos => !IsSystem,
        _ => true
    };

    internal bool Matches(string query, ServiceView view)
    {
        if (int.TryParse(query.TrimStart(':'), out var number))
            return Endpoints.Any(x => x.Port == number || InView(view) && x.Port.ToString().StartsWith(query.TrimStart(':'), StringComparison.Ordinal)) || InView(view) && Key.Pid == number;
        return InView(view) && (Title.Contains(query, StringComparison.OrdinalIgnoreCase)
            || Subtitle.Contains(query, StringComparison.OrdinalIgnoreCase)
            || (Path.GetFileName(Info?.Image)?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false));
    }
}

internal sealed class Catalog
{
    internal Dictionary<Instance, Service> Items { get; private set; } = [];
    internal void Refresh(IEnumerable<Service> observed)
    {
        Items = observed.ToDictionary(s => s.Key, s =>
            s.Key.Created.HasValue && Items.TryGetValue(s.Key, out var old) ? s with { Info = old.Info } : s);
    }

    internal bool Apply(Instance key, Details details)
    {
        if (!key.Created.HasValue || !Items.TryGetValue(key, out var service)) return false;
        Items[key] = service with { Info = details with { Image = details.Image ?? service.Info?.Image } };
        return true;
    }
}

internal static class Inspection
{
    internal static Details Read(Instance key, WmiProbe wmi)
    {
        var sample = ProcessProbe.Observe(key.Pid, wmi);
        if (sample.CreatedUtc != key.Created || sample.IsRunning == false)
            return new(null, null, null, "A instância mudou durante a leitura.");
        var label = ProjectEvidence.Recognize(sample);
        var association = label.Project is null && label.Technology is "Vite" or "Node.js" or "Angular"
            ? Association.Read(sample.Peb.CurrentDirectory) : null;
        var ancestors = Hierarchy(sample, wmi, out var origin, out bool supervisor);
        string identification = label.Project != null ? $"Identificação {label.Confidence.ToLowerInvariant()}" :
            association != null ? "Associado ao diretório de trabalho" : "Projeto desconhecido";
        string evidence = string.Join("\n", label.Evidence.Concat(new[] { association?.Evidence, label.Limitation,
            sample.NativeLimitation, sample.Wmi.Limitation, sample.Peb.Limitation }).Where(x => !string.IsNullOrEmpty(x)));
        var inspector = new InspectorData(identification, evidence, sample.Peb.CurrentDirectory,
            sample.VerifiedCommandLine, ancestors, origin, supervisor);
        return new(sample.Image, label.Project ?? association?.Name, label.Technology, evidence,
            StopAction.Development(sample, label) && StopAction.Eligible(key), inspector);
    }

    private static string[] Hierarchy(ProcessSample sample, WmiProbe wmi, out string? origin, out bool supervisor)
    {
        origin = null;
        supervisor = false;
        var child = sample.Wmi;
        if (child.CreatedUtc is not {} created || sample.CreatedUtc is not {} native ||
            Math.Abs((native - created).Ticks) >= TimeSpan.TicksPerMicrosecond) return [];
        var names = new List<string>();
        var visited = new HashSet<int> { sample.Pid };
        while (child.Parent is > 0 && visited.Add(child.Parent.Value) && names.Count < 12)
        {
            var parent = wmi.Read(child.Parent.Value);
            if (parent.CreatedUtc is not {} born || born >= child.CreatedUtc || parent.Name is null) break;
            if (parent.Name.ToLowerInvariant() is "code.exe" or "codex.exe" or "devenv.exe" or "rider64.exe") origin ??= parent.Name;
            names.Add($"{parent.Name} ({child.Parent})");
            if (parent.Name.Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase) &&
                ProcessProbe.SplitCommandLine(parent.CommandLine).Skip(1).FirstOrDefault() == "watch")
                supervisor = true;
            child = parent;
        }
        names.Reverse();
        return names.ToArray();
    }
}




