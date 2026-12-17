using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text.Json;

namespace Airlock.Lab;

internal sealed record Fixture(
    int Pid, string Image, DateTimeOffset StartedUtc, string CommandLine, string CurrentDirectory, Listener[] Listeners);

internal sealed record Check(string Scenario, string Expected, string Observed, bool Passed);

internal sealed record ControlResult(
    bool Passed, double SnapshotMs, Check[] Checks, Fixture MainFixture, ProcessSample MainSample, ProcessSample ExitedSample);

internal static class Controls
{
    internal static async Task<ControlResult> RunAsync()
    {
        using var multi = StartChild("multi");
        using var exit = StartChild("v4", "0");
        try
        {
            var main = await ReadFixtureAsync(multi);
            string port = main.Listeners.First(row => row.Family == "IPv4").Port.ToString(CultureInfo.InvariantCulture);
            using var samePort = StartChild("v6", port);
            try
            {
                var competing = await ReadFixtureAsync(samePort);
                var transient = await ReadFixtureAsync(exit);
                var timer = Stopwatch.StartNew();
                var before = TcpListeners.Snapshot();
                var snapshotMs = timer.Elapsed.TotalMilliseconds;
                using var wmi = new WmiProbe();
                var metadata = ProcessProbe.Observe(main.Pid, wmi);

                await FinishAsync(exit);
                var cleared = TcpListeners.Snapshot();
                var exited = ProcessProbe.Observe(transient.Pid, wmi);
                Check[] checks = [
                    Compare("IPv4/IPv6 e várias portas no mesmo PID", main.Listeners,
                        before.Where(row => row.Pid == main.Pid)),
                    Compare("Mesmo número de porta em outra família e PID", competing.Listeners,
                        before.Where(row => row.Pid == competing.Pid)),
                    Compare("Listener antes da saída natural", transient.Listeners,
                        before.Where(row => row.Pid == transient.Pid)),
                    Compare("Snapshot após saída natural", [], cleared.Where(row => row.Pid == transient.Pid)),
                    new("Caminho nativo", main.Image, metadata.Image ?? "Indisponível",
                        string.Equals(metadata.Image, main.Image, StringComparison.OrdinalIgnoreCase)),
                    new("Horário nativo", main.StartedUtc.ToString("O"), metadata.CreatedUtc?.ToString("O") ?? "Indisponível",
                        metadata.CreatedUtc == main.StartedUtc),
                    new("Processo saiu antes da consulta, com handle mantido pelo pai", "Encerrado",
                        exited.IsRunning switch { false => "Encerrado", true => "Em execução", _ => "Indisponível" },
                        exited.IsRunning == false)
                ];
                return new(checks.All(check => check.Passed), snapshotMs, checks, main, metadata, exited);
            }
            finally
            {
                await FinishAsync(samePort);
            }
        }
        finally
        {
            await FinishAsync(multi);
            await FinishAsync(exit);
        }
    }

    internal static async Task ListenAsync(string[] args)
    {
        var sockets = new List<TcpListener>();
        try
        {
            var pid = Environment.ProcessId;
            Listener[] listeners = args switch
            {
                ["multi"] => [Bind(IPAddress.Loopback, 0), Bind(IPAddress.Loopback, 0), Bind(IPAddress.IPv6Loopback, 0)],
                ["v4", var port] => [Bind(IPAddress.Loopback, int.Parse(port, CultureInfo.InvariantCulture))],
                ["v6", var port] => [Bind(IPAddress.IPv6Loopback, int.Parse(port, CultureInfo.InvariantCulture))],
                _ => throw new ArgumentException("Cenário de listener inválido.")
            };
            using var process = Process.GetCurrentProcess();
            var fixture = new Fixture(pid, Environment.ProcessPath!, process.StartTime.ToUniversalTime(),
                ProcessProbe.CurrentNativeCommandLine(), Environment.CurrentDirectory, listeners);
            Console.WriteLine(JsonSerializer.Serialize(fixture));
            await Console.In.ReadLineAsync();

            Listener Bind(IPAddress address, int port)
            {
                var socket = new TcpListener(address, port) { ExclusiveAddressUse = true };
                sockets.Add(socket);
                if (address.Equals(IPAddress.IPv6Loopback))
                    socket.Server.DualMode = false;
                socket.Start();
                return new(pid, address.Equals(IPAddress.Loopback) ? "IPv4" : "IPv6", address.ToString(),
                    ((IPEndPoint)socket.LocalEndpoint).Port);
            }
        }
        finally
        {
            foreach (var socket in sockets)
                socket.Stop();
        }
    }

    private static Check Compare(string name, IEnumerable<Listener> expected, IEnumerable<Listener> observed)
    {
        var actual = observed.ToArray();
        var reference = expected.ToArray();
        return new(name, Format(reference), Format(actual), reference.ToHashSet().SetEquals(actual));

        static string Format(Listener[] rows) => rows.Length == 0 ? "Nenhum listener" :
            string.Join(", ", rows.Select(row => $"{row.Pid} {row.Family} [{row.Address}]:{row.Port}"));
    }

    private static Process StartChild(params string[] args)
    {
        var path = Environment.ProcessPath!;
        var start = new ProcessStartInfo(path) { RedirectStandardInput = true, RedirectStandardOutput = true };
        if (Path.GetFileNameWithoutExtension(path).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
        start.ArgumentList.Add("listen");
        foreach (string arg in args)
            start.ArgumentList.Add(arg);
        return Process.Start(start) ?? throw new InvalidOperationException("Falha ao iniciar fixture.");
    }

    private static async Task<Fixture> ReadFixtureAsync(Process process)
    {
        string? line = await process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(15));
        return line is null ? throw new InvalidOperationException("Fixture encerrou antes de publicar os listeners.")
            : JsonSerializer.Deserialize<Fixture>(line) ?? throw new InvalidDataException("Fixture inválida.");
    }

    private static async Task FinishAsync(Process process)
    {
        process.StandardInput.Close();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));
    }
}
