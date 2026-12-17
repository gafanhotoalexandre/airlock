using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Airlock.Lab;

internal sealed record PebSample(string? CommandLine, string? CurrentDirectory, string? Limitation);

internal sealed record WmiSample(string? CommandLine, string? Image, DateTimeOffset? CreatedUtc, string? Limitation);

internal sealed record ProcessSample(
    int Pid, string? Image, DateTimeOffset? CreatedUtc, bool? IsRunning, string? NativeLimitation, double NativeMilliseconds,
    WmiSample Wmi, double WmiMilliseconds, PebSample Peb, double PebMilliseconds)
{
    private bool WmiMatchesIdentity =>
        Wmi.CreatedUtc is { } wmiTime && CreatedUtc is { } nativeTime
        && Math.Abs((wmiTime - nativeTime).Ticks) < TimeSpan.TicksPerMicrosecond;

    public string? CommandLineSource => WmiMatchesIdentity && Wmi.CommandLine is not null
        ? "WMI" : Peb.CommandLine is not null ? "PEB x64" : null;

    internal string? VerifiedCommandLine => CommandLineSource == "WMI" ? Wmi.CommandLine : Peb.CommandLine;
}

internal static unsafe partial class ProcessProbe
{
    private const uint QueryLimitedInformation = 0x1000;
    private const uint QueryInformation = 0x0400;
    private const uint VmRead = 0x0010;
    private const uint Synchronize = 0x0010_0000;
    private const ushort Amd64 = 0x8664;

    internal static ProcessSample Observe(int pid, WmiProbe wmi)
    {
        var timer = Stopwatch.StartNew();
        using var handle = OpenProcess(QueryLimitedInformation, 0, pid);
        DateTimeOffset? creation = null;
        string? image = null;
        bool? running = null;
        var limitations = new List<string>();
        if (handle.IsInvalid)
        {
            limitations.Add(Win32Error("OpenProcess"));
        }
        else
        {
            using var waitable = OpenProcess(QueryLimitedInformation | Synchronize, 0, pid);
            creation = Creation(handle);
            if (creation is null)
                limitations.Add(Win32Error("GetProcessTimes"));
            if (!waitable.IsInvalid && creation is not null && Creation(waitable) == creation)
            {
                running = WaitForSingleObject(waitable, 0) switch
                {
                    0 => false,
                    258 when GetExitCodeProcess(waitable, out uint code) != 0 => code == 259,
                    _ => null
                };
            }
            if (running is null)
                limitations.Add("Estado de execução indisponível.");
            var path = new char[32_768];
            var length = (uint)path.Length;
            fixed (char* buffer = path)
            {
                if (QueryFullProcessImageName(handle, 0, buffer, ref length) != 0)
                    image = new string(buffer, 0, (int)length);
                else
                    limitations.Add(Win32Error("QueryFullProcessImageNameW"));
            }
        }
        double nativeMs = timer.Elapsed.TotalMilliseconds;
        timer.Restart();
        var wmiSample = wmi.Read(pid);
        double wmiMs = timer.Elapsed.TotalMilliseconds;
        timer.Restart();
        var peb = running == true && creation is { } identity
            ? ReadPeb(pid, identity)
            : new PebSample(null, null, "O processo não foi confirmado em execução.");
        return new(pid, image, creation, running, limitations.Count > 0 ? string.Join(" | ", limitations) : null,
            nativeMs, wmiSample, wmiMs, peb, timer.Elapsed.TotalMilliseconds);
    }

    private static PebSample ReadPeb(int pid, DateTimeOffset expectedCreation)
    {
        if (RuntimeInformation.ProcessArchitecture != Architecture.X64)
            return new(null, null, "A sonda experimental requer um coletor x64.");
        using var handle = OpenProcess(QueryInformation | VmRead, 0, pid);
        if (handle.IsInvalid)
            return new(null, null, Win32Error("OpenProcess (consulta + leitura)"));
        if (Creation(handle) != expectedCreation)
            return new(null, null, "Identidade mudou ou ficou indisponível.");
        if (IsWow64Process2(handle, out ushort machine, out ushort native) == 0)
            return new(null, null, Win32Error("IsWow64Process2"));
        if (machine != 0 || native != Amd64)
            return new(null, null, "Layout experimental restrito a processos x64 nativos.");

        var status = NtQueryInformationProcess(handle, 0, out var basic, (uint)sizeof(BasicInformation), 0);
        if (status != 0)
            return new(null, null, $"NtQueryInformationProcess: 0x{status:X8}");
        // Offsets observados no layout x64. O campo do diretório é interno ao Windows.
        if (!Read(handle, basic.Peb + 0x20, out nint parameters) || parameters == 0)
            return new(null, null, "Parâmetros de processo indisponíveis.");
        var directory = ReadString(handle, parameters + 0x38);
        var command = ReadString(handle, parameters + 0x70);
        if (directory is not null && !Path.IsPathFullyQualified(directory))
            directory = null;
        return new(command, directory, command is null || directory is null ? "Leitura PEB parcial." : null);
    }

    private static DateTimeOffset? Creation(SafeProcessHandle handle) =>
        GetProcessTimes(handle, out long created, out _, out _, out _) == 0
            ? null : DateTimeOffset.FromFileTime(created).ToUniversalTime();

    private static bool Read<T>(SafeProcessHandle handle, nint address, out T value) where T : unmanaged
    {
        T local = default;
        var size = (nuint)sizeof(T);
        bool success = ReadProcessMemory(handle, address, &local, size, out nuint read) != 0 && read == size;
        value = local;
        return success;
    }

