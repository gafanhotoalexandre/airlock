using System.ComponentModel;
using System.Net;
using System.Runtime.InteropServices;

namespace Airlock;

internal sealed record Listener(int Pid, string Family, string Address, int Port);

internal static unsafe partial class TcpListeners
{
    private const int InsufficientBuffer = 122;
    private const int OwnerPidListener = 3;
    private const uint ListenState = 2;

    internal static (Listener[] Rows, string Error) Snapshot()
    {
        var rows = new List<Listener>();
        var errors = new List<string>();
        foreach (int family in new[] { 2, 23 })
        {
            try { rows.AddRange(ReadFamily(family)); }
            catch (Exception e) when (e is Win32Exception or InvalidDataException)
            {
                errors.Add(e.Message);
            }
        }
        return (rows.ToArray(), string.Join(" · ", errors));
    }

    private static Listener[] ReadFamily(int family)
    {
        uint size = 0;
        int status = GetExtendedTcpTable(0, ref size, 0, family, OwnerPidListener, 0);
        for (var attempt = 0; status == InsufficientBuffer && attempt < 5; attempt++)
        {
            uint capacity = size;
            nint buffer = Marshal.AllocHGlobal(checked((int)capacity));
            try
            {
                status = GetExtendedTcpTable(buffer, ref size, 0, family, OwnerPidListener, 0);
                if (status != 0)
                    continue;

                var count = Marshal.ReadInt32(buffer);
                var rowSize = family == 2 ? sizeof(Tcp4Row) : sizeof(Tcp6Row);
                if (capacity < sizeof(int) || count < 0 || count > (capacity - sizeof(int)) / rowSize)
                    throw new InvalidDataException("Contagem de linhas TCP inválida.");

                var rows = new List<Listener>(count);
                for (var index = 0; index < count; index++)
                {
                    var address = buffer + sizeof(int) + index * rowSize;
                    if (family == 2)
                    {
                        var row = *(Tcp4Row*)address;
                        if (row.State == ListenState)
                            rows.Add(new(row.Pid, "IPv4", new IPAddress(row.LocalAddress).ToString(), Port(row.LocalPort)));
                    }
                    else
                    {
                        var row = *(Tcp6Row*)address;
                        if (row.State == ListenState)
                        {
                            var ip = new IPAddress(new ReadOnlySpan<byte>(row.LocalAddress, 16), row.Scope);
                            rows.Add(new(row.Pid, "IPv6", ip.ToString(), Port(row.LocalPort)));
                        }
                    }
                }
                return [.. rows];
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        throw new Win32Exception(status, $"GetExtendedTcpTable falhou para AF={family}.");
    }

    private static int Port(uint networkOrder) => (ushort)IPAddress.NetworkToHostOrder((short)networkOrder);

    [StructLayout(LayoutKind.Sequential)]
    private struct Tcp4Row
    {
        internal uint State, LocalAddress, LocalPort, RemoteAddress, RemotePort;
        internal int Pid;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Tcp6Row
    {
        internal fixed byte LocalAddress[16];
        internal uint Scope, LocalPort;
        internal fixed byte RemoteAddress[16];
        internal uint RemoteScope, RemotePort, State;
        internal int Pid;
    }

    [LibraryImport("iphlpapi.dll")]
    private static partial int GetExtendedTcpTable(
        nint table, ref uint size, int order, int family, int tableClass, uint reserved);
}


