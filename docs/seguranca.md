# Critérios de encerramento

O botão de encerramento depende de evidência atual do servidor. O nome do projeto, o diretório de trabalho e a presença de um editor na hierarquia servem à inspeção.

| Listener observado | Decisão |
|---|---|
| Node com entrada absoluta do Vite instalado em `node_modules/vite/bin/vite.js` | Pode ser elegível. O manifesto deve identificar o pacote e declarar a entrada correspondente. A linha de comando deve ter a forma reconhecida de servidor de desenvolvimento. |
| `dotnet.exe` com caminho absoluto da DLL como primeiro argumento | Pode ser elegível quando o assembly existe no layout Debug do projeto correspondente e o runtimeconfig identifica ASP.NET Core. |
| Executável do próprio projeto (apphost) | Somente inspeção. Uma DLL homônima ao lado do executável permite descrever os arquivos encontrados. A linha de comando não comprova que esse executável carregou a DLL. |
| Angular, Node genérico, imagem desconhecida ou evidência insuficiente | Somente inspeção. |

O modo de inicialização importa pelo processo que efetivamente escuta. Abrir `Sample.Api.exe` ou iniciar pelo Visual Studio, `dotnet run` ou `dotnet watch` pode resultar em um apphost. Uma DLL relativa, o comando `dotnet exec` e uma saída Release também ficam restritos à inspeção. Os manifestos de produção têm limite de 1 MiB por arquivo.

## Entre a confirmação e a saída

O Airlock abre um handle para o PID selecionado, confere o horário nativo de criação, verifica se a instância está ativa, consulta o estado crítico e compara o usuário e a sessão com os do aplicativo. Em seguida, coleta novamente as evidências de desenvolvimento e compara o conjunto de endpoints. Uma leitura TCP incompleta bloqueia a ação.

O pedido de encerramento forçado e a espera pela saída usam o mesmo handle revalidado. O alvo é exclusivamente a instância selecionada. As tabelas IPv4 e IPv6 são lidas em sequência e os endpoints podem mudar entre a coleta e o pedido. A consulta posterior mostra o que estava em escuta naquele momento. Um supervisor pode iniciar outra instância.
