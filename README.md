# Airlock

O Airlock mostra qual processo está usando uma porta TCP no Windows. Se dois servidores aparecem como `node.exe`, por exemplo, você pode comparar o diretório de trabalho, a linha de comando e o manifesto de cada um antes de decidir qual encerrar.

O aplicativo agrupa as portas por processo e atualiza a lista em segundo plano. A busca aceita porta, PID, processo ou projeto. O inspetor mostra as evidências da identificação e a hierarquia observada.

O encerramento é forçado e exige confirmação. O Airlock revalida a instância e os endpoints antes de agir. Apenas servidores Vite e ASP.NET Core que atendem aos [critérios de segurança](docs/seguranca.md) podem ser encerrados. Angular e processos com evidências insuficientes ficam disponíveis para inspeção.

## Como executar

Aplicativo desktop em C# 14, .NET 10 e Avalonia 12. Use Windows x64 e o SDK 10.0.401 indicado em [global.json](global.json).

```powershell
dotnet restore ./tests/Airlock.Tests --locked-mode
dotnet run --project ./src/Airlock --no-restore
```

Para executar os testes com xUnit v3, use `dotnet test ./tests/Airlock.Tests -c Release --no-restore`.

O fluxo de descoberta, inspeção e encerramento foi validado no Windows 10 x64. No Windows 11, a verificação até o momento cobriu apenas a abertura da versão portátil.

[Operação e build](docs/operacao.md) · [Experimentos](experiments/README.md) · [Resultados do laboratório](experiments/resultados.md)
