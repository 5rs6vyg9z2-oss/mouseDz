# Colaboração no MouseDZ Java

Use `main` para o aplicativo Java. A branch `legacy/csharp` preserva a edição C# 0.3.13. Preserve o histórico, as mudanças locais e as escolhas de pareamento e compartilhamento do usuário.

- Compile com build.ps1 em Windows x64 com JDK 21. O runtime usa Swing, JNA e Gson.
- Rode test-interop.ps1 para testar o protocolo com a revisão fixa C# do histórico. O app Java não depende desse código em produção.
- Rode test-update.ps1 em sessão Windows interativa para conferir a atualização em perfil isolado. Registre separadamente testes de loopback e entre PCs físicos.
- Preserve TLS mútuo, DPAPI, validações de limites e o canal separado do controle. Não publique identidade, convites, IPs privados, chaves ou clipboard.
- Mantenha a atualização e os pacotes Java separados do canal C#. Confira o CI e o SHA-256 antes de publicar.
- Atualize STATUS.md ao concluir uma etapa. Só declare instalação ou teste físico quando houver evidência.
