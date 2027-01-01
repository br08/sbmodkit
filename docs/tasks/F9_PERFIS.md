# F9: perfis de mods

Um perfil guarda que mods de `~mods` estão ligados e onde fica cada um, para trocar de um conjunto para outro de uma vez e voltar depois.

**Aceite:** salvar o conjunto atual, trocar para outro perfil e voltar, com `~mods` idêntica ao que era, byte a byte.

## Como usar

Na janela, tela **Perfis**:

1. Dê um nome ao conjunto que está ligado e use **Guardar**, ao lado do campo.
2. Monte outro conjunto, ligando e desligando mods na tela **Mods** ([F9_LIGAR.md](F9_LIGAR.md)) ou à mão, e guarde-o com outro nome. Se mexer à mão, aperte **F5** para a janela ler a pasta de novo.
3. Daí em diante, escolha um perfil na lista, e a tela diz o que a troca faria. **Trocar…**, ou dois cliques no perfil, leva de um para o outro: a confirmação mostra o que entra e o que sai, e só troca depois de você confirmar, com o jogo fechado. Se ele estiver aberto, a confirmação já avisa ao abrir, e nada muda.

Se faltam no jogo mods do perfil, **Trocar…** pergunta antes se é para procurá-los na pasta de downloads, a mesma da tela **Downloads**:

- **Procurar nos downloads** põe os achados na própria troca. A confirmação mostra de que arquivo baixado vem cada um, e nada muda antes dela. Se o programa não sabe qual é a pasta, ele a pede.
- **Trocar sem eles** segue com o que há no jogo.
- **Agora não** fecha a pergunta, e nada muda.

Num perfil que já está em uso, menos os mods que faltam, o botão é **Procurar o que falta…**.

Na linha de comando:

```text
sbmod profile                          lista os perfis, qual está em uso e o que cada troca faria
sbmod profile save "Combate"           guarda os mods ligados agora (--replace guarda por cima)
sbmod profile use "Combate"            mostra o plano e, confirmado, troca (--search-downloads procura nos downloads os mods que faltam)
sbmod profile undo                     desfaz a última troca, ou o último toggle, folders ou rename
sbmod profile rename "Combate" "Luta"  muda o nome
sbmod profile delete "Luta"            apaga o perfil; os mods ficam onde estão
```

Aqui também a troca só acontece com o jogo fechado: com ele aberto, o comando avisa e não muda nada. Se faltam mods e o comando não recebeu `--search-downloads` nem `--confirm`, ele faz a mesma pergunta da janela; sem um terminal para responder, segue sem procurar e diz qual é a opção.

Para desligar um mod à mão, sem tirá-lo de `Paks`, ponha `.disabled` no fim do nome dos três arquivos dele. Arrastá-lo para `~mods_disabled` sem mudar o nome não basta: o jogo procura mods em todas as subpastas de `Paks`. O programa aponta os que estão assim.

Se o conjunto de agora não está em nenhum perfil, a troca avisa e, na janela, oferece guardá-lo antes. Sem isso, só dá para voltar a ele desfazendo a última troca.

## O que entra num perfil

- **Os mods em pak de `~mods`**, inclusive os pacotes do SBModKit. Os de LogicMods, do UE4SS e do CPS não entram: cada um se liga de um jeito próprio, e a troca só mexe em `~mods`.
- **O conteúdo e o lugar de cada um.** O conteúdo é a impressão digital do inventário. O lugar importa porque a pasta e o nome do arquivo decidem qual mod vale.
- **Os que estão em `~mods` com `.disabled` no nome**, que voltam a ficar assim.

Cada perfil é um JSON em `%APPDATA%\SbModKit\perfis`, também para o `sbmod` no WSL, e o nome do arquivo é o nome do perfil. Os caminhos são guardados a partir de `~mods`, então o perfil continua valendo se o jogo mudar de pasta, e um arquivo copiado de uma pasta para a outra serve nas duas. Um arquivo danificado é apontado na lista e não impede de usar os outros.

## O que a troca faz

