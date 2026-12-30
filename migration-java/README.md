# MouseDZ em Java

Prévia para Windows x64 com JDK 21. O aplicativo usa Swing e acessa as APIs de entrada e DPAPI do Windows via JNA. O projeto C# permanece na branch como referência e contraparte do teste de interoperabilidade.

## Compilar e abrir

O script usa JNA e JNA Platform 5.18.1 e Gson 2.13.2 do cache Maven local.

```powershell
.\migration-java\build.ps1
java -jar .\migration-java\build\mouseDz.jar
```

Mantenha a pasta `lib` ao lado do JAR. A prévia guarda configurações em `%LOCALAPPDATA%\mouseDz-java`. Se houver uma identidade C# local, a prévia a lê via DPAPI e mantém a mesma impressão digital.

Feche o aplicativo C# antes de testar o modo **Receber controle** na mesma máquina. Ambas as versões usam as mesmas portas.

## Verificar a compatibilidade

```powershell
.\migration-java\test-interop.ps1
```

O teste roda em loopback com certificados temporários. Verifica convites, leitura da identidade C# protegida por DPAPI, autenticação mútua, pacotes de entrada, texto, arquivos e descoberta. O movimento físico do cursor, os atalhos do teclado e o arraste entre computadores exigem teste com uma sessão interativa.

O arraste pela borda prepara um único arquivo e usa a operação nativa de cópia do Windows no destino. O teste de loopback valida o protocolo e os bytes, enquanto a soltura no Explorador exige dois PCs.

`test-update.ps1` exercita a atualização completa entre dois pacotes em um perfil isolado. O atualizador do aplicativo procura releases com um arquivo `mouseDz-java-<versão>-windows-x64.zip` separado dos executáveis C#.
