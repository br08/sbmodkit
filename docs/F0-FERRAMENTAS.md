# F0: o que aprendemos sobre as ferramentas

Tudo aqui foi medido com `retoc` 0.1.5, `repak` 0.2.3 e o build `cd3d0b17e6ee` do jogo. As duas perguntas que só o jogo aberto respondia, qual pak vence e qual cópia vale, foram respondidas pelos testes 1 e 8 do [roteiro](TESTES-NO-JOGO.md).

## Listar um `.utoc` sem extrair

```text
retoc list --all --hash --package --size --path [--store] <arquivo.utoc ou pasta>
```

- A saída tem uma linha por chunk: container, ID do chunk, hash do conteúdo, ID do pacote, tipo, tamanho e caminho. `--store` acrescenta os IDs dos pacotes importados.
- O nome do container vem primeiro e pode ter espaços. O ID do chunk, com 24 dígitos hexadecimais, é a âncora segura para interpretar a linha.
- Numa pasta, o `retoc` não desce em subpastas. Listar `Paks` devolve só o vanilla, mesmo com `~mods` e `LogicMods` lá dentro. A pasta inteira leva cerca de 1,5 s.

Não foi preciso usar o `cue4parse`.

## Round-trip

| Conjunto | Resultado |
|---|---|
| 153 tabelas vanilla de `SB/Content/Local/Data` | bytes idênticos |
| Assets dos mods de jogabilidade (tabelas, shows, widgets, blend spaces) | bytes idênticos |
| `CharacterLevelTable` com um valor editado → `to-zen` → `verify` → extraída de novo | bytes iguais aos gravados; só a célula editada difere do vanilla |

Os dois primeiros viraram testes automáticos (`RoundTripTests`), assim como o terceiro.

## Extrair um mod sem corromper os nomes

A receita simples (`to-legacy` na pasta do mod) não funciona sozinha. São três obstáculos:

1. **Falta o `global.utoc`.** Sem ele o `retoc` não conhece as classes do jogo. Pior: ele termina com código 0 e só avisa `Extracted 0 (1 failed)`. O código de saída não serve como prova de sucesso; é preciso ler os contadores.
2. **Versões de TOC diferentes.** O jogo usa `PartitionSize` e todos os 122 containers de mods instalados usam `DirectoryIndex`. O `retoc` se recusa a abrir os dois juntos. A solução é reempacotar o `global` na versão dos mods (`unpack-raw`, trocar a versão no manifesto, `pack-raw`). Os chunks não mudam.
3. **Imports são só IDs.** Num container Zen, a referência a outro pacote é um hash. Sem o pacote importado por perto, o `retoc` grava `/Engine/UnknownPackage`, e reempacotar isso quebraria o asset. O `ModExtractor` monta um "mini-vanilla" só com os pacotes que o mod importa.

O que ainda sobra sem nome são subobjetos privados de sons (`SoundNodeWavePlayer`). O `AssetLoader` informa quais imports ficaram sem nome, e nada que dependa deles pode ser gravado.

## Outras armadilhas

- O `retoc` lê o stdin herdado. Num laço de shell, ele consome a entrada do laço.
- `retoc verify` só prova alguma coisa em pacotes feitos pelo próprio `retoc`. Outros empacotadores gravam o hash do cabeçalho de outro jeito: o `WalkFix_P`, que está íntegro, é reprovado.
- Um export que o UAssetAPI não entende volta como bytes crus, sem erro. Numa tabela, isso pareceria "todas as linhas foram removidas". O `AssetLoader` lista esses exports.
- Ao ler um Blueprint, o UAssetAPI registra o schema dele no usmap que recebeu. Com um usmap compartilhado, a versão do mod mudaria o jeito de gravar a versão vanilla. Cada asset usa uma cópia isolada.
- A `EffectTable` tem cerca de 680 KB e carrega em 3 a 4 s. Os 262 MB citados no plano são do JSON do UAssetGUI, que não é usado aqui.

## Prioridade entre dois paks de `~mods`: vence o primeiro caminho em ordem alfabética

Quando dois mods trazem o mesmo arquivo, vale o do mod cujo caminho, a partir de `Paks`, vem primeiro em ordem alfabética. Primeiro decide a pasta; na mesma pasta, o nome do arquivo.

Como foi medido:

