# Operação no Windows 10 x64

O Airlock consulta listeners TCP IPv4 e IPv6 e agrupa os endpoints por processo. A lista começa pelos servidores de desenvolvimento reconhecidos. Use **Aplicativos** para incluir outros programas ou **Todos** para incluir também os serviços do sistema. Uma porta completa encontra o listener em qualquer visualização. Um prefixo filtra as portas da visualização atual.

Use Ctrl+F para buscar e Esc para limpar a busca. A lista recebe as evidências em segundo plano. Se a consulta WMI falhar, o inspetor pode exibir apenas o executável, ou apenas o PID. O manifesto na pasta de trabalho permite associar um nome de projeto mesmo quando a raiz servida é desconhecida.

## Build e pacote

Execute na raiz do repositório com o SDK indicado em `global.json`.

~~~powershell
dotnet restore ./tests/Airlock.Tests --locked-mode
dotnet test ./tests/Airlock.Tests -c Release --no-restore
dotnet publish ./src/Airlock -c Release -r win-x64 --self-contained true --no-restore -o ./artifacts/Airlock-win-x64
Compress-Archive -Path ./artifacts/Airlock-win-x64 -DestinationPath ./artifacts/Airlock-win-x64.zip -Force
~~~

Extraia a pasta completa e abra `Airlock.exe` como usuário comum. O fluxo funcional foi validado no Windows 10 x64. No Windows 11, a versão portátil abriu em um notebook. A descoberta de portas e o encerramento de servidores ainda precisam de validação nessa plataforma.

## Conferência manual

1. Inicie as duas instâncias Vite do [roteiro de laboratório](../experiments/README.md). Busque `4624` e confira as portas 46241 e 46242. Selecione uma linha e aguarde duas atualizações com o cursor sobre outra.
2. Reduza a largura da janela. Confira o acesso aos detalhes e à ação pelo teclado, a rolagem e a legibilidade nos temas claro e escuro do Windows.
3. Abra a confirmação do servidor em 46241 e cancele. Verifique as duas portas. Repita e confirme o encerramento da instância descartável. Confira o retorno do terminal ao prompt e a permanência da segunda instância.
4. Reinicie o servidor da primeira porta, abra a confirmação, interrompa-o pelo terminal e inicie outro na mesma porta. Confirme o diálogo antigo. O novo listener deve continuar ativo.
5. Finalize as amostras restantes nos respectivos terminais.

[Critérios de encerramento](seguranca.md)
