# mouseDz

Mouse, teclado, texto copiado e arquivos entre dois computadores Windows na rede local.

## Download

[![Baixar mouseDz.exe](https://img.shields.io/badge/Baixar-mouseDz.exe-139eaf?style=for-the-badge&logo=windows)](https://github.com/5rs6vyg9z2-oss/mouseDz/releases/download/v0.3.15/mouseDz.exe)

**[Baixar executável Windows x64](https://github.com/5rs6vyg9z2-oss/mouseDz/releases/download/v0.3.15/mouseDz.exe)** · [ZIP com instruções](https://github.com/5rs6vyg9z2-oss/mouseDz/releases/download/v0.3.15/mouseDz-0.3.15-windows-x64.zip)

**0.3.15 — prévia com suporte a vários PCs.** No PC que controla, cole um novo convite e clique em **Conectar outro PC**. Use a lista para escolher qual controlar e compartilhar. A 0.1.0 precisa de atualização manual uma vez; desde a 0.2.0, o programa verifica releases ao abrir.

## Conectar

1. No receptor: **Receber controle → Gerar convite e receber**.
2. Envie o convite por mensagem ou arquivo ao principal.
3. No principal: **Controlar outro PC → Colar convite** ou **Abrir arquivo → Conectar**.
4. Confirme o primeiro acesso no receptor. Depois, atravesse a borda escolhida para controlar o outro PC.

O pareamento e a identidade são preservados nas atualizações. Um campo editável, validação junto ao texto e Ctrl+V em qualquer aba facilitam a entrada do convite. A autorização inicial continua obrigatória.

## Movimento e passagem entre PCs

A 0.3.4 reduz a proteção inicial de retorno pela borda de 700 para 120 ms e posiciona o cursor mais perto da entrada. A fila circular usa memória fixa, sem criar um objeto por movimento; a leitura de entrada reutiliza um buffer. Cada deslocamento continua separado e na ordem, sem suavização artificial nem espera para formar lotes. Para sentir todas as melhorias, atualize ambos os PCs. A latência real depende da rede; Ethernet ou Wi-Fi com sinal estável ajudam.

## Copiar e colar texto

Abra **Compartilhar** nos dois PCs e ative **Sincronizar textos copiados entre os PCs**. Depois, copie normalmente com Ctrl+C em um computador e cole com Ctrl+V no outro. Funciona nos dois sentidos, inclusive para texto copiado em um aplicativo remoto enquanto o mouseDz o controla.

A opção vem desligada. Quando ativa, novos textos copiados são enviados automaticamente ao computador pareado e conectado. Pause antes de copiar dados que queira manter somente no PC local. Não envia histórico do clipboard, imagens nem caminhos de arquivos. Limite: 1 MB em UTF-8 por texto. Uma marca de origem evita retransmissão infinita do texto recebido.

A 0.3.5 repete operações quando o clipboard está ocupado, preserva o último texto recebido até conseguir aplicá-lo e permite recópias do mesmo texto após uma resposta. Ao desconectar ou desativar a opção, interrompe as tentativas. A aba Compartilhar mostra separadamente as permissões locais e remotas; elas são anunciadas novamente a cada 5 segundos. Conteúdo do clipboard não é gravado em logs nem em disco.

## Arrastar arquivos entre os PCs

Requer **0.3.6 nos dois PCs**, pareamento ativo e **Compartilhar → Permitir pedidos de recebimento de arquivos** ativado em cada destino. A aba mostra se a extensão de arraste é compatível; PCs antigos continuam com texto e envio pelo botão.

1. Usando o mouse do PC principal, pegue **um arquivo local** e arraste até a borda configurada para o outro PC.
2. Uma faixa verde aparece. **Mantenha o botão pressionado** enquanto o arquivo é preparado. Mover de volta para fora da faixa cancela a preparação.
3. Quando o cursor atravessar, solte o arquivo na área de trabalho ou numa pasta do Explorador do outro PC.
4. Para trazer um arquivo de volta, continue usando o mesmo mouse no PC remoto e arraste até a borda de retorno.

É uma **cópia**: o original é preservado. Escape cancela o arraste nativo; Ctrl+Alt+F12 devolve o controle e cancela uma passagem em andamento. Soltar antes de atravessar cancela o envio. Um arquivo por vez, até **1 GB**; compacte pastas e seleções múltiplas em ZIP. Caminhos de rede e objetos virtuais de aplicativos não são aceitos nesta versão.

O arquivo é verificado antes de iniciar o arraste no destino. Arquivos grandes precisam ser preparados pela rede antes de o cursor atravessar; isso pode levar tempo. O mouse continua com seu canal TLS separado, sem aguardar dados do arquivo. Envios de arquivo usam threads de prioridade menor e limite de **8 MiB/s**, além de filas limitadas. Isso reduz concorrência; não garante latência zero em redes congestionadas.

O receptor prepara arquivos em `%LOCALAPPDATA%\mouseDz\drag-staging`. Cache limitado a 2 GB e 128 pastas; arquivos com mais de 24 horas são limpos ao preparar outro arraste. Cancelamentos descartam a preparação. Depois de soltar, o Windows trata a cópia e eventuais conflitos de nomes no destino. O mouseDz não executa o arquivo.

## Transferir arquivos

1. No receptor, ative **Compartilhar → Permitir pedidos de recebimento de arquivos**.
2. No remetente, clique **Enviar arquivo** e selecione um arquivo.
3. O receptor escolhe onde salvar ou cancela o pedido.
4. Aguarde a confirmação de conclusão. **Cancelar transferência** interrompe o envio/recebimento em andamento.

Até **1 GB por arquivo**, um envio por vez em cada PC. O arquivo é transmitido em blocos, com memória limitada, pelo canal TLS separado. O receptor verifica tamanho, sequência e SHA-256 antes de disponibilizá-lo. Arquivos existentes são preservados: um nome alternativo é escolhido. Cancelamento, desconexão ou falha de integridade descartam o temporário. Arquivos não são abertos ou executados automaticamente.

Arquivos são enviados pelo botão, não pelo Ctrl+C do Explorador. Pastas devem ser compactadas primeiro. O fluxo de arquivos tem limitação de ritmo para reduzir concorrência com o controle; a rede ainda influencia a latência.

## Iniciar e reconectar com Windows

Na primeira execução da 0.3.2, inclusive após atualização, a inicialização com o Windows e a reconexão são ativadas para a conta atual. O pareamento, o papel de cada PC e as permissões de compartilhamento são preservados. Você pode desativar essas opções depois; sua escolha será mantida nas próximas execuções e atualizações. Se o Windows impedir a configuração, o programa mostra o erro e tenta novamente na próxima abertura.

Após o primeiro pareamento, marque **Preferências → Iniciar com o Windows** nos dois PCs. Isso também ativa a reconexão automática. A retomada acontece após entrar na conta e a rede estar disponível. **Desconectar** suspende as tentativas na sessão atual. **Esquecer computadores autorizados** remove o pareamento.

O programa guarda até oito IPs que passaram pela autenticação e tenta também o nome do receptor. Com a 0.3.1 nos dois PCs, procura automaticamente o receptor na rede local quando o IP muda. A descoberta não autoriza outro computador: a identidade salva continua sendo verificada. Um convite em edição não substitui o destino salvo das tentativas automáticas. Não mova ou apague o executável após ativar a inicialização; reative a opção se trocar de pasta.

## Rede e atualizações

- Windows 10/11 x64 e .NET Framework 4.8.
- Mesma rede local confiável. Redes de convidados podem isolar os PCs.
- TCP **48765** para controle, **48766** para compartilhamento e UDP **48767** no receptor para descoberta local. Se usa regras de porta manuais, permita as três no receptor. O programa não altera o firewall automaticamente; não encaminhe essas portas no roteador.
- TLS 1.2 e certificados dos computadores pareados em ambos os canais. O compartilhamento só é iniciado após autenticação do canal de controle.
- Identidade privada protegida por DPAPI do usuário do Windows.

As releases numéricas deste repositório, incluindo prévias, são verificadas ao abrir e automaticamente a cada 15 minutos enquanto o programa estiver aberto, inclusive minimizado na bandeja. O botão **Preferências → Buscar atualizações** continua disponível. Ao abrir, uma segunda consulta cobre releases ainda não visíveis. Falhas temporárias geram novas tentativas, respeitando o prazo do GitHub. O download e a instalação são automáticos; o aplicativo reinicia sozinho para aplicar a versão. Download HTTPS e SHA-256 do GitHub são exigidos. Instalação aguarda o controle e transferências ficarem livres, preserva dados e guarda a versão anterior para recuperação. O executável deve estar numa pasta gravável pelo usuário.

## Testes e desenvolvimento

```powershell
.\build.ps1
$p = Start-Process .\mouseDz.exe -ArgumentList '--self-test' -PassThru -Wait
Get-Content .\test-results.txt
if ($p.ExitCode -ne 0) { throw 'Falha nos testes' }
```

Compila com o C# do .NET Framework instalado no Windows, sem pacotes externos. A suíte cobre protocolo, TLS mútuo, reconexão, convites, clipboard, envio real de arquivo em loopback, integridade, recusa, cancelamento e limpeza de temporários. Os testes não substituem a validação da sua rede e das máquinas físicas.

| Arquivo | Responsabilidade |
|---|---|
| `src/Program.cs` | Fluxo, identidade e transporte de entrada |
| `src/Interface.cs` | Interface preta, verde e violeta |
| `src/Pairing.cs` | Convites e preferências |
| `src/InputBridge.cs`, `src/PacketQueue.cs` | Controle e fila de entrada |
| `src/SharingProtocol.cs` | Mensagens, validação e gravação transacional |
| `src/SharingLink.cs`, `src/SharingSession.cs` | Canal TLS e transferência |
| `src/SharingUI.cs` | Clipboard e interface de compartilhamento |
| `src/NativeDrag.cs`, `src/DragProtocol.cs` | Arraste nativo, passagem e cache restrito |
| `src/Updater.cs`, `src/StartupEntry.cs` | Atualizações e inicialização |
| `src/Tests.cs`, `src/SharingTests.cs` | Testes locais |

Sem serviço de sistema: UAC, tela de bloqueio e janelas elevadas não são controlados. Uma sessão pareada por vez. Sem assinatura digital ou auditoria independente. Dados em `%LOCALAPPDATA%\mouseDz`; nunca compartilhe `identity.dpapi`.

[Instruções](LEIA-ME.md) · [Segurança](SECURITY.md) · [MIT](LICENSE)