- **Teste 1 do [roteiro](TESTES-NO-JOGO.md).** Dos quatro paks, apareceu a dica do que está na primeira pasta, `SBModKit_A`. Os nomes dos arquivos estavam em outra ordem, então quem decidiu foi a pasta.
- **Confirmação com os mods instalados, em pastas diferentes.** Na `EffectTable`, o ESE-Shield, na pasta `ESE-Shield`, vence o All-in-One, na pasta `Modified Execution Damage`. A varredura do drone deixou os inimigos marcados por uns 8 s, o tempo do jogo original com a primeira melhoria da varredura: 3,5 s mais 5 s. Com o All-in-One, seriam uns 30 s, como mostrou o teste 2. O que conta é o tempo dos inimigos marcados; a onda da varredura leva 3,5 s com ou sem o All-in-One.
- **Confirmação com os mods instalados, na mesma pasta.** O Bloqueio Perfeito tirou 2 pontos de Equilíbrio, o valor do All-in-One. Na `SkillResultTable`, ele e o Modified Execution Damage estão na mesma pasta, e o `Eve-All-in-One-Mod_P` vence o `Modified Execution Damage_P` pelo nome do arquivo.
- O resultado concorda com um conjunto de mods instalado que numera a variante com `0_` e a versão base com `9_`. Também concorda com o funcionamento conhecido da UE 4.26 para containers IoStore: os paks são montados em ordem decrescente de caminho e, com prioridade igual, vale o último montado. O modelo do `retoc`, em que vence o último nome, não vale para este jogo.

O que não foi medido, e o teste 11 do [roteiro](TESTES-NO-JOGO.md) deve responder:

- A posição dos caracteres que não são letras sem acento nem algarismos. O `_`, por exemplo, vem antes das letras se o jogo compara os nomes em minúsculas, e depois delas se compara em maiúsculas. Isso só pesa quando dois nomes diferem nesse ponto, como `MR09G_P` e `MR09GR_P`, que estão na mesma pasta e trazem 6 arquivos em comum, idênticos nos dois.
- Uma pasta cujo nome é o começo do nome de outra, como `Smooth Combat` e `Smooth Combat - No Slow Motion`: a ordem depende de o jogo comparar o caminho inteiro ou uma pasta por vez.
- Paks com um número antes do `_P`, como `A2_Hair_Red_2_P`. Na UE 4.26, eles têm prioridade maior que a dos outros, seja qual for o nome. Os dois mods instalados com esse formato não trazem arquivos em comum com outros.
- Um pak sem o final `_P`, um pak sem container e um pak de `LogicMods` contra um de `~mods`.
- Arquivos que ficam no `.pak`, fora do container, como um `.ini`. A engine os procura por outro caminho, e pela UE 4.26 a ordem deles pode ser a oposta.

O que o programa faz com isso:

- A tela Arquivos em comum, a lista de mods, o `sbmod scan`, o `sbmod conflicts` e o aviso da instalação dizem qual mod vale em cada arquivo em comum. A lista de mods e o `sbmod scan` apontam os mods que hoje não têm efeito nenhum.
- A resposta só sai quando o caso foi medido e todas as formas plausíveis de o jogo ordenar os nomes concordam: o caminho inteiro comparado em minúsculas, em maiúsculas, ou uma pasta por vez, como o Windows as lista. Nos casos da lista acima, o programa diz que não dá para saber e por quê. É um problema conhecido, descrito no [README](../README.md#problemas-conhecidos).
- O pacote de um merge se chama `00_Merged_P` por padrão. Com `ZZ_` no começo, ele perderia para qualquer outro mod ligado que trouxesse os mesmos arquivos.

## Duas cópias do mesmo asset no mesmo trio: vale a do container

Alguns mods, como os do Smooth Combat, trazem cada arquivo duas vezes: no container (`.ucas`) e, em formato legacy, no `.pak`. No teste 8 do [roteiro](TESTES-NO-JOGO.md), cada cópia da tabela de dicas da tela de carregamento trazia uma dica diferente, e apareceu a do container, a do Modo de Fotografia. É a cópia que o SBModKit lê; a do `.pak` ele ignora quando as duas existem. O trio também carregou com arquivos dentro do `.pak`, que nos paks do teste 1 ia vazio.

O pak do teste, gerado por `sbmod lab copias`, tem o mesmo formato do pak do BetaBurst: versão V8B, montagem em `../../../`, sem compressão nem criptografia. No BetaBurst, em que as duas cópias do show da sequência de estocadas aprimorada são diferentes, vale então a do container.

Nenhum mod instalado traz um pacote só no `.pak`. O único arquivo que existe só no `.pak` é o `DefaultGame.ini` do Fast-Intro, que não é um pacote, então a pergunta não se aplica a ele.
