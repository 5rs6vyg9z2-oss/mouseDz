# mouseDz 0.1.0 — versão inicial de testes

Executável: mouseDz.exe. Projeto independente do DZ Island.
Requisitos: dois PCs Windows 10/11 x64, .NET Framework 4.8 e a mesma rede local.

## Testar com dois computadores
1. Copie o ZIP mouseDz-0.1.0-windows-x64.zip para o outro PC e extraia tudo antes de abrir.
2. Abra mouseDz.exe em ambos. Cada computador gera sua própria identidade; não copie a pasta %LOCALAPPDATA%\mouseDz entre PCs.
3. Em cada janela, use Copiar e cole o código no campo Código do OUTRO computador do outro PC. Confira os códigos por um canal de confiança. O código identifica o certificado; não é uma senha.
4. No notebook/PC que receberá o controle, clique Receber neste PC. A mensagem informa os IPs locais.
5. No computador principal, informe o IP do receptor, escolha direita/esquerda e clique Conectar e controlar.
6. Após a confirmação da conexão, atravesse a borda escolhida do desktop. Mouse, roda, botões e teclado passam a controlar o outro PC.
7. Para retornar, atravesse a borda de entrada do receptor ou pressione Ctrl+Alt+F12. Movimentar um mouse físico ou usar o teclado no receptor também encerra o controle remoto.
8. Desconectar ou fechar o aplicativo libera as teclas/botões remotos. Minimizar mantém o aplicativo na área de notificação; Sair encerra.

O Windows poderá solicitar permissão de rede. Permita somente em rede privada confiável. O programa recebe TCP na porta 48765 quando você clica Receber; não altera o firewall automaticamente. Não encaminhe essa porta no roteador.

## Estado e limites desta versão
- TLS 1.2 via SslStream/Windows, com verificação do certificado de ambos os PCs pelo código SHA-256 conferido manualmente.
- Identidade privada protegida com DPAPI do usuário em %LOCALAPPDATA%\mouseDz\identity.dpapi. Não compartilhe esse arquivo.
- Fila de envio limitada, mensagens com tamanho fixo e limites de valores, heartbeat e timeout para falhas de rede.
- Sem sincronização de área de transferência/arquivos, descoberta automática, reconexão automática ou inicialização com Windows.
- Controle unidirecional por sessão: um PC controla, outro recebe. Para inverter, desconecte e troque os papéis.
- Bordas calculadas pelo retângulo do desktop virtual. Arranjos com espaços entre monitores e diferenças de escala ainda precisam de validação física.
- Não controla tela de bloqueio, UAC ou aplicativos elevados. Não há serviço com privilégios de administrador.
- Protótipo funcional para testes, ainda sem auditoria independente, assinatura digital ou teste físico entre dois PCs.
- Falhas de certificado não acionam alternativa sem criptografia. Se a identidade for apagada, é preciso trocar os códigos novamente.

## Código e compilação
src/Program.cs: interface, identidade e conexão autenticada.
src/InputBridge.cs: passagem de bordas, encaminhamento e restauração de entrada.
src/Tests.cs: protocolo, ABI Win32 e teste TLS em loopback.
build.ps1: compila localmente com o compilador do .NET Framework do Windows.

Execute build.ps1 para compilar. Execute mouseDz.exe --self-test para gerar test-results.txt.
Os testes locais passaram (14 verificações). O teste físico entre seus computadores é a próxima validação.
