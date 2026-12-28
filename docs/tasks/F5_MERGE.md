# F5: juntar mods e instalar

`sbmod conflicts` mostra o que os mods ligados disputam e qual deles vale hoje em cada arquivo. `sbmod merge` junta vários num pacote só, valor a valor. `sbmod install` põe o pacote no jogo e tira os mods que ele substitui.

```text
sbmod conflicts                                      todos os mods ligados
sbmod conflicts RemoveSlowMotion DeadEnemy           só entre estes
sbmod merge RemoveSlowMotion DeadEnemy               o pacote sai como 00_Merged_P
sbmod merge A B C --dry-run                          só o relatório
sbmod merge A B C --resolutions res.json             com as decisões num arquivo
sbmod merge A B C --prefer B                         nos conflitos, vale o B
sbmod merge A B --out Antigo_P --replace             grava por cima de outro pacote, ou de uma cópia guardada, com esse nome
sbmod merge A B C --ignore-suspect A                 ignora o que em A parece ser só tabela velha
sbmod merge A B C --keep-broken-json                 copia as células malformadas como estão nos mods
sbmod install 00_Merged_P                            mostra o plano e pede confirmação
sbmod install 00_Merged_P --disable OutroMod
sbmod install 00_Merged_P --disable-method zip       os mods que saem viram zips
sbmod install 00_Merged_P --backup D:\Cópias          numa reinstalação, guarda antes a versão anterior
sbmod rollback                                       lista as instalações feitas
sbmod rollback 00_Merged_P                           desfaz a instalação mais recente do pacote
sbmod rollback 00_Merged_P --delete-package          e apaga o pacote também da pasta de saída
sbmod rollback 00_Merged_P --backup D:\Cópias          guarda antes uma cópia da versão instalada
sbmod rollback "…/SbModKit/instalacoes/2026-12-14 20-15-03 00_Merged_P.sbmodkit.json"
```

