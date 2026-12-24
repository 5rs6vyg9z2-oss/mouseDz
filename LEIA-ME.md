# mouseDz 0.3.10 — instruções rápidas

## Parear os PCs
No receptor: Receber controle → Gerar convite e receber → Copiar convite ou Salvar arquivo.
No principal: Controlar outro PC → Colar convite ou Abrir arquivo → escolher lado → Conectar.
Confirme o primeiro acesso no receptor. Ctrl+V funciona em qualquer aba e mantém texto inválido visível para correção.

## Texto entre computadores
Atualize os dois PCs para 0.3.0 ou superior. Na aba Compartilhar dos dois, ative Sincronizar textos copiados entre os PCs. Copie com Ctrl+C e cole no outro normalmente. O recurso é bidirecional e não retransmite o texto recebido em loop.

A opção vem desligada. Novos textos copiados serão enviados automaticamente ao PC pareado conectado quando habilitada nos dois lados. Pause para manter uma cópia somente local. Até 1 MB de texto UTF-8 por cópia; sem imagens, histórico ou caminhos de arquivos.

## Arrastar entre telas
Atualize os dois PCs para 0.3.6 e permita recebimento de arquivos na aba Compartilhar dos dois. Com o mesmo mouse do principal, arraste um arquivo local até a faixa verde da borda configurada. Mantenha o botão pressionado até o cursor atravessar; depois solte na área de trabalho ou numa pasta do outro PC. Para voltar, pegue um arquivo no PC remoto e arraste pela borda de retorno.

Original preservado. Escape cancela; mover para fora da faixa cancela a preparação; soltar antes de atravessar não transfere. Um arquivo por vez, até 1 GB. Use ZIP para pastas ou vários arquivos. O arquivo precisa ser preparado pela rede antes da passagem; quanto maior, maior a espera. A cópia usa canal separado, filas limitadas e até 8 MiB/s para reduzir interferência com o mouse.

## Arquivos
No receptor, ative Permitir pedidos de recebimento de arquivos na aba Compartilhar. No remetente, Enviar arquivo. O receptor escolhe um destino ou cancela. Aguarde a confirmação. Cancelar transferência interrompe o trabalho em andamento.

Até 1 GB por arquivo, um envio por vez por PC. Use ZIP para pastas. Copiar arquivos no Explorador não os transmite automaticamente; use o botão. O destino recebe um temporário e só disponibiliza o arquivo depois de conferir tamanho, sequência e SHA-256. Um nome alternativo evita substituir arquivos existentes. Arquivos recebidos não são executados automaticamente. Falha, cancelamento e desconexão removem o temporário.

## Inicialização e reconexão
A 0.3.2 ativa inicialização e reconexão na primeira abertura, inclusive após atualização, sem apagar o pareamento. Você pode desativá-las depois; essa escolha será preservada. Aplica-se a cada PC quando ele executar a nova versão, para a conta atual.

Em Preferências, Iniciar com o Windows e Reconectar automaticamente retomam o papel salvo após entrar na conta. Configure nos dois lados depois do primeiro pareamento. São guardados até oito IPs autenticados, além do nome. Na 0.3.1 nos dois PCs, a descoberta local procura o receptor mesmo depois de uma mudança de IP. Se o PC estiver desligado ou a rede ainda não estiver pronta, as tentativas continuam. Redes isoladas ou firewall podem impedir a descoberta; uma identidade nova exige novo pareamento. Não mova o executável após ativar a inicialização; reative se trocar de pasta.

## Se não funcionar
Os dois PCs precisam estar ligados, na mesma rede e com o mouseDz aberto. O receptor precisa estar recebendo conexões. Compartilhamento requer a versão 0.3.0 nos dois e as permissões correspondentes ativadas. TCP 48765 controla o mouse; TCP 48766 leva texto/arquivos; UDP 48767 permite descoberta local no receptor. Permita o aplicativo somente na rede privada confiável, quando o Windows solicitar. Regras manuais por porta devem incluir as três portas. Não encaminhe as portas no roteador.

## Atualizações e dados
O aplicativo consulta releases ao abrir e a cada 15 minutos enquanto estiver aberto, inclusive na bandeja. Baixa e instala automaticamente e reinicia sozinho quando o controle e as transferências estiverem livres. Sem internet, tenta no próximo intervalo. Também existe Preferências → Buscar atualizações. A instalação aguarda controle e transferências ficarem livres, verifica o download e preserva pareamento e configurações. A 0.1.0 precisa de uma atualização manual uma vez.

Identidade privada em %LOCALAPPDATA%\mouseDz\identity.dpapi, protegida pelo DPAPI. Não compartilhe nem copie entre PCs. Sem controle de UAC/tela de bloqueio, assinatura digital ou auditoria independente. Testes em loopback não medem a latência real entre seus computadores.
