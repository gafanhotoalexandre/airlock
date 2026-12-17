using System.Diagnostics;
using System.Text.Json;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace Airlock;

internal static class StopAction {
 [DllImport("kernel32")] private static extern SafeProcessHandle OpenProcess(uint access,bool inherit,int pid);
 [DllImport("kernel32")] private static extern bool GetProcessTimes(SafeProcessHandle h,out long start,out long end,out long kernel,out long user);
 [DllImport("kernel32")] private static extern bool IsProcessCritical(SafeProcessHandle h,out bool critical);
 [DllImport("advapi32")] private static extern bool OpenProcessToken(SafeProcessHandle h,uint access,out SafeAccessTokenHandle token);
 [DllImport("advapi32")] private static extern bool GetTokenInformation(SafeAccessTokenHandle t,int info,out int session,int size,out int length);
 [DllImport("kernel32")] private static extern bool TerminateProcess(SafeProcessHandle h,uint code);
 [DllImport("kernel32")] private static extern uint WaitForSingleObject(SafeProcessHandle h,uint ms);

    internal static bool Development(ProcessSample sample, Recognition label)
    {
        if (sample.IsRunning != true || sample.CreatedUtc is null) return false;
        var args = ProcessProbe.SplitCommandLine(sample.VerifiedCommandLine);
        if (string.Equals(Path.GetFileName(sample.Image), "node.exe", StringComparison.OrdinalIgnoreCase) && args.Length >= 2 &&
            IsInstalledViteEntry(args[1]))
        {
            int index = args.Length > 2 && args[2] is "dev" or "serve" ? 3 : 2;
            while (index < args.Length)
            {
                var flag = args[index++];
                if (flag == "--strictPort") continue;
                if (flag is not ("--host" or "--port") || index >= args.Length || args[index++].StartsWith('-')) return false;
            }
            return true;
        }
        return label.VerifiedAspNetDebug;
    }

    private static bool IsInstalledViteEntry(string entry)
    {
        if (!Path.IsPathFullyQualified(entry)) return false;
        try
        {
            var script = new FileInfo(entry);
            var package = script.Directory?.Parent;
            if (package?.Parent is not {} modules || !script.Exists ||
                !modules.Name.Equals("node_modules", StringComparison.OrdinalIgnoreCase) ||
                !package.Name.Equals("vite", StringComparison.OrdinalIgnoreCase) ||
                !Path.GetRelativePath(package.FullName, script.FullName).Equals(@"bin\vite.js", StringComparison.OrdinalIgnoreCase))
                return false;
            using var manifest = ManifestJson.Read(Path.Combine(package.FullName, "package.json"));
            var root = manifest.RootElement;
            if (!root.TryGetProperty("name", out var name) || name.GetString() != "vite" ||
                !root.TryGetProperty("bin", out var bin)) return false;
            if (bin.ValueKind == JsonValueKind.Object && !bin.TryGetProperty("vite", out bin)) return false;
            return bin.ValueKind == JsonValueKind.String && bin.GetString() is "bin/vite.js" or "./bin/vite.js";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException
            or ArgumentException or InvalidOperationException)
        {
            return false;
        }
    }
    internal static bool Matches(Service selected, DateTimeOffset? created, bool safe,
        (Listener[] Rows, string Error) snapshot) =>
        safe && created.HasValue && selected.Key.Created == created && snapshot.Error.Length == 0 &&
        selected.Endpoints.Length > 0 && selected.Endpoints.ToHashSet().SetEquals(
            snapshot.Rows.Where(x => x.Pid == selected.Key.Pid));

    internal static bool CheckHandle(SafeProcessHandle handle, Instance key)
    {
        if (handle.IsInvalid || !GetProcessTimes(handle, out var created, out _, out _, out _) ||
            created != key.Created?.ToFileTime() || !IsProcessCritical(handle, out var critical) || critical ||
            WaitForSingleObject(handle, 0) != 258) return false;
        if (!OpenProcessToken(handle, 8, out var token)) return false;
        using (token)
        using (var owner = new WindowsIdentity(token.DangerousGetHandle()))
        using (var current = WindowsIdentity.GetCurrent())
        using (var self = Process.GetCurrentProcess())
            return owner.User is {} sid && current.User is {} currentSid && sid.Equals(currentSid) &&
                GetTokenInformation(token, 12, out var session, 4, out _) && session == self.SessionId;
    }

    internal static bool Eligible(Instance key)
    {
        using var handle = OpenProcess(0x101001, false, key.Pid);
        return CheckHandle(handle, key);
    }

    internal static string Run(Service selected)
    {
        using var handle = OpenProcess(0x101001, false, selected.Key.Pid);
        if (!CheckHandle(handle, selected.Key)) return "Cancelado. Identidade, permissões ou estado incompatíveis.";
        using var wmi = new WmiProbe();
        var sample = ProcessProbe.Observe(selected.Key.Pid, wmi);
        var safe = Development(sample, ProjectEvidence.Recognize(sample));
        if (!Matches(selected, sample.CreatedUtc, safe, TcpListeners.Snapshot()) || !CheckHandle(handle, selected.Key))
            return "Cancelado. As evidências ou os endpoints mudaram.";
        if (!TerminateProcess(handle, 1)) return "O Windows recusou o encerramento.";
        var wait = WaitForSingleObject(handle, 5000);
        var after = TcpListeners.Snapshot();
        var ports = selected.Endpoints.Select(x => x.Port).ToHashSet();
        var listeners = after.Rows.Where(x => ports.Contains(x.Port)).Select(x => $":{x.Port} PID {x.Pid}").Distinct();
        return (wait == 0 ? "Saída confirmada. " : "Saída pendente. ") +
            (after.Error.Length > 0 ? "Nova coleta incompleta." : listeners.Any() ? string.Join(", ", listeners) : "Nenhum listener observado nas portas.");
    }
}



