# Colaboração no mouseDz

Este repositório é a memória compartilhada do projeto entre os Codex do desktop e do notebook. Leia este arquivo e STATUS.md ao iniciar ou retomar trabalho. Os arquivos não sincronizam chats nem substituem a leitura do código.

## Antes de trabalhar

- Confira `git status`, branch e commits recentes. Preserve alterações locais do usuário ou de outro agente.
- Em uma árvore limpa, atualize com `git pull --ff-only`. Se houver alterações locais, inspecione-as antes de integrar; não descarte nem faça stash automaticamente.
- Leia STATUS.md e os arquivos relevantes. Confirme o estado do computador atual; dados de outro PC não comprovam a instalação local.
- Para trabalho simultâneo, use uma branch e, preferencialmente, um worktree por tarefa. Não edite a mesma árvore em paralelo. Não force push nem sobrescreva mudanças alheias.

## Projeto

- mouseDz é independente do DZ Island. Não misture seus arquivos.
- C#, WinForms, .NET Framework 4.8, Windows x64; compilação em build.ps1, sem pacotes externos.
- Preserve identidade, pareamento, função de controlador/receptor e escolhas de compartilhamento nas atualizações.
- Mouse/teclado usam TCP 48765; compartilhamento usa TCP 48766; descoberta usa UDP 48767.
- Preserve TLS mútuo, certificados fixados, DPAPI, validação de limites e integridade de arquivos.
- Não publique convites, IPs privados, identidade DPAPI, chaves, tokens ou conteúdo do clipboard. Não desative proteções do Windows para contornar bloqueios.
- Preserve cada deslocamento do mouse em ordem. Não some eventos como otimização: isso altera a aceleração do Windows.
- Mantenha rede, hash e arquivo fora da thread de interface e do caminho crítico dos hooks. O canal de entrada deve continuar separado dos arquivos.
- Falhas de transferência e cancelamentos devem preservar originais e liberar botões/teclas. Limpeza deve ficar restrita aos temporários gerenciados pelo programa.

## Validação e publicação

- Para mudanças funcionais, compile com `./build.ps1` e execute `mouseDz.exe --self-test`; confira código de saída e test-results.txt. Use timeout e encerre somente o processo de teste identificado se travar.
- Leia performance-results.txt quando a mudança afetar entrada ou transferência. Medidas de loopback não comprovam latência visual entre PCs.
- Testes OLE interativos exigem sessão interativa: não os coloque na suíte headless. Registre separadamente os testes automáticos, os interativos locais e os realizados entre máquinas reais.
- Não afirme que uma versão foi instalada no notebook ou que um fluxo físico passou sem evidência desse computador.
- Mudanças apenas documentais pedem revisão de conteúdo e `git diff --check`; não exigem executar toda a suíte.
- Para distribuir alterações no executável, incremente a versão e mantenha interface, Updater, links e instruções consistentes. Confira CI e hashes dos assets antes de liberar a release.
- Publicar código não instala imediatamente em todos os PCs. O aplicativo busca releases ao abrir e a cada 15 minutos; a instalação aguarda controle, transferências e arraste ficarem livres.
- Não publique uma nova release de executável somente para atualizar estes arquivos de documentação.

## Ao concluir ou interromper uma etapa

Atualize STATUS.md no mesmo conjunto de alterações com:

1. O que foi alterado e por quê; versão e commit funcional de referência.
2. Testes executados, resultado e limitações; identifique o computador de forma genérica, sem dados privados.
3. Situação da publicação e instalação em cada PC, distinguindo confirmado de desconhecido.
4. Pendências, bloqueios e próximo passo concreto.
5. Trabalho em andamento e branch, se houver; não registre segredos nem contexto privado de conversa.

Antes de integrar, busque mudanças remotas novamente e resolva conflitos preservando o trabalho dos dois lados. Não invente um hash para o próprio commit que ainda será criado: use o commit funcional anterior como referência ou registre a versão. Ao retomar, valide se o estado descrito ainda é atual. Estes arquivos são atualizados pelos agentes durante o trabalho; não existe sincronização automática de chats ou garantia de atualização de um clone que não executou pull.
