# Estado do mouseDz

A candidata Java 0.4.3 está preparada em uma worktree de release a partir de `95127be`. Ela reúne a correção da auditoria v6 e a otimização do parser de convites. Veja [as notas da candidata](RELEASE-0.4.3.md). A instalação em uso segue na versão anterior.

## Referência atual

- Repositório: https://github.com/5rs6vyg9z2-oss/mouseDz
- Branch principal: `main`, com o MouseDZ Java.
- Edição principal: [Java 0.4.2](https://github.com/5rs6vyg9z2-oss/mouseDz/releases/tag/v0.4.2), compilada de `953fe59`.
- Edição legada: [C# 0.3.15](https://github.com/5rs6vyg9z2-oss/mouseDz/releases/tag/v0.3.15), preservada em `legacy/csharp`.
- Notebook: Java 0.4.2 baixada do GitHub, instalada e reaberta automaticamente pelo atualizador corrigido. SHA-256 e identidade do perfil conferidos. C# continua desinstalado.

## O que está implementado

- Mouse e teclado entre dois PCs Windows na rede local, com passagem pela borda configurada e Ctrl+Alt+F12 para devolver o controle.
- Pareamento inicial por convite, confirmação do receptor e TLS mútuo com certificados fixados. Identidade privada protegida por DPAPI.
- Reconexão, IPs autenticados salvos e descoberta UDP da identidade pareada quando o endereço muda.
- Inicialização por usuário com Windows; migração única desde 0.3.2 ativa inicialização/reconexão e respeita desativações posteriores.
- Atualizações ao abrir e a cada 15 minutos, com HTTPS/SHA-256, aplicação quando livre, backup e preservação do pareamento.
- Texto Unicode bidirecional, até 1 MB, com opt-in nos dois lados, marca antieco, repetição em clipboard ocupado e recuperação de notificações perdidas.
- Arquivos pelo botão Enviar arquivo, até 1 GB, destino escolhido no receptor, blocos limitados e conferência de tamanho/sequência/SHA-256. Cancelamentos removem temporários.
- Arraste nativo desde 0.3.6: um arquivo local por vez, faixa verde na borda, preparação verificada antes da passagem e soltura no outro PC. Volta usando o mesmo mouse do principal. Apenas cópia; original preservado.
- Arraste requer 0.3.6 ou superior nos dois PCs e recebimento permitido. Pastas/múltiplos arquivos precisam de ZIP; caminhos de rede/objetos virtuais não são suportados.
- Cache de arraste privado limitado a 2 GB/128 pastas, com limpeza oportunista após 24 h. Arquivos grandes podem exigir espera de preparação na borda.

## Alterações recentes

- 0.3.5: recuperação do clipboard ocupado, recópia do mesmo texto, cancelamento de tentativas e indicação de permissões locais/remotas.
- 0.3.6: arraste nativo, negociação compatível com clientes antigos, preparação privada e coordenação de soltura/cancelamento. Canal do mouse separado.
- 0.3.7 (`bf1e272`): eventos de entrada ainda em trânsito após retornar são descartados até a próxima entrada explícita, em vez de derrubar a conexão. Removida espera fixa de 120 ms na borda.
- 0.3.8 (`0ca1f86`): teto de arquivos de 2 para 4 MiB/s; mantidas filas pequenas e prioridade menor dos trabalhadores de arquivos. Ganho efetivo na rede real ainda não medido.

- 0.3.9 (85a1365): limite de arquivos elevado para 8 MiB/s por trabalho remoto integrado. Testes dessa etapa não foram observados nesta sessão.
- 0.3.10 (0b177d9): ajustes de suavização da janela, cantos arredondados e interface de compartilhamento. Publicação confirmada no GitHub; instalação física não verificada nesta sessão.

## Evidências confirmadas

- 0.3.8: 182 verificações automáticas locais aprovadas e GitHub Actions aprovado antes da publicação.
- Teste local com cópia de 4 MiB: 200 mensagens de controle retornaram em ordem; média 0,16 ms, p95 0,24 ms, máximo 0,98 ms. São números de transporte TLS em loopback, não de atraso visual entre máquinas físicas.
- Na implementação 0.3.6, testes interativos locais de OLE confirmaram cópia com bytes iguais, original preservado e cancelamento. Um teste OLE sem interação ficou aguardando entrada: foi encerrado e retirado da suíte automática; teste interativo foi realizado separadamente.
- Em observação anterior entre desktop/notebook, rede perto de 2 ms sem perda em 100 medições. O usuário inicialmente confirmou fluidez, mas depois relatou bloqueio na volta imediata; isso motivou a 0.3.7.
- Usuário confirmou que texto de teste chegou ao notebook. Retorno com texto diferente não foi confirmado conclusivamente.

## Instalação por computador — último estado conhecido

| Computador | Estado confirmado | O que não está confirmado |
|---|---|---|
| Desktop original | 0.3.7 instalada; startup, reconexão e opções de compartilhamento haviam sido confirmadas ativadas nas verificações anteriores | Instalação posterior da 0.3.8 pela atualização automática |
| Notebook | Atualização automática de 0.3.12 para 0.3.13, confirmada pela janela, registro do atualizador e SHA-256 | Teste com vários PCs físicos |
| Novo computador de trabalho | Nenhuma instalação ou clonagem confirmada neste registro | Caminho local, versão, configuração e conectividade |

Não use esta tabela como prova do estado atual: inspecione o PC onde estiver trabalhando. Os caminhos locais podem variar; clone o repositório numa pasta independente do DZ Island.

## Próximas validações

1. Confirmar 0.3.10 ou superior nos dois PCs e recebimento permitido nos destinos.
2. Testar repetidamente ida e volta do cursor, incluindo retorno imediato ao notebook após voltar ao desktop.
3. Confirmar textos diferentes nos dois sentidos.
4. Arrastar um arquivo pequeno nos dois sentidos; conferir cópia, original, Escape e soltura antecipada.
5. Medir velocidade efetiva de arquivo maior e observar o cursor durante a transferência.
6. Corrigir qualquer falha física encontrada antes de declarar esses fluxos totalmente validados. Não interpretar os testes locais como confirmação entre os aparelhos reais.

## Mapa do código

- Program.cs / Interface.cs: fluxo e interface.
- InputBridge.cs / PacketQueue.cs: hooks, bordas e fila fixa de entrada.
- Pairing.cs / PeerDiscovery.cs: preferências, convites e descoberta.
- StartupEntry.cs / Updater.cs / UpdatePolling.cs: inicialização e atualização.
- SharingProtocol.cs / SharingLink.cs / SharingSession.cs: transporte e transferência.
- SharingUI.cs / ClipboardAccess.cs: clipboard e opções.
- NativeDrag.cs / DragProtocol.cs: arraste, preparação e coordenação.
- Tests.cs / SharingTests.cs / DiscoveryTests.cs: suíte automática.

## Trabalho em andamento

O Java 0.4.2 adiciona nova consulta logo após a abertura, recuperação de falhas temporárias, respeito ao prazo da API do GitHub e registros locais de consulta e instalação. A falha histórica não deixou diagnóstico. A versão antiga voltou a baixar e instalar a 0.4.1 pelo GitHub quando testada posteriormente em perfil isolado. No teste real da correção, a primeira consulta não encontrou a 0.4.2. A nova tentativa baixou a release, instalou, reabriu e confirmou o perfil preservado.

O Java 0.4.1 inclui o ícone verde e preto, o mascote animado e os novos cartões, bordas, botões e campos. A prévia visual foi conferida no notebook com perfil isolado. A edição C# 0.3.15 inclui o ícone e o mascote animado.

Em `main`, `src/mousedz` e `build.ps1` constituem o aplicativo principal. A suíte de interoperabilidade usa uma contraparte C# de teste, compilada da revisão fixa do histórico. O pacote Java usa um canal de atualização separado.

O script `test-interop.ps1` passou nos dois sentidos em loopback, com convites gerados por uma linguagem e lidos pela outra e troca de pacotes entre Java e o código de conexão C# original. A prova usa certificados gerados para o teste e não injeta eventos no Windows.

A prévia Java agora possui janela Swing inspirada no tema Jade, hooks Windows via JNA, seleção entre PCs, bandeja, preferências, descoberta, reconexão e canal de compartilhamento para texto e arquivos. O aplicativo Java é distribuído para teste como JAR com dependências Java/JNA. O C# original é usado pelo teste de interoperabilidade.

No notebook, a janela Java abriu com perfil isolado e hooks registrados. A suíte de loopback passou para identidade DPAPI de teste, convites, pacotes de mouse e teclado, texto, arquivos com comparação byte a byte, descoberta e protocolo de arraste com C#. O arraste pela borda prepara um único arquivo e usa o OLE do Windows no destino. A soltura no Explorador ainda não foi validada em máquinas físicas.

O atualizador Java validou a troca de 0.4.0 para 0.4.1 em perfil isolado, recusou hash incorreto, preservou a identidade e reabriu a janela. O [CI Windows da 0.4.0](https://github.com/5rs6vyg9z2-oss/mouseDz/actions/runs/52755447118) passou e o SHA-256 do ZIP público foi conferido.

Na versão 0.3.12, o MouseDZ mantém dois PCs autenticados e permite selecionar qual controla. A barra de título e o nome na lateral foram ajustados. O cenário foi verificado em loopback no notebook, com 186 verificações aprovadas. Falta testar entre computadores físicos. A release 0.3.12 está publicada e foi aberta no notebook.

0.3.13: redirecionamentos HTTPS validados em cada etapa e testes com perfil temporário. A atualização automática em perfil isolado aplicou a troca de versão, reabriu o app e preservou as preferências. Release publicada e atualização real confirmada no notebook depois da liberação do limite público da API do GitHub.
