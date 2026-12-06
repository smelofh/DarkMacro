# DarkMacro

O DarkMacro é um aplicativo portátil para Windows que ajuda em duas partes da rotina de atendimento: responder com mensagens que você usa sempre e lembrar os horários da folha de ponto.

[Baixar DarkMacro.exe](https://github.com/smelofh/DarkMacro/releases/latest/download/DarkMacro.exe) · [Ver as novidades](https://github.com/smelofh/DarkMacro/releases/latest)

## Macros para o atendimento

Abra o executável e use o interruptor verde no canto superior direito para ativar as macros. Em **Minhas macros**, você pode editar as mensagens e escolher outras teclas. Clique em **Salvar alterações** para aplicar.

| Tecla inicial | O que faz |
| --- | --- |
| **F2** | Cola uma saudação que se adapta à hora do dia. Copie o nome da pessoa antes de usar. |
| **F3** | Cola a mensagem de despedida no campo em que você está digitando. |
| **F4** | Envia o texto selecionado para uma janela que você deixou aberta. Ajuste o título da janela e confira o clique com **Testar posição**. |

## Alarmes da jornada

Na aba **Alarme**, cole os **oito horários** de uma linha da folha de ponto, da entrada à saída. A ordem é entrada, início e retorno da **Pausa 1**, início e retorno do **Lanche**, início e retorno da **Pausa 2** e saída final. O painel usa os horários colados mesmo quando a duração do lanche muda.

- **Saídas:** o alarme toca 5 minutos antes, inclusive na saída final.
- **Retornos:** o alarme toca 3 minutos antes. A primeira entrada fica em silêncio.
- O círculo conta até o próximo aviso. Quando o alarme tocar, clique em **Dei standby** no aviso para silenciá-lo.
- Os horários já passados ficam verdes na tabela. Essa indicação acompanha a escala programada.

O relógio e os alarmes seguem o horário de Brasília. O DarkMacro consulta o servidor `pool.ntp.br` e, se ele estiver indisponível, usa o relógio do computador convertido para Brasília. Mantenha o aplicativo aberto ou minimizado para receber os avisos.

## Dados salvos e atualizações

Suas macros ficam no arquivo `darksave.dmacro`, normalmente ao lado do executável. Se a pasta estiver protegida contra gravação, o DarkMacro usa `%LOCALAPPDATA%\DarkMacro`. Para levar as macros a outro computador, copie o arquivo de dados junto com o executável.

Use a **seta no rodapé** para verificar se há uma versão nova. A partir da v4.0.0, o DarkMacro é publicado como um executável autocontido do .NET 8: ele não depende de runtime instalado, mas a primeira migração para essa linha deve ser feita baixando o executável manualmente uma vez. Nas atualizações seguintes, ao confirmar, o DarkMacro baixa e verifica o executável, instala na mesma pasta e reinicia com as macros salvas. Depois de reiniciar, cole novamente os horários da jornada.

## Código-fonte e licença

Para compilar no Windows, instale o SDK do .NET 8 e execute `.\Compilar.ps1 -Saida .\DarkMacro.exe` no PowerShell. O script publica o aplicativo autocontido para Windows x64 e verifica o executável gerado.

O código-fonte do DarkMacro é distribuído sob a [GNU GPL v3.0](LICENSE). O áudio do despertador está disponível sob [CC0 1.0](https://slapalert.com/sounds/alarm-clock).

Feito com amor por [Sergio Melo](https://www.instagram.com/s.melofh/) ❤️
