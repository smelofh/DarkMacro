# DarkMacro

Aplicativo portátil para Windows x64 com atalhos de atendimento e alarmes da jornada. Abra `DarkMacro.exe` e use o interruptor **Macros** para ativar ou pausar os atalhos.

| Atalho inicial | Ação |
| --- | --- |
| F2 | Cola uma saudação com o nome copiado. |
| F3 | Cola a mensagem de despedida. |
| F4 | Copia a seleção e cola em uma janela autorizada. Use **Testar posição** para conferir o destino. |

Use `{saudacao}`, `{nome}` e `{seu_nome}` nas mensagens. Os placeholders antigos continuam funcionando. No menu do ícone da bandeja, você pode escolher **Usar só o primeiro nome**.

Na aba **Alarmes**, cole os horários do Workspace ou digite e pressione **Enter**. Quando houver duas colunas ambíguas, indique qual contém os horários previstos. A jornada é salva em `%LOCALAPPDATA%\DarkMacro` e recuperada ao reabrir, se ainda estiver em andamento. Fechar ou minimizar a janela recolhe o app para a bandeja. Use **Sair** no menu do ícone para encerrar. O mesmo menu permite optar por **Iniciar com o Windows**.

A configuração fica em `darksave.dmacro` ao lado do aplicativo ou em `%LOCALAPPDATA%\DarkMacro` se a pasta não aceitar gravação. A 4.1.1 salva em JSON e mantém um backup `.v1-v2.bak` antes de migrar um arquivo antigo. Configurações inválidas recebem um backup `.bak`. Para voltar à 4.1.0 após migrar, use a cópia no formato anterior.

Para compilar e testar, instale o SDK do .NET 10 e execute estes comandos no PowerShell.

```powershell
dotnet run --project Tests/DarkMacro.Tests.csproj -c Release
.\Compilar.ps1 -Saida .\DarkMacro.exe
```

O script roda o autoteste do executável. A opção `-ComCompressao` é útil para uma distribuição menor. Para assinar, informe um certificado Authenticode de assinatura de código com `-Certificado`. O atualizador exige uma assinatura válida do mesmo publicador da instalação. Para builds de teste sem assinatura, feche o aplicativo pela bandeja e substitua o executável manualmente, preservando a configuração.

O projeto continua distribuído sob a [GPL-3.0](LICENSE). A versão WinForms usa a fonte de emoji do Windows. O script `Trabalho.ahk` é legado e fica fora do projeto. Velopack ou MSIX podem ser avaliados se a distribuição passar a exigir um instalador.
