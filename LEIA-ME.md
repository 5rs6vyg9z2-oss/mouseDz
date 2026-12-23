# mouseDz 0.3.0 — instruções rápidas

## Parear os PCs
No receptor: Receber controle → Gerar convite e receber → Copiar convite ou Salvar arquivo.
No principal: Controlar outro PC → Colar convite ou Abrir arquivo → escolher lado → Conectar.
Confirme o primeiro acesso no receptor. Ctrl+V funciona em qualquer aba e mantém texto inválido visível para correção.

## Texto entre computadores
Atualize os dois PCs para 0.3.0 ou superior. Na aba Compartilhar dos dois, ative Sincronizar textos copiados entre os PCs. Copie com Ctrl+C e cole no outro normalmente. O recurso é bidirecional e não retransmite o texto recebido em loop.

A opção vem desligada. Novos textos copiados serão enviados automaticamente ao PC pareado conectado quando habilitada nos dois lados. Pause para manter uma cópia somente local. Até 1 MB de texto UTF-8 por cópia; sem imagens, histórico ou caminhos de arquivos.

## Arquivos
No receptor, ative Permitir pedidos de recebimento de arquivos na aba Compartilhar. No remetente, Enviar arquivo. O receptor escolhe um destino ou cancela. Aguarde a confirmação. Cancelar transferência interrompe o trabalho em andamento.

Até 1 GB por arquivo, um envio por vez por PC. Use ZIP para pastas. Copiar arquivos no Explorador não os transmite automaticamente; use o botão. O destino recebe um temporário e só disponibiliza o arquivo depois de conferir tamanho, sequência e SHA-256. Um nome alternativo evita substituir arquivos existentes. Arquivos recebidos não são executados automaticamente. Falha, cancelamento e desconexão removem o temporário.

## Inicialização e reconexão
Em Preferências, Iniciar com o Windows e Reconectar automaticamente retomam o papel salvo após entrar na conta. Configure nos dois lados depois do primeiro pareamento. O nome e os IPs são tentados; mudanças de rede podem exigir novo convite. Não mova o executável após ativar a inicialização; reative se trocar de pasta.

## Se não funcionar
Os dois PCs precisam estar ligados, na mesma rede e com o mouseDz aberto. O receptor precisa estar recebendo conexões. Compartilhamento requer a versão 0.3.0 nos dois e as permissões correspondentes ativadas. TCP 48765 controla o mouse; TCP 48766 leva texto/arquivos. Permita o aplicativo somente na rede privada confiável, quando o Windows solicitar. Regras manuais por porta devem incluir ambas. Não encaminhe as portas no roteador.

## Atualizações e dados
O aplicativo consulta releases ao abrir. Também existe Preferências → Buscar atualizações. A instalação aguarda controle e transferências ficarem livres, verifica o download e preserva pareamento e configurações. A 0.1.0 precisa de uma atualização manual uma vez.

Identidade privada em %LOCALAPPDATA%\mouseDz\identity.dpapi, protegida pelo DPAPI. Não compartilhe nem copie entre PCs. Sem controle de UAC/tela de bloqueio, assinatura digital ou auditoria independente. Testes em loopback não medem a latência real entre seus computadores.
