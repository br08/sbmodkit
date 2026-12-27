# F4: editar um mod

`sbmod edit <mod>` gera uma versão do mod sem alguns grupos de mudanças ou com valores trocados. O mod original não é tocado, e nada é instalado.

```text
sbmod edit all-in-one --off 1                      desliga o grupo 1 do diff
sbmod edit all-in-one --off traje --off "asa do"   ou por um trecho do título
sbmod edit all-in-one --off c115b463f2             ou só uma mudança, pelo código que aparece em diff --raw
sbmod edit all-in-one --off 1 --dry-run            mostra o que seria feito, sem gerar nada
sbmod edit all-in-one --set "EffectTable/SkillDamage_EveLink/CalculationValue=-1,5"
sbmod edit all-in-one --set c115b463f2=-1,5 --out MeuMod
sbmod edit all-in-one --off 1 --out MeuMod --replace  grava por cima de outro pacote com esse nome
sbmod edit all-in-one                              só conserta as células malformadas do mod
sbmod edit all-in-one --off 1 --keep-broken-json   copia essas células como estão
sbmod edit "D:\Downloads\Mod-123.zip" --off 2      um mod que não está instalado: zip, 7z, rar, .utoc ou pasta
sbmod edit "D:\Downloads\Cores.7z/Azul_P" --off 2  um dos mods de um arquivo que traz vários
```

O pacote sai em `out/<nome>/`: o trio `.utoc`/`.ucas`/`.pak` e um `manifest.json`. O nome padrão é `<mod>_edited_P`; o final `_P` é acrescentado aos arquivos se faltar, porque é ele que dá prioridade ao pacote. No programa e na pasta em `~mods`, o pacote aparece com o nome que você digitou. Gerar de novo com o mesmo nome passa por cima do pacote anterior, se ele for uma edição do mesmo mod. Se o nome já é de outro pacote, feito de outros mods ou de outro tipo, ou de uma pasta com arquivos que não são de um pacote, o comando recusa, e `--replace` grava por cima.

## Como o pacote é feito

Cada tabela é refeita a partir da do jogo instalado, com as mudanças que continuaram ligadas. Nada da tabela do mod vai de carona: se ela é de uma versão antiga do jogo, o resto vem da atual.

Os valores são copiados direto do arquivo do mod, com o mesmo tipo e a mesma precisão. Num JSON embutido, só o que mudou é reescrito; espaços e ordem dos campos continuam como no jogo.

Malhas, texturas, sons e Blueprints são copiados inteiros.

## O que é conferido

Antes de gravar, o programa relê o pacote pronto e o compara com o jogo. A diferença tem de ser **exatamente** a lista de mudanças aceitas. Se algo faltar, sobrar ou tiver outro valor, o pacote é descartado e a mensagem mostra cada endereço divergente. O `retoc verify` também precisa aprovar o container.

Nos arquivos copiados inteiros, os dados têm de ser idênticos e os nomes, imports e objetos do original têm de estar todos lá.

## O que sai junto

Desligar uma mudança pode obrigar a desfazer outras. O programa calcula isso e mostra em "Isso também desfaz":

- **Citação quebrada.** Se o grupo desligado criava uma linha, as mudanças que passaram a citá-la também saem, em cadeia.
- **Linha que volta a ser citada.** Se o mod tirava uma linha e desfazer a mudança traz de volta uma citação a ela, a linha também volta.
- **Elementos repetidos.** Numa lista em que a mesma chave aparece duas vezes, as mudanças são ligadas e desligadas juntas, porque o que distingue os repetidos é a posição.

## Células malformadas

Alguns mods trazem células em que o autor fechou a lista antes da hora, e o jogo descarta uma célula assim inteira ([F2](F2-DIFF.md#avisos)). No pacote, elas saem consertadas, com as partes numa lista só, e o programa mostra cada uma antes de gerar. Se o mod tem alguma, `sbmod edit <mod>` sem `--off` nem `--set` já serve: gera o mod igual, só com o conserto.

`--keep-broken-json` copia essas células como estão no mod. Os números dos grupos e os códigos continuam os que o `diff` mostra, mas uma célula assim vai inteira ou não vai: desligar uma das mudanças dela a deixa toda como no jogo, e trocar só um valor lá dentro é recusado. Uma célula digitada inteira com `--set` vale como foi digitada, com ou sem o conserto.

## Trocar um valor

`--set` aceita o código da mudança ou o endereço `Tabela/Linha/Campo`. O campo se escreve como no diff, inclusive dentro de JSON: `ResultTargetCommonEffect[Alias=SkillDamage_Eve].CalculationValue`. Vale para qualquer tabela do jogo, mesmo uma em que o mod não mexe.

- O tipo é o do valor atual. Números aceitam vírgula; sim/não e True/False valem igual; um valor de enum que não existe é recusado, com sugestões.
- Digitar o valor do jogo desfaz a mudança do mod.
- Para acrescentar um elemento a um JSON, digite o JSON inteiro da célula. Só o que ficar diferente conta como mudança.
- Vetores, textos traduzidos e arrays inteiros não podem ser digitados.

## O manifesto

`manifest.json` registra o que é preciso para refazer o pacote: os mods de entrada com o SHA-256 de cada arquivo, o build do jogo, as decisões (o que foi desligado, por quê, e os valores digitados), as células consertadas, a versão das ferramentas e das regras e o SHA-256 do que saiu. O mesmo pedido gera sempre os mesmos bytes.

## Limites

- **Arquivos que dependem de outro mod.** Trajes costumam usar materiais de um mod "obrigatório" à parte. Ao copiar um arquivo desses, a ligação com o outro mod se perderia, então o programa recusa e explica. Dos 122 mods testados, 78 estão nesse caso; as tabelas não são afetadas.
- **Tabela velha continua ligada por padrão.** O programa avisa quando um grupo parece ser só isso, mas quem decide é você.
- **Ordem das linhas e propriedades da tabela.** Se um mod as muda, vale a do jogo, com aviso. Nenhum mod testado muda as propriedades de propósito.

## Tempo e memória

Editar o All-in-One, que traz as duas maiores tabelas, leva cerca de 30 s e chega a 1,5 GB de memória. Uma tabela de menos de 1 MB em disco vira centenas de MB ao ser aberta, porque cada célula vazia também conta.
