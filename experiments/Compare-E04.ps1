param([Parameter(Mandatory)] [string] $Observations)

$ErrorActionPreference = 'Stop'
$run = Get-Content -Raw -LiteralPath $Observations | ConvertFrom-Json
$scenarios = @(
    @{ Name = 'site-a via npm'; Ports = @(5184); Technology = 'Vite'; Project = 'site-a'; Milestone = $true }
    @{ Name = 'site-b via npm'; Ports = @(46182); Technology = 'Vite'; Project = 'site-b'; Milestone = $true }
    @{ Name = 'Vite compartilhado, raiz absoluta'; Ports = @(46183); Technology = 'Vite'; Project = 'site-a' }
    @{ Name = 'Vite compartilhado, raiz relativa'; Ports = @(46184); Technology = 'Vite'; Project = 'site-b' }
    @{ Name = 'Configuração redireciona para outro projeto'; Ports = @(46185); Technology = 'Vite'; Project = 'site-b'; AllowAbstention = $true }
    @{ Name = 'Node genérico'; Ports = @(46186); Technology = 'Node.js'; Project = $null }
    @{ Name = 'Sample.Api em IPv4 e IPv6'; Ports = @(46187, 46188); Technology = 'ASP.NET Core'; Project = 'Sample.Api' }
    @{ Name = 'sample-web via ng serve'; Ports = @(46190); Technology = 'Angular'; Project = 'sample-web' }
)

$evaluated = foreach ($scenario in $scenarios) {
    $matches = @($run.observations | Where-Object {
        $null -ne $_ -and @($_.Listeners.Port | Where-Object { $_ -in $scenario.Ports }).Count -gt 0
    })
    $match = if ($matches.Count -eq 1) { $matches[0] } else { $null }
    $expectedPorts = @($scenario.Ports)
    $observedPorts = @($match.Listeners.Port | Sort-Object -Unique)
    $result = if (!$match -or !$match.Stable -or (Compare-Object $expectedPorts $observedPorts)) {
        'Observação inconclusiva'
    } elseif ($expectedPorts.Count -eq 2 -and
        ($match.Listeners.Family -cnotcontains 'IPv4' -or $match.Listeners.Family -cnotcontains 'IPv6')) {
        'Falha'
    } elseif ($match.recognition.Technology -cne $scenario.Technology) {
        'Falha'
    } elseif ($match.recognition.Project -and $match.recognition.Project -cne $scenario.Project) {
        'Atribuição incorreta'
    } elseif ($match.recognition.Project) {
        'Identificação correta'
    } elseif (($scenario.AllowAbstention -or !$scenario.Project) -and $match.recognition.Limitation) {
        'Abstenção correta'
    } elseif ($scenario.Milestone) {
        'Marco pendente'
    } else {
        'Identificação ausente'
    }
    [pscustomobject]@{
        Scenario = $scenario.Name
        Ports = $expectedPorts
        ExpectedTechnology = $scenario.Technology
        ExpectedProject = $scenario.Project
        ObservedTechnology = $match.recognition.Technology
        ObservedProject = $match.recognition.Project
        Confidence = $match.recognition.Confidence
        Evidence = $match.recognition.Evidence
        Provenance = 'Fora desta rodada'
        Result = $result
        Limitation = $match.recognition.Limitation
    }
}

[pscustomobject]@{
    FirstMilestoneMet = (@($evaluated[0..1] | Where-Object Result -ne 'Identificação correta').Count -eq 0)
    Scenarios = $evaluated
} | ConvertTo-Json -Depth 6
