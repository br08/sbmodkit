# F0: o que aprendemos sobre as ferramentas

Tudo aqui foi medido com `retoc` 0.1.5, `repak` 0.2.3 e o build `cd3d0b17e6ee` do jogo. O que ainda depende do jogo aberto está marcado como **pendente**.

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

## Prioridade entre dois paks de `~mods`: **pendente**

O jogo não registra a ordem de montagem em nenhum log que tenhamos encontrado. O que se sabe:

- O `retoc` assume que vence o último nome de arquivo em ordem alfabética. É o modelo dele, não uma prova sobre o jogo.
- Pelo funcionamento conhecido da UE 4.26, o resultado pode ser o oposto para containers IoStore: os paks seriam montados em ordem decrescente de caminho e, com prioridade igual, valeria o último montado. Isso não foi conferido no código-fonte da engine, e o jogo usa uma versão modificada dela.

- Há um indício a favor da segunda hipótese: um conjunto de mods instalado numera a variante com `0_` e a versão base com `9_`. Isso só faz sentido se vencer a primeira pasta em ordem alfabética.

As duas hipóteses se contradizem, então a resposta tem de vir do jogo. O teste está pronto em [TESTES-NO-JOGO.md](TESTES-NO-JOGO.md). Até lá, o programa mostra os dois mods sobrepostos e não afirma qual vence.

## Duas cópias do mesmo asset no mesmo trio: **pendente**

Alguns mods, como os do Smooth Combat, trazem cada arquivo duas vezes: no container (`.ucas`) e, em formato legacy, no `.pak`. Com o IoStore ligado, a Unreal carregaria os pacotes só pelo container, e a cópia do `.pak` ficaria sem uso. Isso é conhecimento da engine, não foi conferido no jogo. O SBModKit lê a cópia do container e ignora a outra quando as duas existem.

`sbmod lab copias` gera um trio em que cada cópia da tabela de dicas da tela de carregamento traz uma dica diferente (teste 8 do [roteiro](TESTES-NO-JOGO.md)). O `.pak` dele tem o mesmo formato do pak do BetaBurst: versão V8B, montagem em `../../../`, sem compressão nem criptografia.
