using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text.Encodings.Web;
using System.Text.Json;
using Airlock.Lab;

if (args is ["listen", .. var listenerArgs])
{
    await Controls.ListenAsync(listenerArgs);
    return 0;
}

using var user = WindowsIdentity.GetCurrent();
var machine = new
{
    Os = Environment.OSVersion.VersionString,
    Architecture = RuntimeInformation.ProcessArchitecture.ToString(),
    Runtime = RuntimeInformation.FrameworkDescription,
    Administrator = new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator)
};

var json = new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
if (args is ["control"])
{
    var control = await Controls.RunAsync();
    Console.WriteLine(JsonSerializer.Serialize(new { machine, control }, json));
    return control.Passed ? 0 : 1;
}

if (args is ["observe", .. var portArgs] && portArgs is { Length: > 0 } &&
    portArgs.All(value => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var port)
        && port is >= 1 and <= 65535))
{
    int[] ports = portArgs.Select(value => int.Parse(value, CultureInfo.InvariantCulture)).Distinct().ToArray();
    var timer = Stopwatch.StartNew();
    var start = DateTimeOffset.UtcNow;
    Listener[] before = TcpListeners.Snapshot();
    var matchingPids = before.Where(row => ports.Contains(row.Port)).Select(row => row.Pid).ToHashSet();
    double snapshotMs = timer.Elapsed.TotalMilliseconds;
    using var wmi = new WmiProbe();
    var byPid = before.Where(row => matchingPids.Contains(row.Pid)).GroupBy(row => row.Pid).OrderBy(group => group.Key)
        .Select(group => (group.Key, Listeners: group.ToArray(), Process: ProcessProbe.Observe(group.Key, wmi)))
        .ToArray();
    Listener[] after = TcpListeners.Snapshot();
    var observations = byPid.Select(item =>
    {
        bool stable = item.Process.IsRunning == true && item.Process.CreatedUtc is { } created && created <= start &&
            item.Listeners.ToHashSet().SetEquals(after.Where(row => row.Pid == item.Key));
        var recognition = stable
            ? ProjectEvidence.Recognize(item.Process)
            : new Recognition(null, null, "Inconclusiva", [], "A identidade ou os listeners mudaram durante a coleta.");
        return new { item.Listeners, Stable = stable, item.Process, recognition, DirectoryAssociation = stable ? Association.Read(item.Process.Peb.CurrentDirectory) : null };
    });
    Console.WriteLine(JsonSerializer.Serialize(new
    {
        machine, start, ports, snapshotMs, TotalMs = timer.Elapsed.TotalMilliseconds, observations,
        MissingPorts = ports.Except(before.Select(row => row.Port))
    }, json));
    return 0;
}

Console.Error.WriteLine("Uso interno do laboratório: control | observe <porta> [<porta> ...]");
return 2;