1. O que está ligado e não é do perfil vai para `~mods_disabled`, com `.disabled` no nome.
2. Cada mod do perfil é achado pelo conteúdo, onde quer que esteja, e volta para o lugar exato que tinha. A exceção é o que já está na [pasta com o nome dele](F9_DOWNLOADS.md#a-pasta-de-cada-mod): essa pasta vale no lugar da guardada, e um perfil antigo não traz de volta os nomes de antes.
3. Os mods que faltavam e foram achados nos downloads, se você mandou procurar, são copiados para o lugar que o perfil guardou. O arquivo baixado só é lido. Se as pastas ganharam o nome dos mods depois que o perfil foi guardado, eles vão para a pasta com o nome deles, pelo mesmo motivo do passo 2.
4. Saem as pastas que ficaram vazias, em `~mods` e em `~mods_disabled`. As que já estavam vazias quando o perfil foi guardado ficam.

Fora as cópias do passo 3, só há movimentos: nenhum arquivo é apagado nem recompactado. Como na instalação, o plano é mostrado antes, só vale com o código de confirmação dele, e, se um passo falha, os que já foram feitos são desfeitos.

Se dois mods trocaram de lugar entre si, um deles espera com um nome que o jogo não lê. Ele não passa por `~mods_disabled`, que é só para mods desativados.

## Casos que precisam de regra

| Caso | Regra |
|---|---|
| Um mod foi atualizado depois que o perfil foi guardado | Vale o de mesmo nome, e o plano avisa. Se ele já está ligado em outra pasta, fica onde está. Se há duas versões que servem igualmente, nenhuma é escolhida, e ele conta como faltando. |
| Um mod do perfil não existe mais | O programa pergunta se é para procurá-lo na pasta de downloads. Se não for, ou se ele não estiver lá, o plano diz qual falta, e se há um arquivo compactado com o nome dele em `~mods` ou `~mods_disabled`. A troca pode ser feita sem ele. |
| O mod que falta está nos downloads | Vale primeiro o de mesmo conteúdo, com qualquer nome, e volta com o nome e a pasta que tinha. Se só há outra versão, com o mesmo nome, ela entra, e o plano avisa. Se há duas versões ou mais, e nenhuma é a guardada, nenhuma é escolhida, e o plano diz em que arquivos estão. |
| Um arquivo baixado que não abre | Os outros são aproveitados. Se ainda falta algum mod, o plano diz que arquivo não foi lido. |
| Mods compactados, em `~mods` ou `~mods_disabled` | A troca não toca em zips. Extrair e compactar de novo não devolveria os mesmos bytes, e o aceite deixaria de valer. Um mod que só existe num zip conta como faltando, e o plano diz onde está o zip, para você extraí-lo antes se quiser. |
| Textos, imagens e trios incompletos | Ficam onde estão. |
| Pacote do SBModKit | Sai inteiro, com o `manifest.json`. Sozinho em `~mods`, o manifesto faria o pacote parecer instalado. |
| Desfazer uma instalação cujo pacote o perfil desligou | É recusado, com a explicação. Os mods originais voltariam, e o pacote ficaria perdido em `~mods_disabled`. Com o pacote ligado de novo, o `rollback` funciona como antes. |
| Queda de energia no meio, ao trocar ou ao desfazer | O registro é gravado antes do primeiro passo, e desfazer continua de onde parou. Até a troca ser desfeita, o programa recusa outra troca, uma instalação ou um `rollback`. |
| Uma instalação ficou pela metade | A troca, ou desfazer uma, é recusada até ela ser desfeita. |

## Voltar atrás

Voltar é trocar para o perfil de antes. Para quem não o guardou, a última troca também pode ser desfeita (**Desfazer…**, ou `sbmod profile undo`), se nada mudou de lugar depois. Um mod ligado, desligado ou renomeado na tela **Mods** e a mudança do nome das pastas entram na mesma fila, e contam como a última mudança. Os registros ficam em `instalacoes`, com o final `.sbmodkit-troca.json`, que as versões anteriores do programa ignoram.

Ao desfazer uma troca que trouxe mods dos downloads, as cópias saem do jogo, como ao desfazer a instalação de um download. Não vão para `~mods_disabled`, porque desfazer não é desativar. Isso só acontece se o arquivo baixado ainda existe, com o mesmo conteúdo, e se os arquivos do mod não mudaram. Sem isso, a cópia do jogo pode ser a única, e desfazer é recusado, com a explicação. Trocar para outro perfil continua possível: aí esses mods vão para `~mods_disabled`, como os outros.

## O que foi verificado

- **Aceite**, num jogo falso com trios feitos pelo `retoc`, a varredura de verdade, um pacote instalado, um zip, um texto, um trio incompleto, um mod renomeado e uma pasta vazia: `~mods` volta igual.
- **500 instalações sorteadas**, com cópias do mesmo mod, versões que disputam um caminho e mods que trocam de lugar. Em cada uma: ir e voltar, falhar num passo qualquer e ser interrompida num passo qualquer. A volta interrompida tem um teste à parte, que para em cada um dos passos.
- **Ensaio com a instalação real copiada** para uma pasta temporária, com os `.ucas` ocos e os dois registros em uso: 120 mods saem, 3 entram, e na volta `Paks` inteira fica igual. Repetido no NTFS, pelo WSL e como programa do Windows, onde planejar e trocar levam menos de 1 s cada.
- **Como programa do Windows**, com a mesma estrutura de pastas e arquivos pequenos: com dez perfis guardados, a lista leva cerca de 2 s, e a troca de 118 mods, menos de 1 s. A primeira medida da lista deu 8 s, porque o Windows ia ao disco a cada caminho com `~`; o plano passou a ler as duas pastas de uma vez.
- **O comando**, noutra cópia da instalação real: 117 mods saem, a troca é desfeita, refeita, e o perfil de antes volta. Nas duas voltas, o conteúdo, o nome e a data de cada arquivo são os de antes; só a data das pastas muda, porque algo foi movido nelas.
- **A tela**, sem janela, com o mouse e o teclado e o instalador de verdade num jogo falso: guardar, trocar e voltar deixa `~mods` igual; uma troca que falha no meio devolve tudo e diz por quê na própria janela; Esc não mexe em nada.
- **O que vem dos downloads**, com zips feitos pelo `retoc` e a leitura de verdade: um mod igual com outro nome, outra versão, duas versões que servem, um que não está lá e um zip estragado. A troca falha e é interrompida em cada um dos passos, a volta também, e as pastas ficam sempre como eram. Só o plano, sem trocar, também foi feito com a instalação e os downloads de verdade: de 42 mods que faltavam num perfil antigo, 40 foram achados, 6 deles em outra versão.
- **No jogo**, com a instalação de verdade, no Windows: o conjunto do perfil é o que vale, e a volta deixa `~mods` com os mesmos arquivos ([teste 10 do roteiro](../TESTES_NO_JOGO.md)).
