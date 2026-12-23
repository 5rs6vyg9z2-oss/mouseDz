# mouseDz 0.2.5 — instruções

## Conectar os dois PCs

No receptor: Receber controle → Gerar convite e receber → Copiar convite ou Salvar arquivo.
No principal: Controlar outro PC → Colar convite (Ctrl+V) ou Abrir arquivo → escolher o lado → Conectar.
Confirme o primeiro acesso no receptor. Requer Windows 10/11 x64, .NET Framework 4.8 e uma rede local confiável.

## Colagem

Só existe um campo editável de convite, na aba Controlar outro PC. Ctrl+V abre essa aba mesmo se outra estiver selecionada. O texto sempre aparece e a validação fica abaixo: verde indica reconhecimento; erro ou convite do próprio PC apresenta orientação. A conexão ativa não é encerrada ao editar o campo.

Pode colar texto de uma mensagem, HTML, convite com quebras de linha e formatação invisível, ou um arquivo .mouseDz copiado do Explorador. O botão, Ctrl+V, Shift+Insert e o menu de contexto usam o mesmo fluxo. A leitura acontece em segundo plano e tenta novamente se a área de transferência estiver ocupada.

Se não houver texto/arquivo no clipboard deste PC, envie o convite do outro por mensagem ou compartilhe o arquivo. O mouseDz ainda não sincroniza a área de transferência entre computadores. Um código antigo de 64 caracteres sozinho não substitui o convite completo, que começa com mouseDz://.

## Iniciar e reconectar com Windows

Depois do primeiro pareamento, abra Preferências e ative Iniciar com o Windows e Reconectar automaticamente nos dois PCs. A retomada acontece após entrar na conta e a rede estar disponível. Não mova ou apague o executável após ativar a inicialização; reative no novo local se mudar de pasta.

O nome do computador e os IPs salvos são tentados. Se ambos deixarem de ser alcançáveis, gere novo convite. Desconectar suspende as tentativas nesta sessão. Esquecer computadores autorizados remove os pareamentos e desativa a reconexão.

## Voltar ao controle local

Use Ctrl+Alt+F12, atravesse a borda de retorno ou use um dispositivo físico no receptor. Ao fechar ou desconectar, o aplicativo tenta liberar teclas/botões remotos. Minimizar mantém o programa na área de notificação; Sair encerra.

## Rede e atualizações

Deixe o receptor ativo e confirme o primeiro acesso na janela dele. Se o Windows solicitar permissão, permita somente na rede privada confiável. Porta TCP 48765; não a encaminhe no roteador. O programa não altera o firewall automaticamente.

Desde a 0.2.0, o mouseDz verifica as releases do repositório ao abrir e permite uma verificação manual em Preferências → Buscar atualizações. O download usa HTTPS e SHA-256. A instalação aguarda o controle ficar livre e preserva os dados do usuário. A 0.1.0 precisa de atualização manual uma vez.

## Dados e limites

Identidade privada protegida com DPAPI em %LOCALAPPDATA%\mouseDz\identity.dpapi. Não compartilhe nem copie esse arquivo entre PCs. O convite contém IPs e certificado público; envie apenas ao computador que quer autorizar.

Sem arquivos/área de transferência compartilhados, serviço de sistema ou controle de UAC/tela de bloqueio. Uma sessão por vez. Sem assinatura digital ou auditoria independente. A latência depende da rede. Testes locais não substituem a validação do seu conjunto de máquinas.
