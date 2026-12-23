# mouseDz

Mouse e teclado entre dois computadores Windows na rede local. Atravesse a borda do desktop para controlar o outro PC e use **Ctrl + Alt + F12** para voltar.

## Download

[![Baixar mouseDz.exe](https://img.shields.io/badge/Baixar-mouseDz.exe-139eaf?style=for-the-badge&logo=windows)](https://github.com/5rs6vyg9z2-oss/mouseDz/releases/download/v0.2.5/mouseDz.exe)

**[Baixar executável Windows x64](https://github.com/5rs6vyg9z2-oss/mouseDz/releases/download/v0.2.5/mouseDz.exe)** · [ZIP com instruções](https://github.com/5rs6vyg9z2-oss/mouseDz/releases/download/v0.2.5/mouseDz-0.2.5-windows-x64.zip)

**0.2.5 — prévia de testes.** Atualize os dois computadores para usar o novo pareamento. A versão 0.1.0 precisa ser substituída manualmente uma vez: ela ainda não tinha atualizador.

## Conectar

A interface tem três abas: **Controlar outro PC**, **Receber controle** e **Preferências**, com tema preto, verde e violeta.

1. No computador receptor, abra **Receber controle** e clique **Gerar convite e receber**.
2. Use **Copiar convite** para enviá-lo por mensagem ao principal, ou **Salvar arquivo** para compartilhar um `.mouseDz`.
3. No computador principal, abra **Controlar outro PC** e use **Colar convite**, **Ctrl+V** ou **Abrir arquivo**.
4. Confira o nome reconhecido, escolha o lado e clique **Conectar**. Confirme o primeiro acesso no receptor.

Há apenas um campo editável de convite. O texto colado sempre aparece, inclusive se for inválido; a orientação fica logo abaixo. O aplicativo não apaga a entrada nem encerra uma conexão enquanto você edita. Um convite do próprio PC é identificado e não permite conexão.

Ctrl+V também funciona fora do campo: abre a aba de controle e carrega o convite. O menu de contexto e Shift+Insert usam o mesmo fluxo. Texto com formatação, quebras de linha, caracteres invisíveis, URL escapada, conteúdo HTML e arquivos `.mouseDz` copiados do Explorador são tratados. A leitura do clipboard acontece em segundo plano, com tentativas limitadas se estiver ocupado; resultados antigos não substituem uma edição mais recente.

A área de transferência não é sincronizada entre PCs. Copiar em um computador não faz o convite aparecer no outro: envie a mensagem ou leve o arquivo. Nenhum convite é enviado a um serviço externo pelo mouseDz.

O convite inclui a identidade e os endereços do receptor. Computadores autorizados ficam lembrados; a autorização do primeiro acesso permanece obrigatória. Se o IP e o nome não forem mais alcançáveis após mudar de rede, gere um convite novo.

## Iniciar e conectar com o Windows

Após o primeiro pareamento, marque **Iniciar com o Windows** nos dois PCs. Essa opção também ativa **Lembrar e reconectar automaticamente**. O aplicativo retoma o papel salvo (receber ou controlar), espera a rede ficar disponível e abre na área de notificação quando já há pareamento. Não é necessário abrir a janela nem autorizar novamente o mesmo computador.

A inicialização ocorre após entrar na conta do Windows, sem serviço de administrador. O nome do receptor é tentado como alternativa aos IPs salvos; depende da resolução de nomes da rede. Se nem o nome nem os IPs forem alcançáveis, será preciso gerar um novo convite. Não mova ou exclua o executável depois de ativar a opção; se mudar de pasta, reative-a no novo local. Para desativar, desmarque a opção no programa.

## Atualizações

A partir da 0.2.0, o programa consulta as releases deste repositório a cada inicialização. Uma nova versão numérica publicada, incluindo prévias, é baixada por HTTPS e conferida pelo hash SHA-256 informado pelo GitHub. Sem hash válido, nada é instalado.

A instalação aguarda o controle de entrada ficar livre, substitui o executável e reabre o aplicativo. Configurações e identidades ficam na pasta de dados do usuário e são preservadas. O instalador guarda uma cópia anterior e tenta restaurá-la se a nova interface não confirmar a abertura. Falhas não impedem o uso da versão instalada; uma tentativa malsucedida da mesma versão entra em espera por 24 horas.

**Buscar atualizações** permite verificar novamente sem reiniciar. O executável precisa estar em uma pasta gravável pelo usuário. Não coloque o programa dentro do ZIP nem em uma pasta de sistema.

## Fluidez e retomada da conexão

O transporte envia cada mensagem em uma única escrita e agrupa apenas dados já na fila, sem introduzir espera para formar lotes. Todos os deslocamentos individuais, cliques, teclas e eventos da roda preservam sua ordem. Agrupar escritas não soma deltas, para não alterar a aceleração aplicada pelo Windows. A fila é limitada e devolver o controle descarta entradas antigas. O protocolo permanece compatível com as versões 0.2 anteriores.

Com Iniciar com o Windows e reconexão automática ativos nos dois PCs, o pareamento salvo é retomado após entrar na conta e a rede estar disponível. Uma interrupção durante a autenticação permite nova tentativa; identidade diferente continua sendo recusada. Tentativas ocorrem a cada dez segundos quando não há conexão. Uma perda silenciosa pode levar até o timeout de leitura, além da próxima tentativa, para ser percebida.

Não há garantia de latência zero. Os testes de reconexão foram locais, sem reiniciar fisicamente os computadores; a fluidez real depende da rede e precisa ser medida entre as máquinas.

## Requisitos e funcionamento

- Windows 10/11 x64, .NET Framework 4.8 e rede local confiável.
- TCP 48765 permitido no receptor. O programa não modifica o firewall; se o Windows solicitar, permita somente na rede privada confiável.
- TLS 1.2, identidade do receptor fixada pelo convite e autorização explícita do certificado do controlador no primeiro acesso.
- Identidade privada protegida pelo DPAPI do usuário do Windows.
- Mouse, teclado, roda e botões laterais; fila limitada, mensagens validadas, heartbeat e timeout.

**Ctrl + Alt + F12**, a borda de retorno ou entrada física no receptor devolvem o controle. Ao desconectar, o programa tenta liberar teclas/botões remotos. Minimizar mantém o aplicativo na área de notificação; use **Sair** para encerrar.

## Limitações

Uma conexão e um sentido de controle por sessão. Sem área de transferência/arquivos, descoberta automática na rede ou serviço de sistema. Não controla tela de bloqueio, UAC e aplicativos elevados. IPs alterados exigem novo convite. Arranjos com espaços entre monitores, escalas e layouts de teclado diferentes precisam de validação adicional. Esta prévia não tem assinatura digital nem auditoria independente; o teste físico entre dois PCs ainda está pendente.

## Compilar e testar

```powershell
.\build.ps1
$p = Start-Process .\mouseDz.exe -ArgumentList '--self-test' -PassThru -Wait
Get-Content .\test-results.txt
if ($p.ExitCode -ne 0) { throw 'Falha nos testes' }
```

Compilação com o C# do .NET Framework do Windows, sem pacotes externos. Os testes cobrem protocolo, ABI Win32, convite, TLS local, autorização/recusa inicial e regras de atualização. A substituição e abertura da nova versão também foram verificadas em uma pasta isolada.

| Arquivo | Responsabilidade |
|---|---|
| `src/Program.cs` | Fluxo, identidade e transporte |
| `src/Interface.cs` | Layout e tema visual |
| `src/InvitationClipboard.cs` | Entrada de convite e leitura do clipboard |
| `src/PacketQueue.cs` | Fila limitada de eventos de entrada |
| `src/Pairing.cs` | Convites e preferências |
| `src/InputBridge.cs` | Bordas e restauração de entrada |
| `src/StartupEntry.cs` | Inicialização na conta do Windows |
| `src/Updater.cs` | Verificação, instalação e recuperação de atualizações |
| `src/Tests.cs` | Testes locais |

Dados: `%LOCALAPPDATA%\mouseDz`. Não compartilhe `identity.dpapi` nem copie a identidade entre PCs. Instruções adicionais em [LEIA-ME.md](LEIA-ME.md). Licença [MIT](LICENSE).
