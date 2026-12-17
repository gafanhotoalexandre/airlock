# Resultados no Windows 10 x64

Rodada de 26/11/2026, build 19045, conta comum, SDK 10.0.401, runtime .NET 10.0.12, Node 24.14.0 e Vite 8.3.4. Os nomes A e B identificam duas amostras distintas. As fixtures públicas reproduzem os cenários com projetos mínimos. As medições abaixo vêm das amostras originais.

| Ensaio | Observação registrada |
|---|---|
| E01 · Listeners | Um PID expôs duas portas IPv4 e uma IPv6. O mesmo número de porta apareceu em outra família e outro PID. O listener desapareceu após a saída. As duas enumerações medidas levaram 4,8 e 8,3 ms. |
| E02 · Metadados | Win32 identificou imagem e criação. Nas oito observações da sessão comum, WMI recuperou a linha de comando e a leitura do PEB recuperou o diretório. A primeira consulta WMI levou cerca de 167 ms e as demais, 51 a 78 ms. A sonda ficou abaixo de 2,4 ms. Em ambiente restrito houve negação de acesso. |
| E04 · Vite | A e B usavam a mesma tecnologia. O manifesto no diretório de trabalho distinguiu as duas associações. Com raiz absoluta explícita, o laboratório identificou A. Com raiz relativa, associou B corretamente. Quando a configuração redirecionou de A para B, a raiz efetiva ficou desconhecida. Uma atribuição errada introduzida no comparador foi marcada como falha mesmo com confiança provável. |
| E04 · Outros servidores | O Node genérico ficou sem projeto. A API ASP.NET Core expôs duas portas no mesmo PID; o assembly, o runtimeconfig e o projeto no layout de build sustentaram a identificação. No Angular, a linha de comando e um único target de serve sustentaram uma associação provável. |
| E03 · Hierarquia | Uma cadeia alcançou o executável do Codex. Outra mostrou o supervisor dotnet watch. A cadeia descreve os ancestrais observados e não identifica uma sessão ou instrução específica. |
| E05 · Encerramento | O laboratório confirmou a saída de duas instâncias descartáveis e a ausência imediata dos respectivos listeners. Os controles bloquearam outro usuário, horário de criação divergente e instância já encerrada. O supervisor observou a saída com código 1 e aguardou alteração de arquivo. |

O horário de criação e a imagem ainda podiam ser lidos depois da saída enquanto o pai mantinha um handle. Por isso o estado de execução é verificado separadamente. A sonda do diretório depende de layout interno do Windows e só foi avaliada para processos x64 nativos.

## Terminal integrado do VS Code

A coleta anterior ao encerramento registrou dois servidores Vite estáveis em loopback. A transcrição do laboratório confirmou separadamente a saída de cada servidor e a ausência imediata do listener correspondente.

Na conferência manual, os dois terminais retornaram ao prompt. A segunda aba manteve o PID do shell e registrou código de saída 1. A terceira aba permaneceu utilizável. Na primeira aba, a transcrição terminou antes de uma segunda leitura do PID e do código de saída.

A validação posterior pela interface confirmou o cancelamento sem efeito sobre os servidores, o encerramento isolado de uma das instâncias e a recusa do diálogo antigo após a troca do servidor na mesma porta. Esses resultados descrevem as instâncias ensaiadas. Os critérios atuais de produção estão em [segurança](../docs/seguranca.md).

[Reprodução](README.md)
