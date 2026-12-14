# F6: shows de skill e outros arquivos que não são tabelas

Um show de skill (`SBShowData`) é a linha do tempo de um golpe: animação, sons, efeitos, tremor de câmera, câmera lenta. Cada momento é um objeto dentro do arquivo, como `SBShowTimeScaleKey_0`. É neles que os mods "No Slow Motion" mexem.

`diff`, `edit`, `merge` e `conflicts` passam a tratar esses arquivos por dentro, propriedade a propriedade, com os mesmos comandos das tabelas:

```text
sbmod diff PerfectDodge
sbmod edit PerfectDodge --off "câmera nos golpes"
sbmod edit PerfectParry --set "FX_Parry_Just/SBShowTimeScaleKey_0/TimeScale=0,5"
sbmod merge BetaBurst PerfectDodge PerfectParry DeadEnemy --out ZZ_SemCameraLenta_P
```

Exemplo:

```text
1 Câmera lenta dos golpes  SlowMo
  2 valores mudados em 2 objetos
    ligada: (padrão da classe) → False
    No arquivo P_Eve_Sword_Normal_JustEvade1
```

"(padrão da classe)" quer dizer que o arquivo do jogo não grava aquele valor, e vale o que está no código do jogo. Nessas chaves, o padrão é ligada.

## O que é comparado por dentro

Só as classes de dados criadas para este jogo, cujo nome começa com `SB`. Malhas, texturas, materiais, sons e Blueprints continuam contando como arquivo inteiro: se dois mods trocam o mesmo, é preciso escolher um. Se os dois trazem exatamente o mesmo conteúdo, não há conflito.

Mesmo um show conta como arquivo inteiro quando refazê-lo não seria seguro. O diff diz por quê:

| Aviso | O que houve |
|---|---|
| "o mod acrescenta…" ou "tira…" | o mod põe ou tira momentos da linha do tempo, e não só muda valores |
| "o mod passa a usar…" | um valor aponta para um arquivo que o show original não usa |
| "tem dados que não sei comparar por dentro" | há bytes fora das propriedades, e eles diferem |
| "o UAssetAPI não entendeu…" | um objeto do mod está malformado |

Nos 60 shows dos mods testados, só um caiu nisso: `P_Eve_Sword_Beta_ChainStabCombo1_Ex`, do BetaBurst. Uma das chaves dele tem um byte a mais. O programa copia o arquivo como está.

## Ligações entre arquivos do jogo

Dos 3 069 shows do jogo, 180 são usados por outros arquivos, às vezes por objetos internos. Ao empacotar, o retoc só registra os objetos públicos, e essas ligações se perderiam. Por isso, nos arquivos que alguém usa, o programa marca todos os objetos como públicos. O conteúdo não muda. Nenhum dos shows em que os mods testados mexem está nesse caso.

## Estado

O plano marca esta fase como experimental. O que foi verificado sem o jogo:

- Refazer o show de um mod real a partir do original dá o mesmo arquivo, byte a byte.
- Um pacote com 60 shows e uma tabela, vindos de 8 mods, passa na conferência final.

Falta conferir no jogo, golpe a golpe; o [roteiro](TESTES-NO-JOGO.md) diz como.
