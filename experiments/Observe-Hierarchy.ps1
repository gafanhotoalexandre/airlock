param([Parameter(Mandatory)][int]$ListenerPid)
$ErrorActionPreference='Stop'
$chain=@()
$seen=@{}
$child=$null
$idToRead=$ListenerPid
$limit=$null
while ($idToRead -gt 0) {
    try { $row=Get-CimInstance Win32_Process -Filter "ProcessId=$idToRead" } catch { $limit=$_.Exception.Message; break }
    if (!$row -or !$row.CreationDate -or $seen.ContainsKey($idToRead) -or ($child -and $row.CreationDate -gt $child)) {
        $limit='Vínculo indisponível ou incompatível com o horário de criação.'
        break
    }
    $seen[$idToRead]=$true
    $chain += [pscustomobject]@{Pid=$idToRead; Image=$row.Name; Created=$row.CreationDate; Supervisor=($row.Name -eq 'dotnet.exe' -and $row.CommandLine -match '(?:^|\s)watch(?:\s|$)')}
    $child=$row.CreationDate
    $idToRead=$row.ParentProcessId
}
[pscustomobject]@{Hierarchy=$chain; Limitation=$limit} | ConvertTo-Json -Depth 4
