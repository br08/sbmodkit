# F9: ler a configuração dos mods do UE4SS

Até aqui, de cada mod do UE4SS, o inventário dizia o nome, se está ligado e quem diz isso (`mods.txt`, `mods.json` ou `enabled.txt`). Agora ele lê também o que o autor deixa o jogador ajustar e as teclas que cada mod usa. É só leitura: o programa não escreve nada, e nenhum script é executado. O que está no programa aparece em [Andamento](#andamento).

**Aceite:**

- Os 6 mods com configuração, entre os instalados e os baixados, mostram cada configuração com o nome, o valor e o comentário do autor: 13 no CharacterLightControl, 7 no JiggleControl, mais os 4 perfis dele, com 46 cada, 21 no DekCNS, 33 no UUEPBS, 21 no UltraViolenceBlood e 12 no Keybinds.
- O CharacterLightControl instalado deixa de aparecer como "instalado com outro conteúdo" e passa a aparecer como o mesmo mod do download, com 3 configurações diferentes: `Enabled`, `Temperature` e `AnglePitch`.
- As teclas de cada mod aparecem. Nos downloads, são apontadas as 3 que disputariam com mods ligados (veja [O que se ganha](#o-que-se-ganha)). Entre os mods instalados e ligados, não há nenhuma.

As contagens mudaram desde o desenho, porque cada campo de uma tabela com nomes virou uma configuração (#109 em [DECISOES.md](../DECISOES.md)): o Keybinds tem 12 configurações para 6 teclas, e o `MENU` do UltraViolenceBlood tem 3.

## O que se ganha

1. **Saber o que dá para ajustar sem abrir os arquivos.** Cada autor guarda a configuração de um jeito, num arquivo com nome diferente, e alguns a deixam no meio do script, como o UltraViolenceBlood, que pede para editar o topo de um `main.lua` de 13 mil linhas.
2. **Comparar o instalado com o baixado.** Hoje o CharacterLightControl aparece como "instalado com outro conteúdo". Os scripts e o `config.lua` são iguais aos do download, e só o `CharacterLight.cfg` mudou, em três valores: `Enabled` de 0 para 1, `Temperature` de 6500 para 7500 e `AnglePitch` de 0 para -10. Instalar o download por cima levaria esses ajustes embora, e o programa passa a dizer quais são.
3. **Ver as teclas em comum antes de instalar.** Dois mods presos à mesma tecla agem juntos. Medido nos downloads:

| Download           | Tecla  | Já usada por, entre os ligados      |
| ------------------ | ------ | ----------------------------------- |
| UltraViolenceBlood | Insert | BPModLoaderMod, que vem com o UE4SS |
| UltraViolenceBlood | F10    | CharacterLightControl               |
| JiggleControl      | F3     | LineTraceMod, que vem com o UE4SS   |

O desenho apontava também o F9 do DekCNS, com o CharacterLightControl. A chamada dele está comentada no script (`-- RegisterKeyBind(Key.F9, …)`), e o programa acertou em não contá-la.

## Os formatos encontrados

Nos 11 mods instalados e nos 5 downloads com scripts:

| Formato                                          | Mods                                                   | Exemplo                                              |
| ------------------------------------------------ | ------------------------------------------------------ | ---------------------------------------------------- |
| `chave=valor`, sem seção (`.cfg`)                | CharacterLightControl                                  | `Temperature=7500`                                   |
| INI, com seção                                   | JiggleControl                                          | `MotionUpdateIntervalMs=44`, em `[JiggleControl]`    |
| Lua: um campo da tabela por linha                | DekCNS (`config.lua`)                                  | `Config.KeyforUI = "N"`                              |
| Lua: `return { … }`                              | UUEPBS (`config.lua`) e os 4 perfis do JiggleControl   | `MenuKey = "F6",`                                    |
| Lua: `local` no topo do script, antes do código  | UltraViolenceBlood (`main.lua`)                        | `local BLOOD_COLOR = "red"`                          |
| Lua: uma tabela no topo do script                | Keybinds, que vem com o UE4SS                          | `["ObjectDumper"] = {["Key"] = Key.J, …}`            |

Os outros 9 mods que vêm com o UE4SS não têm configuração.

## A solução

1. **Que arquivos.** Em cada mod, entram os `.ini` e `.cfg`, e os arquivos Lua feitos só de valores, sem nenhuma função. O `Scripts/main.lua` nunca é um deles: é o que o UE4SS roda. Se o mod não tem nenhum arquivo de configuração, entra o topo dele: as atribuições de valor antes da primeira linha que não é uma delas, ignorando os `require`, e só se um comentário antes do código fala em configuração (`config`, `setting`, `option`, `opção`, `ajuste`). No UltraViolenceBlood, o topo para em `local suitBlood = OUTFIT_BLOOD`, logo depois das configurações. No CharacterLightControl, que tem o `.cfg`, as constantes do `main.lua` não entram. Nos mods que vêm com o UE4SS, o `VerboseLogging` do topo não tem esse comentário e fica de fora.
2. **Como ler, sem executar.** O programa lê os arquivos Lua com um leitor próprio, que só entende valores: textos, números, `true`, `false`, `nil`, tabelas e os nomes `Key.X` e `ModifierKey.X`, que ficam como texto. Outro nome com pontos, como `UEHelpers.GetPlayerController`, é código. Numa tabela em que todos os campos têm nome, cada campo vira uma configuração, como `MENU.KEY`; uma lista, como `{ "Character" }`, fica como um valor só. Uma conta, uma chamada ou uma concatenação faz aquela configuração aparecer como "só dá para saber rodando o script", com a linha. Os INI e `.cfg` são lidos linha a linha, com seções e comentários `;` e `#`. O comentário do autor logo acima da configuração, ou na mesma linha, vira a descrição dela.
3. **Teclas.** Uma tecla é lida de três jeitos:
   - no primeiro argumento de `RegisterKeyBind` ou `RegisterKeyBindAsync`, quando é `Key.X` ou um nome que aponta para uma configuração lida com esse valor, como `BLOOD_CYCLE_KEY` e `MENU.KEY`;
   - numa configuração cujo valor é `Key.X`, com os `ModifierKeys` ao lado, como no Keybinds;
   - numa configuração com `Key` no nome e um nome de tecla como valor, como `MenuKey = "F6"` no UUEPBS.

   Os modificadores fazem parte da tecla: Ctrl+Num6, no Keybinds, e Num6, no CharacterLightControl, não se disputam. Uma tecla escolhida pelo script ao rodar, como no laço da linha 160 do `main.lua` do JiggleControl, aparece como "o script escolhe ao rodar". Uma disputa é a mesma tecla, com os mesmos modificadores, em dois mods ligados; para um download, é contra os mods ligados, como já é feito com os arquivos em comum. As teclas do próprio jogo ficam de fora, porque o programa não as conhece.
4. **Comparar com o download.** Um mod baixado e o instalado são o mesmo, com configuração diferente, quando todos os arquivos que não são de configuração são iguais. O programa diz quais valores mudaram, quais o download acrescenta e quais o instalado tem a mais.
5. **Onde aparece.**
   - `sbmod scan` e `--json`: embaixo de cada mod do UE4SS, as configurações e as teclas. No fim, as teclas disputadas, como os arquivos em comum.
   - `sbmod downloads`: as teclas que cada mod disputaria e, no lugar de "instalado com outro conteúdo", os valores diferentes, quando só a configuração muda.
   - Tela **Mods**: as configurações e as teclas no painel do mod, num teclado desenhado e numa lista, com as teclas que outro mod ligado também usa. Tela **Downloads**: a marca "teclas em comum" na lista e, no mod, a mesma frase do `sbmod downloads`, as teclas e as configurações.

## O que foi descartado

- **Rodar os arquivos num interpretador de Lua fechado**, como o MoonSharp. Seria executar código de um download só para listá-lo, com um pacote novo no projeto. E o topo de um script não roda sozinho: o do UltraViolenceBlood começa com um `require` do UE4SS.

## O que fica de fora

- **Mudar uma configuração pela tela.** Escrever no arquivo do autor pede preservar os comentários e o formato, e a pasta do jogo só muda com confirmação. Pode vir depois desta leitura.
- **Os JSON de dados**, como os perfis de jogo do UUEPBS e os cosméticos do DekCNS, e o `load_order.txt` do BPModLoaderMod, que é uma lista de LogicMods.
- **O `UE4SS-settings.ini`**, que é do carregador, e não de um mod. E os plugins do CPS.

## Andamento

- **Feito em 2026-12-22.** O inventário e os downloads leem a configuração e as teclas de cada script. A situação "instalado, com outra configuração" diz quais valores mudam. O `sbmod scan` aponta as teclas que mais de um mod ligado usa; o `sbmod downloads` e a tela **Downloads**, as que um download usaria junto com um mod ligado. Um download guardado no cache antes disso é aberto de novo só se tem um script do UE4SS.
- **Conferido com os mods de verdade**, só lendo: as contagens do aceite, a comparação do CharacterLightControl e as 3 teclas em comum. Nenhum dos 9 mods que vêm com o UE4SS, fora o Keybinds, aparece com configuração.

## Como foi medido

- Em 2026-12-22, só lendo: a pasta `ue4ss/Mods` instalada, com 11 mods, e os 5 downloads que trazem scripts do UE4SS. Os arquivos de texto deles foram extraídos para uma pasta temporária e apagados depois.
- As teclas vêm das chamadas `RegisterKeyBind` e das configurações de tecla em todos esses scripts. As disputas comparam com os mods ligados no perfil `Antes dos testes 2026-12-22`.
- A comparação do CharacterLightControl é entre a pasta instalada e o zip de 2026-10-17: o `main.lua` e o `config.lua` são iguais byte a byte.
