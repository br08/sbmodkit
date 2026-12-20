# F9: perfis de mods (desenho)

Um perfil guarda que mods de `~mods` estão ligados, para trocar de um conjunto para outro de uma vez.

**Aceite:** salvar o conjunto atual, trocar para outro perfil e voltar, com `~mods` idêntica ao que era, byte a byte.

| Etapa | O quê | Estado |
|---|---|---|
| 1 | O desenho da troca e o instalador | feita |
| 2 | Comando, tela e documentação de uso | a fazer |
| 3 | Revisão antes do merge | a fazer |

## O que entra num perfil

- **Os mods em pak de `~mods`**, inclusive os pacotes do SBModKit. Os de LogicMods, do UE4SS e do CPS não entram: cada um se liga de um jeito próprio, e a troca só mexe em `~mods`.
- **O conteúdo e o lugar de cada um.** O conteúdo é a impressão digital do inventário. O lugar importa porque a pasta e o nome do arquivo decidem qual mod vale.
- **Os que estão em `~mods` com `.disabled` no nome**, que voltam a ficar assim.

Cada perfil é um JSON em `perfis`, ao lado do `settings.json`. Os caminhos são guardados a partir de `~mods`, então o perfil continua valendo se o jogo mudar de pasta.

## O que a troca faz

1. O que está ligado e não é do perfil vai para `~mods_disabled`, com `.disabled` no nome.
2. Cada mod do perfil é achado pelo conteúdo, onde quer que esteja, e volta para o lugar exato que tinha.
3. Saem as pastas que ficaram vazias, em `~mods` e em `~mods_disabled`. As que já estavam vazias quando o perfil foi guardado ficam.

Só há movimentos: nenhum arquivo é apagado, copiado nem recompactado. Como na instalação, o plano é mostrado antes, só vale com o código de confirmação dele, e, se um passo falha, os que já foram feitos são desfeitos.

Se dois mods trocaram de lugar entre si, um deles espera com um nome que o jogo não lê. Ele não passa por `~mods_disabled`, que é só para mods desativados.

## Casos que precisam de regra

| Caso | Regra |
|---|---|
| Um mod foi atualizado depois que o perfil foi guardado | Vale o de mesmo nome, e o plano avisa. Se ele já está ligado em outra pasta, fica onde está. Se há duas versões que servem igualmente, nenhuma é escolhida, e ele conta como faltando. |
| Um mod do perfil não existe mais | O plano diz qual, e a troca pode ser feita sem ele. |
| Mods compactados, em `~mods` ou `~mods_disabled` | A troca não toca em zips. Extrair e compactar de novo não devolveria os mesmos bytes, e o aceite deixaria de valer. Um mod que só existe num zip conta como faltando. |
| Textos, imagens e trios incompletos | Ficam onde estão. |
| Pacote do SBModKit | Sai inteiro, com o `manifest.json`. Sozinho em `~mods`, o manifesto faria o pacote parecer instalado. |
| Desfazer uma instalação cujo pacote o perfil desligou | É recusado, com a explicação. Os mods originais voltariam, e o pacote ficaria perdido em `~mods_disabled`. Com o pacote ligado de novo, o `rollback` funciona como antes. |
| Queda de energia no meio | O registro é gravado antes do primeiro passo. Até a troca ser desfeita, o programa recusa outra troca, uma instalação ou um `rollback`. |
| Uma instalação ficou pela metade | A troca é recusada até ela ser desfeita. |

## Voltar atrás

Voltar é trocar para o perfil de antes. Para quem não o guardou, a última troca também pode ser desfeita pelo registro dela, se nada mudou de lugar depois. Os registros ficam em `instalacoes`, com o final `.sbmodkit-troca.json`, que as versões anteriores do programa ignoram.

## Para a etapa 2

- `Installer.Capture`, `PlanSwitch`, `Switch`, `Switches`, `PlanSwitchBack` e `SwitchBack`; `ProfileStore` guarda e acha os perfis. Falta ligá-los ao workspace.
- `SwitchPlan.IsCurrent` diz se um perfil é o atual. Antes de trocar, se nenhum perfil guardado é o atual, vale oferecer guardá-lo.
- Para um mod que falta, dizer se há um arquivo compactado com o nome dele.
- Apagar e renomear perfis.
- Atualizar a regra 1 da §4.2 do plano, as decisões e o README.

## O que foi verificado

- **Aceite**, num jogo falso com trios feitos pelo `retoc`, a varredura de verdade, um pacote instalado, um zip, um texto, um trio incompleto, um mod renomeado e uma pasta vazia: `~mods` volta igual.
- **500 instalações sorteadas**, com cópias do mesmo mod, versões que disputam um caminho e mods que trocam de lugar. Em cada uma: ir e voltar, falhar num passo qualquer e ser interrompida num passo qualquer.
- **Ensaio com a instalação real copiada** para uma pasta temporária, com os `.ucas` ocos e os dois registros em uso: 120 mods saem, 3 entram, e na volta `Paks` inteira fica igual. Repetido no NTFS, pelo WSL e como programa do Windows, onde planejar e trocar levam menos de 1 s cada.
- A pasta de mods de verdade só foi lida. Falta a troca no jogo, que fica para um roteiro no fim da etapa 2.