    private static string? ReadString(SafeProcessHandle handle, nint address)
    {
        if (!Read(handle, address, out UnicodeString value) || value.Buffer == 0 || value.Length == 0
            || value.Length > value.MaximumLength || value.Length % 2 != 0)
            return null;
        var bytes = new byte[value.Length];
        fixed (byte* buffer = bytes)
        {
            if (ReadProcessMemory(handle, value.Buffer, buffer, value.Length, out nuint read) == 0
                || read != value.Length || !Read(handle, address, out UnicodeString after) || after != value)
                return null;
        }
        var text = Encoding.Unicode.GetString(bytes);
        return text.Contains('\0') ? null : text;
    }

    internal static string[] SplitCommandLine(string? command)
    {
        if (string.IsNullOrWhiteSpace(command))
            return [];
        nint argv = CommandLineToArgv(command, out int count);
        if (argv == 0)
            return [];
        try
        {
            var args = new string[count];
            for (var index = 0; index < count; index++)
                args[index] = Marshal.PtrToStringUni(Marshal.ReadIntPtr(argv, index * IntPtr.Size)) ?? "";
            return args;
        }
        finally
        {
            LocalFree(argv);
        }
    }

    private static string Win32Error(string api) => $"{api}: Win32 {Marshal.GetLastPInvokeError()}";

    internal static string CurrentNativeCommandLine() => Marshal.PtrToStringUni(GetCommandLine())!;

    [StructLayout(LayoutKind.Sequential)]
    private struct BasicInformation
    {
        internal nint ExitStatus, Peb, AffinityMask, BasePriority, UniquePid, ParentPid;
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct UnicodeString(ushort Length, ushort MaximumLength, nint Buffer);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial SafeProcessHandle OpenProcess(uint mask, int inherit, int pid);

    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", SetLastError = true)]
    private static partial int QueryFullProcessImageName(SafeProcessHandle handle, uint flags, char* path, ref uint size);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial int GetProcessTimes(SafeProcessHandle handle, out long created, out long exited, out long kernelTime, out long userTime);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial int IsWow64Process2(SafeProcessHandle handle, out ushort machine, out ushort nativeMachine);

    [LibraryImport("kernel32.dll", EntryPoint = "GetCommandLineW")]
    private static partial nint GetCommandLine();

    [LibraryImport("kernel32.dll")]
    private static partial uint WaitForSingleObject(SafeProcessHandle handle, uint milliseconds);

    [LibraryImport("kernel32.dll")]
    private static partial int GetExitCodeProcess(SafeProcessHandle handle, out uint exitCode);

    [LibraryImport("ntdll.dll")]
    private static partial int NtQueryInformationProcess(SafeProcessHandle handle, int infoClass, out BasicInformation info, uint size, nint returnSize);

    [LibraryImport("kernel32.dll")]
    private static partial int ReadProcessMemory(SafeProcessHandle handle, nint address, void* buffer, nuint size, out nuint read);

    [LibraryImport("shell32.dll", EntryPoint = "CommandLineToArgvW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CommandLineToArgv(string command, out int count);

    [LibraryImport("kernel32.dll")]
    private static partial nint LocalFree(nint memory);
}

internal sealed class WmiProbe : IDisposable
{
    private object? services;
    private string? connectionFailure;

    internal WmiSample Read(int pid)
    {
        if (connectionFailure is not null)
            return new(null, null, null, connectionFailure);
        if (services is null)
        {
            object? locator = null;
            try
            {
                var type = Type.GetTypeFromProgID("WbemScripting.SWbemLocator", throwOnError: true)!;
                locator = Activator.CreateInstance(type)!;
                services = ((dynamic)locator).ConnectServer(".", @"root\cimv2", "", "", "", "", 0x80);
            }
            catch (COMException error)
            {
                connectionFailure = $"Conexão WMI: 0x{error.HResult:X8}";
                return new(null, null, null, connectionFailure);
            }
            finally
            {
                Release(locator);
            }
        }

        object? row = null;
        try
        {
            row = ((dynamic)services!).Get($"Win32_Process.Handle=\"{pid}\"");
            string? command = Property(row, "CommandLine");
            string? image = Property(row, "ExecutablePath");
            var created = ParseWmiDate(Property(row, "CreationDate"));
            return new(command, image, created,
                command is null || image is null || created is null ? "Campos WMI indisponíveis." : null);
        }
        catch (COMException error) when (error.HResult == unchecked((int)0x80041002))
        {
            return new(null, null, null, "WMI não encontrou o PID.");
        }
        catch (COMException error)
        {
            return new(null, null, null, $"Consulta WMI: 0x{error.HResult:X8}");
        }
        finally
        {
            Release(row);
        }
    }

    private static string? Property(object row, string name)
    {
        object properties = ((dynamic)row).Properties_;
        object? property = null;
        try
        {
            property = ((dynamic)properties).Item(name, 0);
            return ((dynamic)property).Value as string;
        }
        finally
        {
            Release(property);
            Release(properties);
        }
    }

    private static DateTimeOffset? ParseWmiDate(string? value)
    {
        if (value?.Length != 25 || value[21] is not ('+' or '-')
            || !DateTime.TryParseExact(value.AsSpan(0, 21), "yyyyMMddHHmmss.ffffff",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            || !int.TryParse(value.AsSpan(21), CultureInfo.InvariantCulture, out var minutes)
            || minutes is < -840 or > 840)
            return null;
        return new DateTimeOffset(date, TimeSpan.FromMinutes(minutes)).ToUniversalTime();
    }

    private static void Release(object? value)
    {
        if (value is not null && Marshal.IsComObject(value))
            Marshal.ReleaseComObject(value);
    }

    public void Dispose() => Release(services);
}
