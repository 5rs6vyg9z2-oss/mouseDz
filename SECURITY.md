# Segurança

Use os dois computadores em uma rede privada confiável. O convite fixa a impressão digital do certificado do receptor, e o controlador precisa de aprovação no primeiro acesso. A descoberta UDP fornece endereços; a sessão ainda autentica o certificado. Controle e compartilhamento usam canais TLS 1.2 separados com autenticação mútua.

A identidade privada é protegida por DPAPI no Windows. Preserve o perfil e não envie convites, arquivos DPAPI, chaves, logs com dados privados ou conteúdo do clipboard ao GitHub. A edição Java guarda preferências próprias e pode ler a identidade da 0.3.13 C# no mesmo usuário Windows.

A sincronização de texto exige permissão nos dois PCs. Recebimento de arquivos é opcional. O envio normal exige escolha do destino; no arraste, o aplicativo prepara somente o arquivo aceito e verificado. O arquivo recebido passa por conferência de tamanho e SHA-256. A conferência verifica a integridade, e o aplicativo não executa o arquivo.

A atualização Java só aceita pacotes da release esperada, redirecionamentos HTTPS a destinos permitidos e SHA-256 informado pelo GitHub. O pacote anterior é mantido. O ZIP não tem assinatura Authenticode. Informe problemas de segurança pelo canal privado do GitHub, quando disponível.
