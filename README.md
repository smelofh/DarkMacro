# DarkMacro

**Macros de texto para Windows, prontas em uma tecla.**

Use o DarkMacro para colar mensagens frequentes e enviar um texto selecionado para outra janela. O painel escuro permite editar e testar cada macro antes de usá-la no atendimento.

## Baixar e começar

1. Baixe o `DarkMacro.exe` na [versão mais recente](https://github.com/smelofh/DarkMacro/releases/latest) e execute-o no Windows. O aplicativo é portátil e funciona sem AutoHotkey.
2. Em **Minhas macros**, escolha uma macro, edite o texto ou a tecla, e clique em **Salvar alterações**.
3. Clique em **Ativar macros** se estiverem pausadas. Você pode pausá-las pelo mesmo botão. Fechar o painel encerra o programa e libera as teclas.

| Tecla inicial | Macro | Como usar |
| --- | --- | --- |
| **F2** | Saudação | Copie o nome, volte ao campo de atendimento e pressione F2. A saudação se adapta à hora do dia. |
| **F3** | Despedida | Posicione o cursor onde quer colar a mensagem e pressione F3. |
| **F4** | Enviar seleção | Abra a janela de destino, selecione o texto na janela de origem e pressione F4. Use **Testar posição** e as setas no painel para ajustar onde o programa clica antes de colar e enviar. |

## Configurações e atualizações

- A partir da **v2.1.6**, as configurações são gravadas em `darksave.dmacro`. O arquivo tem um ícone próprio no Explorador depois que o DarkMacro é aberto.
- Para levar suas macros a outro computador, copie o executável com o `darksave.dmacro` na mesma pasta. Se a pasta não aceitar gravação, o DarkMacro usa `%LOCALAPPDATA%\DarkMacro`.
- Ao atualizar de uma versão anterior, o DarkMacro importa o arquivo de configuração antigo e mantém esse arquivo como cópia.
- O DarkMacro consulta as versões ao abrir e pelo botão circular com seta. O selo vermelho **1** indica uma atualização disponível. A partir da **v2.2.0**, ao confirmar, o painel baixa o executável da release, confere seu SHA-256 e sua versão, instala e reinicia o aplicativo. A pasta do executável precisa permitir gravação. As macros salvas em `darksave.dmacro` são preservadas.

## Compilar no Windows

Na pasta do projeto, execute `.\Compilar.ps1` no PowerShell. O script usa o compilador C# do .NET Framework, verifica o resultado e gera `DarkMacro.exe`.

Feito com amor por [Sergio Melo](https://www.instagram.com/s.melofh/) ❤️
