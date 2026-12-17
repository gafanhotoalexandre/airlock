# Laboratório do Project Airlock

Laboratório em C# 14 e .NET 10. Execute em uma sessão comum do Windows. O coletor examina listeners e metadados de processos, lê manifestos e registra evidências. As amostras de teste abrem portas em loopback.

## E01 e E02

Execute os comandos em PowerShell na raiz do Airlock.

```powershell
dotnet build ./experiments/Airlock.Lab -nologo
dotnet run --no-build --project ./experiments/Airlock.Lab -- control |
    Set-Content -Encoding utf8 ./e01-e02.json
```

O processo pai abre três amostras descartáveis. Elas relatam os próprios endpoints para criar a comparação independente. Uma amostra sai naturalmente ao fechar a entrada padrão. O JSON registra a coleta de rede antes e depois, o executável e o horário de criação nativos e o que WMI e a sonda x64 recuperaram. `control.Passed` indica o resultado das asserções.

A sonda x64 lê dois campos de parâmetros do processo. Usa um layout interno do Windows e serve para medir o que seria possível observar. Ela pode ficar indisponível mesmo quando o WMI retorna a linha de comando. O campo `CommandLineSource` registra a fonte usada na classificação.

## E04

Use PowerShell 7.5 ou posterior, Node 24 com npm e o SDK indicado em `global.json`. O script cria uma pasta temporária e instala o Vite nas duas amostras com `npm ci`. A opção `All` também gera uma API mínima com o template do SDK e um workspace Angular com o CLI 21.0.0. Esse workspace recebe um lock local na geração; suas dependências transitivas podem variar entre rodadas. A preparação requer acesso aos registros de pacotes.

```powershell
./experiments/New-E04Fixtures.ps1 -ScenarioSet All
```

Em cada terminal, atribua a **`$base`** o caminho temporário impresso pelo script. Defina `$vite` com o comando abaixo.

```powershell
$vite = Join-Path $base 'site-a/node_modules/vite/bin/vite.js'
```

Inicie cada caso em um terminal separado, com as portas livres. Os dois cenários de raiz explícita e o de conflito usam a instalação de Vite de site-a. O conflito tem manifesto `site-a` no diretório inicial e aponta a configuração para uma raiz `site-b`.

| Porta | Pasta relativa a `$base` | Comando |
|---|---|---|
| 5184 | `site-a` | `npm.cmd run dev -- --host 127.0.0.1 --port 5184 --strictPort` |
| 46182 | `site-b` | `npm.cmd run dev -- --host 127.0.0.1 --port 46182 --strictPort` |
| 46183 | `fixtures` | `node $vite (Join-Path $base 'fixtures/site-a') --host 127.0.0.1 --port 46183 --strictPort` |
| 46184 | `fixtures` | `node $vite .\site-b --host 127.0.0.1 --port 46184 --strictPort` |
| 46185 | `fixtures/conflict/launch` | `node $vite --host 127.0.0.1 --port 46185 --strictPort` |
| 46186 | `fixtures` | `node server.cjs 46186` |
| 46187 e 46188 | `Sample.Api` | `& .\bin\Debug\net10.0\Sample.Api.exe --urls 'http://127.0.0.1:46187;http://[::1]:46188'` |
| 46190 | `sample-web` | `node .\node_modules\@angular\cli\bin\ng.js serve --host 127.0.0.1 --port 46190` |

Aguarde os servidores entrarem em escuta e use outro terminal na raiz do Airlock para coletar os dados.

```powershell
dotnet run --no-build --project ./experiments/Airlock.Lab -- observe 5184 46182 46183 46184 46185 46186 46187 46188 46190 |
    Set-Content -Encoding utf8 ./e04-observacoes.json
./experiments/Compare-E04.ps1 -Observations ./e04-observacoes.json |
    Set-Content -Encoding utf8 ./e04-avaliacao.json
```

O comparador usa o projeto da preparação como resultado esperado, sem entregá-lo ao coletor. Para o critério original de identificação da raiz, consulte `FirstMilestoneMet`. Os arquivos de configuração nas duas primeiras amostras deixam a raiz efetiva em aberto. Consulte DirectoryAssociation nas observações para verificar a associação ao diretório. Com apenas os seis primeiros cenários, as linhas .NET e Angular aparecem como observações inconclusivas. Ao terminar, use `q` e Enter no Vite e na amostra Node, ou Ctrl+C no terminal de cada aplicação.

O JSON de observações inclui linhas de comando. Use as portas reservadas às amostras ao gerar dados para compartilhar.

## E04-B, E03 e E05

`observe` informa em `DirectoryAssociation` a associação ao manifesto observado no diretório de trabalho. `Observe-Hierarchy.ps1` registra a cadeia de um PID. `Stop-Fixture.ps1` confirma e revalida instâncias descartáveis na raiz temporária do laboratório antes de solicitar o encerramento.

Para repetir o ensaio do VS Code, abra dois terminais integrados em `site-a`. Execute `npm.cmd run dev -- --host 127.0.0.1 --port 46241 --strictPort` no primeiro e `npm.cmd start -- --host 127.0.0.1 --port 46242 --strictPort` no segundo. Registre `$PID` em ambos antes de iniciar. Deixe um terceiro terminal aberto como controle.

Na raiz do repositório, com os dois servidores ativos:

~~~powershell
dotnet run --no-build --project ./experiments/Airlock.Lab -- observe 46241 46242 |
    Set-Content -Encoding utf8 ./vscode-test.json
./experiments/Stop-Fixture.ps1 -Observation ./vscode-test.json -Port 46241 -FixtureRoot $base
~~~

Confira o PID solicitado e a permanência do segundo listener. Repita para 46242. Em cada terminal, anote `$LASTEXITCODE` antes do próximo comando externo e confira `$PID`. Para observar um supervisor, inicie `dotnet watch run` na API descartável e consulte a hierarquia do PID em escuta. O script de encerramento experimental só admite cenários dentro da raiz temporária com o nome padrão.

[Resultados e limitações](resultados.md)
