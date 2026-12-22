# mouseDz 0.2.3 — instruções rápidas

Requer dois PCs Windows 10/11 x64, .NET Framework 4.8 e a mesma rede local confiável. Use a versão mais recente nos dois lados.

## Parear
1. No PC receptor: Receber neste PC → Copiar convite.
2. Envie o convite ao computador principal por um canal de confiança.
3. No principal: Colar convite → escolher o lado → Conectar.
4. No receptor: confirme a solicitação somente se acabou de iniciar a conexão no outro PC.
5. Atravesse a borda escolhida para controlar o receptor.

Não é mais necessário digitar IP ou trocar dois códigos. O convite inclui a identidade do receptor e os endereços disponíveis. Se a rede/IP mudar, gere e envie um novo convite.

Lembrar e reconectar automaticamente é opcional. Ative nos dois PCs para retomar o modo anterior ao abrir o aplicativo. Autorizações já concedidas ficam lembradas; Esquecer computadores autorizados remove o pareamento. Desconectar interrompe as tentativas na sessão atual.

## Iniciar com Windows e conectar sozinho
Faça o primeiro pareamento e marque Iniciar com o Windows nos dois computadores. A opção também ativa a reconexão automática. Ao entrar na conta do Windows, o aplicativo retoma o papel salvo e tenta novamente se a rede ainda não estiver pronta. Com pareamento salvo, abre na área de notificação.

O nome do computador é tentado além dos IPs do convite; a resolução depende da rede. Se nenhum endereço funcionar após uma mudança de rede, gere novo convite. Sem um pareamento inicial, não existe computador autorizado para conectar automaticamente. Não mova/apague o executável após ativar a inicialização; reative a opção se trocar de pasta.

## Colar ou abrir o convite
Use o campo COLE ABAIXO O CONVITE DO OUTRO COMPUTADOR. Ele aceita Colar convite, Ctrl+V e Shift+Insert e permanece disponível no modo receber. Ao carregar um convite válido do outro PC, o mouseDz sai da espera local para permitir conectar.

Copiar em um PC não faz o texto aparecer na área de transferência do outro. Envie por mensagem, ou salve um arquivo .mouseDz com Salvar convite em arquivo e leve-o ao outro PC para usar Abrir convite. O programa mostra orientações quando o clipboard está vazio, ocupado, contém texto inválido ou traz o convite do próprio PC.

## Voltar ao controle local
Ctrl+Alt+F12, atravessar a borda de entrada no receptor ou usar um dispositivo físico no receptor devolvem o controle. Fechar/desconectar tenta liberar as teclas/botões remotos.

## Se não conectar
- Deixe Receber neste PC ativo no receptor antes de conectar no principal.
- Ambos devem estar na mesma rede; redes de convidados podem isolar os computadores.
- Quando o Windows solicitar acesso, permita na rede privada confiável. O mouseDz não altera o firewall automaticamente.
- Porta usada: TCP 48765. Não a encaminhe no roteador.
- Verifique a confirmação de primeiro acesso no receptor.
- Se mudou de rede, copie um convite novo.
- Observe a mensagem de erro na janela; recusa de identidade não provoca conexão sem criptografia.

## Retomar após desligar e religar
Ative Iniciar com o Windows e reconexão automática nos dois PCs após o primeiro pareamento. Ao entrar na conta do Windows e a rede voltar, o computador principal tenta se reconectar a cada dez segundos. O receptor precisa estar ligado, com sua conta aberta e o mouseDz recebendo conexões. Se nome e IPs não forem mais alcançáveis após mudar de rede, gere um convite novo. Desconectar suspende as tentativas na sessão atual.

A versão 0.2.3 reduz escritas de rede e evita acumular movimentos antigos. Não há garantia de latência zero; a rede continua influenciando o atraso.

## Atualizações
O programa verifica as releases do repositório ao abrir e permite uma verificação manual em Buscar atualizações. Atualizações válidas são baixadas por HTTPS, verificadas com SHA-256 e instaladas quando o controle estiver livre. O aplicativo reabre e preserva os dados do usuário. Há cópia anterior e tentativa de recuperação se a interface nova não confirmar que abriu. Não execute o programa dentro do ZIP ou numa pasta sem permissão de gravação.

A 0.1.0 não tinha atualizador: quem a usa precisa baixar a 0.2.0 manualmente uma vez. A partir daí, as próximas releases publicadas são verificadas ao iniciar, incluindo prévias numéricas.

## Privacidade e limites
A chave privada é protegida pelo DPAPI do usuário em %LOCALAPPDATA%\mouseDz\identity.dpapi. Não compartilhe esse arquivo. O convite contém IPs locais e certificado público; compartilhe apenas com o computador que quer autorizar.

Sem arquivos/área de transferência, controle de UAC ou tela de bloqueio. Uma conexão por vez. Sem assinatura digital ou auditoria independente. Testes de rede local e atualização isolada passaram; o teste físico entre dois PCs ainda precisa ser realizado.
