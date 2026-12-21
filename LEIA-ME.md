# mouseDz 0.2.0 — instruções rápidas

Requer dois PCs Windows 10/11 x64, .NET Framework 4.8 e a mesma rede local confiável. Use a versão 0.2.0 nos dois lados.

## Parear
1. No PC receptor: Receber neste PC → Copiar convite.
2. Envie o convite ao computador principal por um canal de confiança.
3. No principal: Colar convite → escolher o lado → Conectar.
4. No receptor: confirme a solicitação somente se acabou de iniciar a conexão no outro PC.
5. Atravesse a borda escolhida para controlar o receptor.

Não é mais necessário digitar IP ou trocar dois códigos. O convite inclui a identidade do receptor e os endereços disponíveis. Se a rede/IP mudar, gere e envie um novo convite.

Lembrar e reconectar automaticamente é opcional. Ative nos dois PCs para retomar o modo anterior ao abrir o aplicativo. Autorizações já concedidas ficam lembradas; Esquecer computadores autorizados remove o pareamento. Desconectar interrompe as tentativas na sessão atual.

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

## Atualizações
O programa verifica as releases do repositório ao abrir e permite uma verificação manual em Buscar atualizações. Atualizações válidas são baixadas por HTTPS, verificadas com SHA-256 e instaladas quando o controle estiver livre. O aplicativo reabre e preserva os dados do usuário. Há cópia anterior e tentativa de recuperação se a interface nova não confirmar que abriu. Não execute o programa dentro do ZIP ou numa pasta sem permissão de gravação.

A 0.1.0 não tinha atualizador: quem a usa precisa baixar a 0.2.0 manualmente uma vez. A partir daí, as próximas releases publicadas são verificadas ao iniciar, incluindo prévias numéricas.

## Privacidade e limites
A chave privada é protegida pelo DPAPI do usuário em %LOCALAPPDATA%\mouseDz\identity.dpapi. Não compartilhe esse arquivo. O convite contém IPs locais e certificado público; compartilhe apenas com o computador que quer autorizar.

Sem arquivos/área de transferência, controle de UAC ou tela de bloqueio. Uma conexão por vez. Sem assinatura digital ou auditoria independente. Testes de rede local e atualização isolada passaram; o teste físico entre dois PCs ainda precisa ser realizado.
