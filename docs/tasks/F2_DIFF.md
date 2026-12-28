# F2: diff valor a valor

`sbmod diff <mod>` mostra o que um mod muda em relação ao jogo instalado, linha por linha e campo por campo. Só lê; não escreve nada na pasta do jogo.

Desde a F3, a saída padrão reúne as mudanças em [grupos explicados](F3_EXPLICACAO.md). O que está aqui vale para o cálculo por baixo dela.

```text
sbmod vanilla build          extrai as tabelas do jogo para o cache
sbmod diff uncapped          aceita nome, caminho ou trecho do nome do mod
sbmod diff uncapped --all    não abrevia listas longas
sbmod diff uncapped --raw    uma linha por mudança, com o código de cada uma
sbmod diff uncapped --json   para scripts
```

Rode `sbmod vanilla build` a cada versão do jogo. O snapshot da versão antiga é o que permite, depois de uma atualização, separar o que o autor do mod mudou do que é só tabela velha.

## O que conta como uma mudança

| Conteúdo | Comparado por |
|---|---|
| Linha de tabela | nome da linha, sem diferenciar maiúsculas (é assim no motor) |
| Coluna simples | valor |
| Célula com JSON | conteúdo do JSON; espaços e `1` ou `1.0` não contam |
| Array de objetos com `Alias`, `Effect` ou `CollisionGroupName` | essa chave; a posição não importa |
| Array listado em `knowledge/arrays.yaml` como conjunto | cada valor |
| Qualquer outro array | o array inteiro, como um valor só |
| Malha, textura, som e Blueprint | o arquivo inteiro |

O último caso dos arrays é proposital. Muitas tabelas têm colunas paralelas, em que a posição 2 de uma coluna se refere à posição 2 de outra. Casar esses elementos por valor misturaria os dados.

Cada mudança tem um endereço e um código curto:

```text
/Game/Local/Data/SkillResultTable / DataTable / P_Eve_Sword_Normal_LinkAttack1_1_Hit1 / ResultTargetCommonEffect[Alias=SkillDamage_EveLink_Normal1].CalculationValue
```

Dois mods que mudam o mesmo valor têm o mesmo código. É por ele que se escolhem mudanças na linha de comando.

## O que a marca "suspeita: tabela velha" quer dizer

Um mod de tabela carrega a tabela inteira. Se o jogo ganhou linhas depois que o mod foi feito, o mod instalado as apaga. Por isso toda linha que o jogo tem e o mod não tem aparece como suspeita. Os valores antigos dentro das linhas são tratados na F7.

## Tempos medidos

Com `Eve-All-in-One-Mod_P`, que traz a `EffectTable` (4 227 linhas) e a `SkillResultTable`, no WSL lendo o jogo pelo disco do Windows:

| Situação | Tempo do comando |
|---|---|
| Primeira vez | 10,5 s |
| Em cache | 1,2 s |

O cache usa como chave o build do jogo, o conteúdo do mod e a versão das regras de comparação. Se qualquer um mudar, o diff é refeito.

## Avisos

- **Lista que fecha antes da hora.** Em alguns mods, o autor acrescentou um efeito a uma célula de JSON, mas fechou a lista antes dele: `[{…}],[{…}]` ou `[{…}], {…}]`. O jogo descarta uma célula assim inteira, como mostrou o teste 6 do [roteiro](../TESTES_NO_JOGO.md), e um golpe perde até o dano que ela dava. O programa junta as partes numa lista só antes de comparar: o diff já as mostra consertadas e diz quais são. O arquivo do mod não é tocado, e uma célula que o jogo traz com o mesmo texto fica como está. O conserto só vale para listas de objetos em colunas de tabela, as únicas em que esse defeito apareceu.
- **JSON malformado de outro jeito.** A célula é comparada como texto, e não há conserto automático. Para consertá-la, digite o JSON certo com `sbmod edit --set`.
- **Linha repetida no mod.** Para o motor, vale a última.
- **Asset que o retoc não extrai.** Só pode ser usado inteiro.
