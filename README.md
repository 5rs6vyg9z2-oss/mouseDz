# mouseDz

Compartilhe mouse e teclado entre dois computadores Windows pela rede local. Atravesse a borda do desktop para controlar o outro PC e volte pela mesma borda ou com **Ctrl + Alt + F12**.

## Download

[![Baixar mouseDz.exe](https://img.shields.io/badge/Baixar-mouseDz.exe-139eaf?style=for-the-badge&logo=windows)](https://github.com/5rs6vyg9z2-oss/mouseDz/releases/download/v0.1.0/mouseDz.exe)

**[Baixar executável para Windows x64](https://github.com/5rs6vyg9z2-oss/mouseDz/releases/download/v0.1.0/mouseDz.exe)** · [Baixar ZIP com instruções](https://github.com/5rs6vyg9z2-oss/mouseDz/releases/download/v0.1.0/mouseDz-0.1.0-windows-x64.zip)

Baixe o executável em cada computador e abra `mouseDz.exe`. O ZIP inclui o mesmo programa, a configuração de runtime e a documentação.

**Versão 0.1.0: prévia para testes.** A conexão TLS e o protocolo foram testados localmente. A passagem de entrada entre dois computadores físicos ainda precisa de validação.

## Requisitos

- Windows 10/11 de 64 bits e .NET Framework 4.8.
- Dois computadores na mesma rede local confiável.
- Porta TCP 48765 permitida no receptor. O programa não modifica o firewall automaticamente.

## Conectar

1. Abra o programa nos dois computadores.
2. Copie o código exibido em cada janela para o campo **Código do OUTRO computador** da outra máquina. Confira os códigos por um canal de confiança.
3. No computador que receberá o controle, clique em **Receber neste PC** e veja seu IP na mensagem de estado.
4. No computador principal, informe esse IP, escolha o lado da outra máquina e clique em **Conectar e controlar**.
5. Após a confirmação, atravesse a borda escolhida para controlar o outro PC.

**Ctrl + Alt + F12** devolve o controle local. Usar um mouse ou teclado físico no receptor também interrompe o controle remoto. Ao perder a conexão, o receptor tenta liberar as teclas e os botões pressionados.

Minimizar mantém o programa na área de notificação. Use **Sair** nesse menu para encerrar.

## Recursos

- Mouse, teclado, roda e botões laterais.
- Travessia pela borda esquerda ou direita do desktop virtual.
- TLS 1.2 com verificação mútua dos certificados pelos códigos SHA-256 conferidos manualmente.
- Identidade privada protegida com DPAPI do usuário do Windows.
- Mensagens com tamanho fixo, validação de valores, fila limitada, heartbeat e timeout.

## Limitações atuais

- Uma conexão e um sentido de controle por sessão; para inverter, desconecte e troque os papéis.
- Sem compartilhamento de arquivos ou área de transferência, descoberta automática ou reconexão automática.
- Sem serviço de sistema: tela de bloqueio, UAC e aplicativos elevados não são controlados.
- Arranjos de monitores com espaços, escalas diferentes e layouts de teclado distintos precisam de testes adicionais.
- A versão não tem assinatura digital nem auditoria independente de segurança.

## Compilar e testar

Abra PowerShell na pasta do projeto e execute:

```powershell
.\build.ps1
$p = Start-Process .\mouseDz.exe -ArgumentList '--self-test' -PassThru -Wait
Get-Content .\test-results.txt
if ($p.ExitCode -ne 0) { throw 'Falha nos testes' }
```

Não há pacotes externos para instalar. A compilação usa o compilador C# do .NET Framework instalado no Windows.

Os testes verificam validação de mensagens, serialização, layout Win32 e conexão TLS em loopback, incluindo rejeição de uma identidade não pareada. Eles não substituem o teste físico entre computadores.

## Estrutura

| Arquivo | Responsabilidade |
|---|---|
| `src/Program.cs` | Interface, identidade e transporte autenticado |
| `src/InputBridge.cs` | Bordas, encaminhamento e restauração de entrada |
| `src/Tests.cs` | Testes locais do protocolo e transporte |
| `build.ps1` | Compilação do executável |
| `LEIA-ME.md` | Instruções detalhadas de uso |

As identidades ficam em `%LOCALAPPDATA%\mouseDz\identity.dpapi`. Não copie esse arquivo entre computadores nem o inclua em relatos de problema. Apagar a identidade exige conferir novos códigos nos dois lados.

## Licença

[MIT](LICENSE).
