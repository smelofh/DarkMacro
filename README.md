# DarkMacro

Aplicativo portátil para Windows x64 com atalhos de atendimento e alarmes da jornada. Abra `DarkMacro.exe` e use o interruptor **Macros** para ativar ou pausar os atalhos.

| Atalho inicial | Ação |
| --- | --- |
| F2 | Cola uma saudação com o nome copiado. |
| F3 | Cola a mensagem de despedida. |
| F4 | Copia a seleção e cola em uma janela autorizada. Use **Testar posição** para conferir o destino. |

Use `{saudacao}`, `{nome}` e `{seu_nome}` nas mensagens. Os placeholders antigos continuam funcionando. No menu do ícone da bandeja, você pode escolher **Usar só o primeiro nome**.

Na aba **Alarmes**, cole os horários do Workspace ou digite e pressione **Enter**. Quando houver duas colunas ambíguas, indique qual contém os horários previstos. A jornada vale só na sessão atual. Ao encerrar e reabrir o aplicativo, cole os novos horários. Minimize a janela para manter os alarmes ativos na bandeja. Clique no ícone da bandeja para reabrir. Feche a janela ou escolha **Sair** no menu da bandeja para encerrar. O mesmo menu permite optar por **Iniciar com o Windows**.

A configuração fica em `darksave.dmacro` ao lado do aplicativo ou em `%LOCALAPPDATA%\DarkMacro` se a pasta não aceitar gravação. A 4.1.1 salva em JSON e remove o backup temporário `.v1-v2.bak` depois de verificar a migração. Configurações inválidas recebem um backup `.bak`.

Para compilar e testar, instale o SDK do .NET 10 e execute estes comandos no PowerShell.

```powershell
dotnet run --project Tests/DarkMacro.Tests.csproj -c Release
.\Compilar.ps1 -Saida .\DarkMacro.exe
```

O script roda o autoteste do executável. A opção `-ComCompressao` é útil para uma distribuição menor. Para assinar, informe um certificado Authenticode de assinatura de código com `-Certificado`. O atualizador exige uma assinatura válida do mesmo publicador da instalação. Para builds de teste sem assinatura, feche o aplicativo pela bandeja e substitua o executável manualmente, preservando a configuração.

O projeto continua distribuído sob a [GPL-3.0](LICENSE). O campo **Mensagem** usa [Scintilla.NET](https://github.com/desjarlais/Scintilla.NET) com DirectWrite para exibir emojis coloridos. O script `Trabalho.ahk` é legado e fica fora do projeto. Velopack ou MSIX podem ser avaliados se a distribuição passar a exigir um instalador.
