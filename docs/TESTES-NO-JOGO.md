# Roteiro de testes no jogo

Só o jogo aberto responde a estas perguntas. Cada teste diz o que instalar, o que olhar e como anotar.

**Antes de começar:** faça uma cópia do seu save. Nada aqui altera saves de propósito, mas vale a precaução.

**Para desfazer qualquer teste:** feche o jogo e apague de `~mods` só as pastas que o teste mandou copiar. Todas começam com `SBModKit`.

## 1. Qual mod vence quando dois trazem o mesmo arquivo (F0)

Este teste também confirma que o jogo carrega os paks gerados pelo SBModKit.

1. Gere os paks: `sbmod lab prioridade`. Eles saem em `out/testes-no-jogo/prioridade/`.
2. Copie as quatro pastas (`SBModKit_A`, `SBModKit_K1`, `SBModKit_K2`, `SBModKit_Z`) para `D:\Games\Stellar Blade\SB\Content\Paks\~mods\`.
3. Abra o jogo, carregue um save e leia a dica na tela de carregamento. Use uma viagem rápida para ver a tela de novo.

Todas as dicas do jogo viram uma só. A que aparecer diz qual regra vale:

| A dica fala de… | Texto | Regra |
|---|---|---|
| **Peixe** | Cada peixe tem um local e uma isca preferidos. | vence a primeira pasta em ordem alfabética |
| **Telefone** | Use o Telefone para viajar rapidamente para outros locais. | vence a última pasta |
| **Rabo de cavalo** | Você pode ajustar o comprimento do rabo de cavalo da EVE… | vence o primeiro nome de arquivo |
| **Mapa** | Abra o Mapa para ver os pedidos disponíveis nas proximidades. | vence o último nome de arquivo |
| Dicas variadas | as de sempre | o jogo não carregou os paks |

Resultado: `____________________`

## 2. All-in-One sem a troca de traje e com o dano de execução (F4)

1. Gere o pacote, se ele ainda não estiver em `out/Eve-All-in-One-Mod_edited_P/`:
   `sbmod edit "D:\Modding\Stellar Blade\Downloads\Eve-All-in-One-Mod-1920-1-00-1755872948.zip" --off 1 --off "tabela velha"`
2. Tire de `~mods` todo mod que traga a `EffectTable` ou a `SkillResultTable`, como o próprio All-in-One e o Modified Execution Damage. `sbmod scan` mostra quem traz o quê. Guarde-os em outra pasta para pôr de volta depois.
3. Crie a pasta `SBModKit_F4` em `~mods` e copie para ela os três arquivos `Eve-All-in-One-Mod_edited_P.*`.
4. No jogo, confira:

| O que fazer | O que deve acontecer | Resultado |
|---|---|---|
| Deixar o escudo da EVE chegar a zero | A roupa não muda | `________` |
| Executar um inimigo comum atordoado | Tira bem mais vida que sem o mod | `________` |
| Executar um chefe atordoado | Tira bem mais vida que sem o mod | `________` |
| Usar a varredura do drone | Dura cerca de 30 s (no jogo original, 3,5 s) | `________` |

A varredura do drone serve para saber se o pacote foi carregado: se ela durar 3,5 s, o problema é de instalação, e não da edição.
