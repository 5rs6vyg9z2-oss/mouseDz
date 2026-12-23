# mouseDz

Mouse e teclado entre dois computadores Windows na rede local. Atravesse a borda do desktop para controlar o outro PC e use **Ctrl + Alt + F12** para voltar.

## Download

[![Baixar mouseDz.exe](https://img.shields.io/badge/Baixar-mouseDz.exe-139eaf?style=for-the-badge&logo=windows)](https://github.com/5rs6vyg9z2-oss/mouseDz/releases/download/v0.2.4/mouseDz.exe)

**[Baixar executável Windows x64](https://github.com/5rs6vyg9z2-oss/mouseDz/releases/download/v0.2.4/mouseDz.exe)** · [ZIP com instruções](https://github.com/5rs6vyg9z2-oss/mouseDz/releases/download/v0.2.4/mouseDz-0.2.4-windows-x64.zip)

**0.2.4 — prévia de testes.** Atualize os dois computadores para usar o novo pareamento. A versão 0.1.0 precisa ser substituída manualmente uma vez: ela ainda não tinha atualizador.

## Conectar sem digitar IP ou códigos longos nos dois lados

1. No computador que receberá o controle, clique em **Receber neste PC → Copiar convite**.
2. Envie esse convite ao computador principal por um canal de confiança.
3. No principal, clique em **Colar convite**, escolha direita/esquerda e clique **Conectar**.
4. No receptor, confirme **Autorizar computador** somente se você acabou de iniciar essa conexão.
5. Atravesse a borda escolhida para controlar o outro PC.

O campo do convite do outro PC e o botão Colar permanecem disponíveis mesmo após ativar Receber neste PC. Ctrl+V e Shift+Insert usam a mesma validação do botão. Ao carregar um convite válido, o modo de espera local é encerrado para permitir Conectar.

A área de transferência não é compartilhada entre computadores: envie o convite por mensagem ou use **Salvar convite em arquivo** no receptor e **Abrir convite** no principal. Textos enviados dentro de mensagens e caracteres invisíveis de formatação são tratados; conteúdo inválido ou convite do próprio PC mostra uma orientação.

O convite já inclui os IPs e a identidade do receptor. O programa tenta os endereços automaticamente e lembra os computadores autorizados. Se o IP do receptor mudar, gere um novo convite.

Marque **Lembrar e reconectar automaticamente** nos PCs para retomar o modo usado ao abrir o programa. **Desconectar** suspende as tentativas na sessão atual; **Esquecer computadores autorizados** remove os pareamentos e desativa a reconexão.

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
| `src/Program.cs` | Interface, identidade e transporte |
| `src/PacketQueue.cs` | Fila limitada de eventos de entrada |
| `src/Pairing.cs` | Convites e preferências |
| `src/InputBridge.cs` | Bordas e restauração de entrada |
| `src/StartupEntry.cs` | Inicialização na conta do Windows |
| `src/Updater.cs` | Verificação, instalação e recuperação de atualizações |
| `src/Tests.cs` | Testes locais |

Dados: `%LOCALAPPDATA%\mouseDz`. Não compartilhe `identity.dpapi` nem copie a identidade entre PCs. Instruções adicionais em [LEIA-ME.md](LEIA-ME.md). Licença [MIT](LICENSE).
