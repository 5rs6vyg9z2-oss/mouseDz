# MouseDZ

Mouse, teclado, texto e arquivos entre PCs Windows na mesma rede. O aplicativo principal é desenvolvido em Java na branch `main`.

## Versões para Windows x64

| Edição | Versão | Como abrir | Download e código |
| --- | --- | --- | --- |
| **Java · principal** | **0.4.3** | Extraia o ZIP e execute `java -jar mouseDz.jar` com o JDK 21. | [Release Java](https://github.com/5rs6vyg9z2-oss/mouseDz/releases/tag/v0.4.3) · [Código Java](https://github.com/5rs6vyg9z2-oss/mouseDz/tree/main) |
| **C# · legada** | 0.3.15 | Abra o EXE portátil no Windows com .NET Framework 4.8. | [Release C#](https://github.com/5rs6vyg9z2-oss/mouseDz/releases/tag/v0.3.15) · [Código C#](https://github.com/5rs6vyg9z2-oss/mouseDz/tree/legacy/csharp) |

Cada edição tem seu próprio atualizador e usa seus próprios pacotes. A compatibilidade Java ↔ C# foi verificada em loopback. O controle físico e o arraste no Explorador entre dois PCs ainda aguardam validação.

No Java, **Preferências** mostra o estado da atualização. O aplicativo verifica novamente quando a release ainda não apareceu ao abrir ou quando houve falha temporária, respeitando o prazo de consulta indicado pelo GitHub.

## Usar a edição Java

Use um JDK 21, extraia o ZIP para uma pasta estável e mantenha lib/ ao lado de mouseDz.jar.

```powershell
java -jar .\mouseDz.jar
```

No receptor, abra **Receber controle → Gerar convite e receber**. No controlador, cole ou abra o convite e clique em **Conectar**. Autorize o primeiro acesso no receptor. Atravesse a borda escolhida para passar o controle. Use **Ctrl+Alt+F12** para voltar. Se conectar mais PCs, selecione na lista qual controlar.

**Compartilhar** tem texto sincronizado com permissão nos dois PCs e recebimento de arquivos com permissão no destino. Você pode enviar pelo botão ou arrastar um arquivo local até a faixa verde na borda. Mantenha pressionado enquanto o arquivo é verificado e preparado, depois solte no outro PC. Os arquivos são copiados e o original é preservado. Limites de 1 GiB por arquivo, 1 MiB de texto e até 8 MiB/s no envio.

Rede local: TCP 48765 para controle, TCP 48766 para compartilhamento e UDP 48767 para descoberta. As duas versões podem conversar entre computadores, mas feche a instância C# antes de testar Java como receptor no mesmo Windows, pois elas usam as mesmas portas.

## Diferenças em relação à 0.3.13 C#

| Área | Diferença na edição Java |
| --- | --- |
| Distribuição | ZIP com JAR e bibliotecas, requer JDK 21. A edição C# usa um EXE portátil. |
| Interface | Mantém a navegação lateral e o tema Jade; Swing usa métricas, foco e controles diferentes dos do WinForms. |
| Perfil | Usa %LOCALAPPDATA%\mouseDz-java. Lê a identidade DPAPI e importa o último convite, os autorizados e as opções salvas do C#. Inicialização e reconexão são ativadas separadamente nas Preferências da edição Java. |
| Convites | Aceita o mesmo formato, colagem e arquivos. A colagem pela interface usa texto; para um arquivo copiado no Explorador, abra o arquivo pelo botão. |
| Área de transferência | O Java verifica alterações por amostragem. Copiar o mesmo texto em sequência pode não gerar um novo envio, e o texto recebido pode precisar ser copiado novamente se o clipboard estiver ocupado. |
| Desempenho | Mantém a ordem dos eventos e canais separados. A latência e a fluidez ainda não foram comparadas entre PCs. |
| Atualização | A edição Java troca de pacote e preserva o anterior. Só aceita assets Java com SHA-256; o atualizador C# continua no canal do EXE. |

## Validação e compilação

Com JDK 21, obtenha JNA e JNA Platform 5.18.1 e Gson 2.13.2 no cache Maven local. O workflow Windows mostra o comando de download com versões fixadas.

```powershell
.\build.ps1
.\test-interop.ps1
.\test-update.ps1
```

- build/ contém o JAR, as bibliotecas, o ZIP e o SHA-256.
- O teste de interoperabilidade usa loopback e compila a contraparte C# de uma revisão fixa do histórico. Confere identidade DPAPI de teste, convites, autenticação, pacotes de mouse e teclado, texto, arquivos, descoberta e protocolo de arraste.
- O teste do atualizador troca duas versões em perfil isolado, confirma a reabertura e a preservação da identidade.
- A captura real de mouse/teclado e a soltura no Explorador entre dois PCs ainda precisam de teste físico, especialmente com monitores de escalas diferentes.

[Instruções](LEIA-ME.md) · [Segurança](SECURITY.md) · [MIT](LICENSE)