O nome de `--out`, ou o do campo ao lado de **Gerar pacote**, é o nome com que o pacote aparece no programa e o da pasta dele em `~mods`. Os arquivos levam também o final `_P`, se você não o digitou: sem ele, o pacote perderia para qualquer mod que o tenha ([a regra](F0_FERRAMENTAS.md#qual-mod-vale-quando-dois-trazem-o-mesmo-arquivo)). A pasta dele na pasta de saída tem o nome dos arquivos, e é por ele que os outros comandos o acham.

## O que é conflito

Dois mods mudarem o mesmo arquivo, ou a mesma linha, não é conflito. Conflito é os dois quererem deixar **a mesma entrada** de jeitos diferentes. O merge parte da tabela do jogo e aplica as mudanças de todos.

| Mod A | Mod B | Resultado |
|---|---|---|
| muda um valor | muda outro, na mesma linha ou não | junta sozinho |
| muda um valor para 2 | muda o mesmo para 2 | junta sozinho |
| muda um valor para 2 | muda o mesmo para 3 | conflito só nesse valor |
| cria uma linha | cria a mesma, igual | junta sozinho |
| cria uma linha | cria a mesma, diferente | junta campo a campo; conflito só nos campos que divergem |
| tira uma linha | mexe nela | conflito na linha |
| mexe num item de um array com chave | mexe em outro item | junta sozinho |
| mexe num array sem chave | mexe no mesmo array | conflito no array inteiro |
| mexe num campo de um JSON | mexe em outro campo do mesmo JSON | junta sozinho |
| troca uma textura | troca a mesma por outra | conflito no arquivo |
| troca uma textura | troca pela mesma textura | junta sozinho |

As células em que o autor de um mod fechou a lista antes da hora entram consertadas ([F2](F2_DIFF.md#avisos)), e o relatório mostra cada uma, com o nome do mod. Por isso elas também se juntam item a item: o All-in-One e o Modified Execution Damage trazem as mesmas 4, e nelas só um valor fica em disputa, em vez de células inteiras de texto.

Num array em que a mesma chave aparece duas vezes, o que distingue os repetidos é a posição. Se os mods não concordam sobre quais entram, saem ou mudam de lugar, o conflito é nessa parte da lista.

## Decidir os conflitos

Em cada conflito dá para escolher a versão de um dos mods, manter o que está no jogo ou digitar um valor. Num terminal, o programa pergunta um por um, com a opção de decidir todos os que faltam de uma vez.

Sem terminal, ele não gera nada: escreve um `res.json` com os conflitos e as opções e sai com o código 2. Preencha `choice` com o nome de um mod ou `vanilla`, ou escreva o valor em `value`, e rode de novo com `--resolutions`. Cada conflito é identificado pelo `id`, o mesmo código que aparece em `sbmod diff --raw`; o arquivo continua valendo se a ordem mudar.

Quando um dos lados parece ser só tabela velha, o conflito vem marcado e a sugestão é o outro lado.

Depois das decisões, o programa verifica se alguma mudança aceita cita uma linha que não vai existir. Se citar, ela também sai, com o motivo.

## O que vai no pacote

Tabelas são refeitas a partir das do jogo. Arquivos inteiros que só um mod traz são copiados como estão, inclusive ini. Antes de gravar, o pacote pronto é relido e comparado com o jogo, como na [edição](F4_EDICAO.md): se algo faltar ou sobrar, ele é descartado.

Um mod que traz arquivos dependentes de outro mod, como quase todo traje, não pode entrar num merge. Deixe-o instalado à parte; ele não disputa tabelas.

## Instalar e desfazer

`install`, `rollback` e a troca de perfil ([F9_PERFIS.md](F9_PERFIS.md)) são os únicos comandos que escrevem na pasta do jogo. O `install` também aceita um arquivo baixado; o que muda nesse caso está em [F9_DOWNLOADS.md](F9_DOWNLOADS.md#instalar).

1. O programa mostra o plano: que arquivos se movem, de onde e para onde.
2. Você digita `sim`. Sem terminal, é preciso repetir o comando com `--confirm` e o código do plano; se algo mudar no meio, o código deixa de valer. Se o Stellar Blade estiver aberto nessa hora, o programa avisa e não muda nada: feche o jogo e confirme de novo.
3. O pacote é copiado para `~mods/<nome>/`, com o [nome que ele tem no programa](F9_DOWNLOADS.md#a-pasta-de-cada-mod). Se ele já está instalado, fica na pasta em que está. Os mods que ele junta e os de `--disable` saem de um destes jeitos, escolhido com `--disable-method`. Uma versão anterior do mesmo pacote é apagada de `~mods`, porque reinstalar não é desativar; com `--backup <pasta>`, ela vai antes para a pasta escolhida, e o plano avisa quando ela não existe em nenhum outro lugar. Só saem os arquivos do pacote: outra coisa que você tenha posto na pasta dele fica. Se a versão instalada tem os mesmos arquivos de jogo que a nova, como um pacote gerado de novo com as mesmas escolhas, o plano diz que para o jogo nada muda:

| Método | O que acontece com cada mod que sai |
|---|---|
| `move` (o padrão) | vai para `Paks/~mods_disabled/`, com `.disabled` no fim do nome de cada arquivo; se a pasta dele em `~mods` fica vazia, ela sai, e o `rollback` a cria de novo |
| `rename` | fica onde está, com `.disabled` no fim do nome de cada arquivo |
| `zip` | vira `<nome do mod>.zip`, na pasta dele, com os arquivos na raiz do zip; se o nome estiver ocupado, `<nome> (2).zip` |

Um pacote do SBModKit que sai, como o que o pacote novo edita, leva o `manifest.json` dele, por qualquer dos três métodos, e o `rollback` o devolve. Sozinho em `~mods`, o manifesto faria o pacote continuar na tela **Pacotes** como instalado, e a pasta dele não sairia. Com `rename`, um manifesto que já tem `.disabled` no nome fica como está. O `manifest.json` de outro programa, ou de outro pacote, fica onde está.

**Nada é sobrescrito, e nada se perde.** Com `move` e `rename`, nenhum arquivo é apagado. Com `zip`, os originais só saem depois que o zip é relido e o SHA-256 de cada arquivo bate com o do plano; ao desfazer, cada arquivo volta do zip, é conferido, e só então o zip sai. Um zip que não seja exatamente o que a instalação fez, como um do usuário com o mesmo nome, nunca é tocado. Se algum passo falhar, por exemplo porque o jogo está aberto, o que já foi feito é desfeito na hora, e as pastas que a instalação tinha criado e que ficaram vazias saem.

Se outro mod que traz arquivos do pacote continuar ligado, o plano avisa e diz quem valeria nesses arquivos, o pacote ou ele, e `--disable` o tira também. De cada arquivo, o jogo usa a versão do mod que vem primeiro em ordem alfabética, pela pasta e pelo nome do arquivo ([F0_FERRAMENTAS.md](F0_FERRAMENTAS.md)). Gerar de novo com o mesmo nome passa por cima do pacote anterior, se ele juntar os mesmos mods; se o nome é de outro pacote, ou se o que está lá é uma cópia guardada com `--backup`, o `merge` recusa sem `--replace`, como o `edit`. Por isso o pacote do merge se chama `00_Merged_P` por padrão: com algarismos no começo, ele vem antes dos outros mods. Com `ZZ_`, perderia para todos eles.

O `.disabled` no nome é o que tira o mod do jogo. A Unreal procura arquivos `.pak` em todas as subpastas de `Paks`, e é por isso que os mods funcionam em qualquer pasta dentro de `~mods`. Um mod só mudado de pasta provavelmente continuaria sendo carregado.

`~mods_disabled` é só para mods desativados: nada mais vai para lá. Cada instalação deixa um registro em `%APPDATA%\SbModKit\instalacoes`, qualquer que seja o método e venha ela da janela ou da linha de comando, também no WSL ([F8_INTERFACE.md](F8_INTERFACE.md#onde-ficam-as-coisas)); os das versões anteriores, que ficavam em `~mods_disabled`, continuam sendo lidos. Com ele, `rollback` devolve a pasta de mods ao que era: os mods voltam, e a cópia do pacote é apagada de `~mods`, qualquer que seja o método. Se ela não existe igual em nenhum outro lugar, conferida pelo SHA-256, como depois de gerar o pacote de novo com o mesmo nome, ou se mudou depois da instalação, o plano avisa que essa versão se perde, e `--backup <pasta>` guarda antes uma cópia dela, numa pasta nova com o nome do pacote. Com `--delete-package`, o pacote sai também da pasta de saída, no fim, se ela ainda guarda a versão instalada; as escolhas com que ele foi feito, que ficam no manifesto, saem com ele. O `rollback` aceita o nome do pacote, como no comando que o `install` mostra no fim, e desfaz a instalação mais recente dele que ainda não foi desfeita; o plano diz de quando ela é. Se o mesmo pacote foi instalado duas vezes sem `rollback` no meio, o primeiro `rollback` tira a versão nova e devolve a anterior inteira: o que ela tem igual à nova, como o `.pak`, fica onde está, e o resto volta da cópia guardada com `--backup` ou da pasta de onde ela foi instalada, se lá ainda houver uma igual. Se falta a cópia de algum arquivo de jogo dela, nada dela volta, e o pacote sai do jogo, porque um pacote pela metade pode impedir o jogo de abrir; o plano avisa antes. O `manifest.json`, que o jogo não lê, não faz falta: sem a cópia dele, a versão anterior volta sem ele, e, se os arquivos de jogo das duas são os mesmos, o pacote fica como está. O segundo devolve o que havia antes das duas. Se uma troca de perfil desligou o pacote, o `rollback` é recusado até ele ser ligado de novo: os mods originais voltariam, e o pacote ficaria perdido em `~mods_disabled`. O caminho do registro também serve, e `rollback` sem nada lista as instalações. O registro também guarda o que o `rollback` fez e as pastas que a instalação criou, como a do pacote em `~mods` e as dos mods em `~mods_disabled`. No fim do `rollback`, saem as que ficaram vazias, e o plano as lista antes da confirmação. Uma pasta que já estava vazia antes da instalação, ou que tem qualquer coisa dentro, fica. As instalações feitas antes desta versão não guardam essa lista, e o `rollback` delas não tira nenhuma pasta. Cada cópia passa por um arquivo temporário e só ganha o nome final com o hash conferido. Se uma instalação falha no meio, o que ela já tinha copiado e conferido é apagado, porque o pacote continua inteiro na pasta de saída. O código de confirmação muda com o método, com `--delete-package` e com `--backup`, então uma confirmação dada para um plano não vale para outro.

## O par do plano

`RemoveSlowMotion_P` e `DeadEnemy_NoSlowMo_P` trazem a mesma `CharacterDeadTable`, e sem merge só um deles funciona: o RemoveSlowMotion, cuja pasta vem antes em ordem alfabética. Juntos, são 1 157 mudanças: 1 088 que só um faz, 69 que os dois fazem igual e **nenhum conflito**. O merge leva menos de 4 s.

## Limites

- **Juntar valores não é juntar intenções.** Se um mod dobra o dano e outro dobra a vida do inimigo, os dois entram, e o efeito combinado pode não ser o que você quer.
- **Tabela velha dentro das linhas.** Por enquanto só linhas que faltam são reconhecidas como tabela velha. Valores antigos dentro das linhas dependem de um snapshot da versão anterior do jogo e ficam para a F7.
- **Arquivos inteiros.** Dois mods que trocam a mesma malha ou textura exigem escolher um.
