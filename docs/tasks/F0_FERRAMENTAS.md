# F0: o que aprendemos sobre as ferramentas

Tudo aqui foi medido com `retoc` 0.1.5, `repak` 0.2.3 e o build `cd3d0b17e6ee` do jogo. As duas perguntas que só o jogo aberto respondia, qual pak vence e qual cópia vale, foram respondidas pelos testes 1 e 8 do [roteiro](../TESTES_NO_JOGO.md).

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

## Qual mod vale quando dois trazem o mesmo arquivo

A regra, medida no jogo pelos testes 1 e 11 do [roteiro](../TESTES_NO_JOGO.md), nesta ordem:

1. **Um número antes do `_P` passa na frente**, como em `A2_Hair_Red_2_P`. Entre dois com número, vale o maior: o 10 ganha do 9. O `_0_P` não conta como número; o `_1.3_P` conta. Um número colado em outra coisa, como em `_v1.3_P` ou `-435_P`, também não conta.
2. **Depois vêm os que terminam em `_P`**, ou em `_p`, e por último os sem esse final.
3. **Entre iguais, vale o caminho que vem primeiro**, a partir de `Paks`, comparado inteiro, caractere por caractere, sem diferenciar maiúsculas. Na prática: primeiro decide a pasta e, na mesma pasta, o nome do arquivo. Os símbolos como `#` e o espaço vêm antes dos algarismos, que vêm antes do `_`, que vem antes das letras; as letras acentuadas vêm depois de todas e diferenciam maiúsculas.

O que decorre disso:

- O `LogicMods` segue a mesma regra. A pasta dele vem antes de `~mods`, mas quase nenhum mod de lá tem `_P`, e por isso perde para um de `~mods`.
- Como se compara o caminho inteiro, `Smooth Combat - No Slow Motion` vem antes de `Smooth Combat`: o espaço vem antes da barra que separa as pastas.
- **Um asset só vale num container.** Num pak sem `.utoc`, ele perde para o de container, qualquer que seja o nome e, sozinho, nem é lido.
- **Nos arquivos soltos no `.pak`**, como textos e `.ini`, a ordem é a contrária: entre nomes de mesmo final, vale o **último**.
- Um mod com número antes do `_P` vence até o pacote `00_Merged_P`. O programa avisa antes de instalar.

Como foi medido:

- **Teste 1 do [roteiro](../TESTES_NO_JOGO.md).** Dos quatro paks, apareceu a dica do que está na primeira pasta, `SBModKit_A`. Os nomes dos arquivos estavam em outra ordem, então quem decidiu foi a pasta.
- **Confirmação com os mods instalados, em pastas diferentes.** Na `EffectTable`, o ESE-Shield, na pasta `ESE-Shield`, vence o All-in-One, na pasta `Modified Execution Damage`. A varredura do drone deixou os inimigos marcados por uns 8 s, o tempo do jogo original com a primeira melhoria da varredura: 3,5 s mais 5 s. Com o All-in-One, seriam uns 30 s, como mostrou o teste 2. O que conta é o tempo dos inimigos marcados; a onda da varredura leva 3,5 s com ou sem o All-in-One.
- **Confirmação com os mods instalados, na mesma pasta.** O Bloqueio Perfeito tirou 2 pontos de Equilíbrio, o valor do All-in-One. Na `SkillResultTable`, ele e o Modified Execution Damage estão na mesma pasta, e o `Eve-All-in-One-Mod_P` vence o `Modified Execution Damage_P` pelo nome do arquivo.
- O resultado concorda com um conjunto de mods instalado que numera a variante com `0_` e a versão base com `9_`. Também concorda com o funcionamento conhecido da UE 4.26 para containers IoStore: os paks são montados em ordem decrescente de caminho e, com prioridade igual, vale o último montado. O modelo do `retoc`, em que vence o último nome, não vale para este jogo.

- **Teste 11 do roteiro.** Vinte e dois casos numa abertura do jogo, com pares de paks que só diferem no detalhe medido. Cada par disputa um arquivo novo, e um script do UE4SS anotou qual deles o jogo leu. O caso de controle repetiu o teste 1. As respostas concordam com o que se conhece da UE 4.26: a prioridade sai do final do nome, e os empates, do caminho em minúsculas, só nas letras sem acento.

O que não foi medido:

- Um número com ponto contra outro número, e números com sinal ou com 0 antes do ponto, como `_0.5_P`.
- Nomes com caracteres fora do alfabeto latino, quando são eles que decidem.
- Arquivos soltos no `.pak` em nomes de final diferente: um com `_P` e outro sem, ou com números. No teste, eles estavam em paks sem container; a regra vale também para o `.pak` de um trio, que é o mesmo tipo de arquivo.
- Se um mod de `~mods` sem `_P` vale contra o próprio jogo. Os testes só compararam mods entre si. Pela regra, os paks do jogo, que também não têm `_P`, viriam antes dele.

O que o programa faz com isso:

- A tela Arquivos em comum, a lista de mods, o `sbmod scan`, o `sbmod conflicts` e o aviso da instalação dizem qual mod vale em cada arquivo em comum. A lista de mods e o `sbmod scan` apontam os mods que hoje não têm efeito nenhum.
- Nos casos da lista acima, o programa diz que não dá para saber e por quê.
- O pacote de um merge se chama `00_Merged_P` por padrão. Com `ZZ_` no começo, ele perderia para qualquer outro mod ligado que trouxesse os mesmos arquivos.

## Duas cópias do mesmo asset no mesmo trio: vale a do container

Alguns mods, como os do Smooth Combat, trazem cada arquivo duas vezes: no container (`.ucas`) e, em formato legacy, no `.pak`. No teste 8 do [roteiro](../TESTES_NO_JOGO.md), cada cópia da tabela de dicas da tela de carregamento trazia uma dica diferente, e apareceu a do container, a do Modo de Fotografia. É a cópia que o SBModKit lê; a do `.pak` ele ignora quando as duas existem. O trio também carregou com arquivos dentro do `.pak`, que nos paks do teste 1 ia vazio.

O pak do teste, gerado por `sbmod lab copies`, tem o mesmo formato do pak do BetaBurst: versão V8B, montagem em `../../../`, sem compressão nem criptografia. No BetaBurst, em que as duas cópias do show da sequência de estocadas aprimorada são diferentes, vale então a do container.

Nenhum mod instalado traz um pacote só no `.pak`. O único arquivo que existe só no `.pak` é o `DefaultGame.ini` do Fast-Intro, que não é um pacote, então a pergunta não se aplica a ele.
