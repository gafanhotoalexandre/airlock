param([Parameter(Mandatory)][string]$Observation,[Parameter(Mandatory)][int]$Port,[Parameter(Mandatory)][string]$FixtureRoot)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $FixtureRoot).Path
if ((Split-Path $root -Parent) -ine ([IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath())) -or (Split-Path $root -Leaf) -notmatch '^airlock-e04-[0-9a-f]{32}$') {throw 'Amostra fora do laboratório.'}
$row=@((Get-Content -Raw -LiteralPath $Observation | ConvertFrom-Json -DateKind String).observations | Where-Object {$_.Listeners.Port -contains $Port})
if ($row.Count -ne 1 -or !$row[0].Stable) {throw 'Seleção ambígua.'}
$r=$row[0]
$target=$r.Process.Pid
$creation=[DateTimeOffset]::Parse($r.Process.CreatedUtc).ToFileTime()
$hierarchy = & "$PSScriptRoot/Observe-Hierarchy.ps1" -ListenerPid $target | ConvertFrom-Json
if ($hierarchy.Hierarchy.Supervisor -contains $true) {Write-Host 'O supervisor pode relançar o servidor.'}
Write-Host "Encerramento forçado do PID $target nas portas $($r.Listeners.Port -join ', ')."
if ((Read-Host 'Confirme digitando o PID') -cne "$target") {throw 'Cancelado.'}
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
public class FixtureAction {
 [DllImport("kernel32")] public static extern SafeProcessHandle OpenProcess(uint access,bool inherit,int pid);
 [DllImport("kernel32")] public static extern bool GetProcessTimes(SafeProcessHandle h,out long start,out long end,out long kernel,out long user);
 [DllImport("kernel32")] public static extern bool IsProcessCritical(SafeProcessHandle h,out bool critical);
 [DllImport("advapi32")] public static extern bool OpenProcessToken(SafeProcessHandle h,uint access,out SafeAccessTokenHandle token);
 [DllImport("advapi32")] public static extern bool GetTokenInformation(SafeAccessTokenHandle t,int info,out int session,int size,out int length);
 [DllImport("kernel32")] public static extern bool TerminateProcess(SafeProcessHandle h,uint code);
 [DllImport("kernel32")] public static extern uint WaitForSingleObject(SafeProcessHandle h,uint ms);
}
"@
$handle=[FixtureAction]::OpenProcess(0x101001,$false,$target)
try {
    [long]$start=0; [long]$end=0; [long]$kernel=0; [long]$userTime=0; $critical=$true
    if ($handle.IsInvalid -or ![FixtureAction]::GetProcessTimes($handle,[ref]$start,[ref]$end,[ref]$kernel,[ref]$userTime) -or $start -ne $creation -or ![FixtureAction]::IsProcessCritical($handle,[ref]$critical) -or $critical) {throw 'Identidade, acesso ou estado crítico incompatível.'}
    $token=$null
    if (![FixtureAction]::OpenProcessToken($handle,8,[ref]$token)) {throw 'Token indisponível.'}
    try {
        $identity=[Security.Principal.WindowsIdentity]::new($token.DangerousGetHandle())
        try {
            $session=0; $length=0
            if ($identity.User.Value -ne [Security.Principal.WindowsIdentity]::GetCurrent().User.Value -or ![FixtureAction]::GetTokenInformation($token,12,[ref]$session,4,[ref]$length) -or $session -ne [Diagnostics.Process]::GetCurrentProcess().SessionId) {throw 'Usuário ou sessão incompatível.'}
        } finally {$identity.Dispose()}
    } finally {$token.Dispose()}
    $current=dotnet run --no-build --project "$PSScriptRoot/Airlock.Lab" -- observe $Port | ConvertFrom-Json -DateKind String
    $actual=@($current.observations | Where-Object {$_.Process.Pid -eq $target})
    if ($actual.Count -ne 1 -or !$actual[0].Stable -or [DateTimeOffset]::Parse($actual[0].Process.CreatedUtc).ToFileTime() -ne $creation) {throw 'Listener alterado.'}
    $a=$actual[0]
    if (Compare-Object @($r.Listeners) @($a.Listeners) -Property Address,Port,Family,Pid) {throw 'Endpoints alterados.'}
    $supported=$false
    if ($a.recognition.Technology -eq 'Vite') {
        $command=if ($a.Process.CommandLineSource -eq 'WMI') { $a.Process.Wmi.CommandLine } else { $a.Process.Peb.CommandLine }
        if ($command -match '^\s*(?:"[^"]+"|\S+)\s+"([^"]+vite[\\/]bin[\\/]vite\.js)"(?:\s|$)') {
            $entry=$Matches[1]
            $supported=[IO.Path]::IsPathFullyQualified($entry) -and [IO.Path]::GetFullPath($entry).StartsWith($root+'\',[StringComparison]::OrdinalIgnoreCase)
        }
    } elseif ($a.recognition.Technology -eq 'ASP.NET Core' -and $a.recognition.Project) {
        $supported=$a.Process.Image.StartsWith($root+'\',[StringComparison]::OrdinalIgnoreCase)
    }
    if (!$supported -or [FixtureAction]::WaitForSingleObject($handle,0) -ne 258) {throw 'Alvo restrito a inspeção.'}
    if (![FixtureAction]::TerminateProcess($handle,1)) {throw 'Pedido recusado.'}
    $wait=[FixtureAction]::WaitForSingleObject($handle,5000)
    $after=dotnet run --no-build --project "$PSScriptRoot/Airlock.Lab" -- observe @($r.Listeners.Port) | ConvertFrom-Json
    [pscustomobject]@{Target=$target; ExitConfirmed=($wait -eq 0); ObservedAfter=$after.observations.Listeners; MissingPorts=$after.MissingPorts} | ConvertTo-Json -Depth 5
} finally {$handle.Dispose()}

