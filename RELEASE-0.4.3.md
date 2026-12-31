# MouseDZ Java 0.4.3

## Mudanças

- Fecha o socket quando o pin informado é inválido, inclusive quando o texto é hexadecimal mas tem tamanho incorreto. O TLS mútuo e o formato do protocolo permanecem os mesmos.
- Reutiliza as expressões regulares usadas para ler convites e evita decodificação de URL quando o texto não contém escapes. Em um microbenchmark local com convite sintético, a média caiu de 12,83 para 9,20 µs e a alocação de 11.390 para 4.691 bytes por leitura, em comparação com a candidata de segurança. Esses números medem o parser de convites.

## Pacote

Windows x64 com JDK 21. Extraia o arquivo e mantenha a pasta `lib` ao lado de `mouseDz.jar`.

- `mouseDz-java-0.4.3-windows-x64.zip`
- `SHA256SUMS.txt`

O ZIP contém o JAR, três bibliotecas de execução e a licença.

## Validação e limites

Passaram os contratos do parser e do protocolo, autenticação e recusa TLS, permissões de compartilhamento, integridade e limites de arquivos e preparação offline do pacote final. A interoperabilidade com C# 0.3.13 e 0.3.15 passou em TCP de loopback. A troca de Java 0.4.3 para uma 0.4.4 de teste reabriu o aplicativo com a identidade preservada em perfil descartável.

A descoberta UDP permanece coberta apenas por uma cópia instrumentada da auditoria. Testes físicos em dois PCs, medições de latência em uso, consumo e bateria, o scan completo do Codex Security e a CI remota da candidata permanecem pendentes.
