# F11: a interface com a cara do jogo

**Situação: plano aprovado pelo usuário em 2026-12-29. As seis etapas estão prontas. A suíte com o jogo passou, e o [teste 16](../TESTES_NO_JOGO.md#16-a-janela-nova-no-windows-f11), na janela de verdade, foi feito em 2026-12-31.** O que a janela faz hoje está em [F8_INTERFACE.md](F8_INTERFACE.md).

A janela passa a ter o visual do menu do Stellar Blade: fundo de espaço quase preto, abas no topo, seleção branca com halo azul, laranja no que merece atenção e a roda das Habilidades para decidir os conflitos de uma junção.

É uma mudança de aparência e de navegação. O que se faz na janela, as regras do merge e tudo o que se grava na pasta do jogo continuam iguais.

## O que o usuário decidiu

Em 2026-12-29, com 12 protótipos em imagem:

- A roda é a tela principal dos conflitos em **Juntar Mods**.
- Um tema só, o escuro, como no jogo. O tema claro sai.
- Entram quatro coisas que a janela não tinha: o teclado desenhado em **Scripts e plugins**, o diagrama dos mods escolhidos em **Juntar Mods**, o "Segure para…" nas confirmações e a dica "Quer só tirá-lo do jogo?" ao apagar.

As imagens ficam em `out/prototipos-ui/`, e o que as gera, em `scratch/prototipos-ui/`. As duas pastas estão fora do git.

## O que muda em relação aos protótipos

As imagens mostram algumas coisas que a janela não teria como fazer, ou que atrapalhariam o uso:

| No protótipo | No plano | Por quê |
|---|---|---|
| **Tab** vai ao próximo conflito | **N** vai ao próximo sem decisão | Tab já passa de um botão a outro em qualquer janela. |
| Os conflitos têm nome de golpe, como "Bloqueio Perfeito", e uma frase que os explica | O nome vem de uma lista nova, `knowledge/moves.yaml`. A frase é o título que o grupo já tem hoje, como "Dano de equilíbrio das habilidades". Fora da lista, aparece o nome da linha | No protótipo, os nomes foram escritos à mão. Hoje um conflito só tem o endereço técnico. |
| Um ponto na roda para cada mudança que se junta sozinha | Até 24 pontos; o número certo fica no centro | Uma tabela real tem 980. |
| Letras e sinais nas teclas de pontuação | Essas teclas ficam sem nome no desenho, e a lista embaixo as identifica | O sinal muda entre o teclado brasileiro e o americano, e o UE4SS usa os nomes do americano. |
| A tela **Pacotes** dizia "291 decisões suas" | "291 mudanças suspeitas ignoradas" | Erro do protótipo: nenhuma delas foi decidida pelo usuário. A imagem já foi corrigida. |

## As peças

**Cores.** São as da folha de peças: fundo `#04070B`, azul do espaço `#0A1A2A`, seleção `#FFFFFF`, halo `#4AA3FF`, destaque `#F39A3F`, texto de apoio `#A3ADB4`, sem volta `#E86056`. Esta última está no contorno das caixas de erro e no botão de apagar um mod, o único do que não tem volta. O texto precisa de 4,5 para 1 de contraste com o que está atrás, também selecionado e no que está bloqueado. Ícones, contornos, a parte que anda das barras e o contorno do teclado precisam de 3 para 1. O que os testes medem, e com que fundo, está na [F8](F8_INTERFACE.md#como-foi-testado).

O contorno que conta é o do que se pode usar, como um botão, um campo ou o título de um bloco que abre e fecha. Ficam de fora, de propósito:

- as linhas em volta de um cartão, também na lista de mods, em que o texto já diz onde clicar, e as das caixas de recado, das etiquetas, das dicas, dos menus e das listas abertas: são enfeite;
- o contorno do que está bloqueado e a barra de rolagem bloqueada, que fica atrás de uma confirmação ou da espera;
- a faixa azul da seleção, porque o que se lê é o texto em cima dela;
- o cursor de digitar, que é quase branco num campo escuro, e as alças que o toque põe numa seleção;
- a barrinha da contagem, no topo, porque o número ao lado diz o mesmo.

**Cor nunca é o único sinal.** Toda caixa de aviso, laranja, ou de erro, vermelha, tem um triângulo com "!" à esquerda do texto, na cor dele e na altura da primeira linha. É enfeite para o leitor de tela, porque o texto já diz tudo. As caixas azuis, as etiquetas e as linhas soltas de texto ficam sem ele. Na roda, um conflito decidido também muda de desenho e de tamanho, e o selecionado tem um anel.

**Letras.** Rajdhani no texto, Saira Extra Condensed SemiBold nos números e Michroma no nome da janela e na versão do jogo, embutidas no executável. Número é uma contagem ou uma data que aparece sozinha (quantos mods estão ligados, no topo; quantas mudanças um grupo tem; quantos downloads há em cada filtro; quantos arquivos um conjunto tem em comum; os números de um pacote, com a versão do jogo; quantos mods um perfil tem; e, na troca para ele, quantos estão ligados e quantos ficariam) e o valor de uma mudança que é um número: na árvore de um mod, também na das células consertadas, e nas opções de um conflito, em **Juntar Mods**. Uma contagem no meio de uma frase e o que se digita num campo continuam na letra do texto. A licença delas (SIL OFL) vai junto, na pasta `licenses`. Um idioma com outro alfabeto usa a Inter, que já vem na janela, ou a letra do sistema.

**Fundo.** Um desenho próprio, feito para os protótipos. Nada é extraído do jogo.

**Movimento.** Das peças novas, só o anel do "Segure para…" e a passagem de uma roda a outra, que desliza por menos de um quinto de segundo. Hoje também se mexem o bloco da chave, que desliza ao ligar e desligar, a barra de andamento e o que já é dos controles do Avalonia, como a dica, que aparece aos poucos. Com a janela parada, só o cursor de digitar pisca.

Nada disso pede um pacote NuGet novo.

## A estrutura da janela

- **Abas no topo**, no lugar do menu lateral, na mesma ordem de hoje. Um ponto laranja diz que algo ali pede atenção, como um pacote feito para outra versão do jogo.
- **À direita**, quantos mods em pak estão ligados, de quantos, e o nome do perfil em uso. Se o conjunto não está em nenhum perfil, aparece "conjunto não guardado". Um clique leva à tela **Perfis**.
- **No rodapé**, a versão do jogo, o idioma e as teclas da tela aberta.
- **Barra de título** desenhada pela janela, como no protótipo. Só dá para conferi-la no Windows. Se arrastar, maximizar com dois cliques ou encaixar na borda falhar, ela volta a ser a do sistema, no escuro.
- **Em janela estreita** (até 960 × 600), o perfil sai primeiro, depois a barrinha da contagem. As seis abas ficam sempre à vista, sem texto cortado.

### Teclas

| Tecla | Onde | O que faz |
|---|---|---|
| **Q** e **E** | Todas as telas | Aba anterior e seguinte |
| **F5** | Todas as telas, menos a revisão da junção | Lê de novo |
| **F2** | Mods, Pacotes e Perfis | Muda o nome |
| **Esc** | Confirmações, campos de texto e revisão da junção | Agora não, sair do campo ou voltar |
| **A** e **D** | Roda | Roda anterior e seguinte |
| Setas, **N** | Roda | Outro conflito, ou o próximo sem decisão |
| **1** a **9** | Roda | Escolhe uma das opções |
| **0** | Roda | Limpa a decisão do conflito aberto |

Elas só valem quando não atrapalham: num campo de texto, a letra é digitada, e só vale o Esc, que sai dele, como um clique fora dele; com uma confirmação aberta, só valem as dela; com algo em andamento, nenhuma vale. Tudo o que uma tecla faz também dá para fazer com o mouse.

## A roda

Cada roda é uma tabela. No centro ficam o nome dela, quantas mudanças se juntam sozinhas e quantas são iguais nos mods. Em volta, um hexágono por conflito. À esquerda, o conflito escolhido, com as mesmas opções de hoje.

| Caso | O que acontece |
|---|---|
| Uma tabela com mais de 12 conflitos | Vira mais de uma roda, "1 de 3", "2 de 3"… Golpes da mesma família ficam na mesma, se couberem |
| Várias tabelas | Uma roda por tabela com conflito, e a próxima aparece na borda. As que se juntam sozinhas ficam numa lista recolhida |
| Dois mods trocam o mesmo arquivo inteiro | Esses conflitos têm uma roda deles, "Arquivos inteiros" |
| Nenhum conflito | A roda aparece só com os pontos, diz "Nenhum conflito", e já dá para gerar o pacote |
| Uma lista ou estrutura em disputa | Como hoje, sem o campo para digitar outro valor |
| Nomes que não cabem | Somem do desenho, menos o do conflito escolhido, que está sempre no título |
| Janela pequena | A roda encolhe até 340 px; abaixo disso, a próxima roda some da borda, e ficam os botões das setas |

**O que não se perde.** As decisões continuam ao trocar de roda, de tela ou de idioma, ao refazer a comparação e ao **Refazer** um pacote. Os botões para usar um mod em todos os que faltam, aceitar as sugestões, ignorar mudanças suspeitas e consertar células continuam na tela.

**Sem o mouse.** Os hexágonos são itens de uma lista de verdade, arrumados em círculo. Por isso as setas, o foco e o leitor de tela funcionam, e os textos passam pela tradução como os outros.

**O nome dos conflitos.** `knowledge/moves.yaml` liga o começo do nome da linha ao nome do golpe no jogo: `P_Eve_Sword_Normal_Guard2_1*` é Bloqueio Perfeito. Só entra na lista um nome que esteja nos textos do jogo. O endereço técnico aparece sempre, embaixo do título.

## As outras telas

- **Diagrama de Juntar Mods.** Os mods marcados em cima, as tabelas em que mexem no meio, o pacote novo embaixo. Sai do inventário, sem comparar nada. Mostra até 6 mods e 6 arquivos, primeiro os que mais de um mod traz; o resto vira "e mais N".
- **Arquivos em Comum.** O mesmo desenho, com o mod que vale hoje no alto e os que não valem embaixo.
- **Teclado de Scripts e plugins.** Só aparece se o script tem teclas. Branco para as dele, contorno azul para as de outro mod ligado, laranja para as disputadas. Mouse, controle e teclas que não estão no desenho ficam na lista, que continua completa.
- **Pacotes.** A lista fica à esquerda e o pacote escolhido à direita. O que aconteceria ao desfazer sai do registro já lido; o plano exato continua sendo o da confirmação.
- **Ao apagar um mod ligado**, a dica ao lado oferece a chave **Ligado**. Usá-la fecha a janela de apagar e desliga o mod, com a confirmação só se há aviso ou conflito.
- **Telas sem protótipo**, feitas com as mesmas peças: o jogo não encontrado, o andamento com **Cancelar**, os recados, a pergunta sobre os mods que faltam num perfil, as listas vazias, a reinstalação com cópia, **Substituir o que está lá** e mudar o nome.

## Segurar para confirmar

Vale em toda confirmação que muda a pasta do jogo: instalar, desfazer, ligar, desligar, trocar de perfil, desfazer uma junção, mudar o nome das pastas e apagar. Ligar e desligar só têm confirmação [se há aviso ou conflito](F9_LIGAR.md#quando-a-confirmação-aparece). A pergunta sobre os mods que faltam não muda nada, e continua com um clique.

- Segura-se por 1 segundo, com o mouse ou com Enter ou Espaço no botão. O anel mostra quanto falta.
- Soltar antes, sair de cima do botão, trocar de janela, passar o teclado a outro lugar ou mudar uma opção que refaz o plano cancela, e nada acontece.
- Completado o anel, é preciso soltar e apertar de novo para confirmar outra vez. Um botão segurado, ou uma tecla que se repete, vale uma vez só.
- Se a janela travar, o tempo parado não conta: quem deu só um clique ainda não teve como avisar que soltou.
- O botão bloqueado continua bloqueado: segurar não dispensa escolher onde guardar a cópia.
- Com o jogo aberto, a confirmação já o diz antes de alguém segurar o botão, e olha de novo a cada 2 segundos: o aviso some quando ele fecha. É só um aviso: o que decide é a conferência feita quando o anel se completa.
- Um leitor de tela aciona o botão direto, porque não tem como segurar.

## O que a etapa 1 fez

A janela tem um tema só, com as cores, as letras e o fundo dos protótipos. Nessa etapa, o menu lateral, os textos e o que cada botão faz continuaram os de antes.

| Onde | O que tem |
|---|---|
| `Palette.axaml` | Todas as cores e as letras, inclusive as que os controles do Avalonia leem e a paleta que o `App.axaml` entrega ao tema deles. O `ThemeTests` acusa uma cor ou uma letra escrita em outro arquivo da janela |
| `Styles.axaml` | As classes de texto, cartão, etiqueta, caixa de recado, botão e lista, a cor do texto selecionado e o contorno do teclado. O triângulo faz parte do desenho das caixas de aviso e de erro, e nenhuma tela precisa pedi-lo |
| `Switch.axaml` | O desenho da chave **Ligado**/**Desligado** |
| `HaloTextBlock` e `OutlineTextBlock` | O nome aberto, com o halo, e a linha da árvore de mudanças, que pinta de novo só o pedaço selecionado |
| `Assets/Background.svg` | O fundo. A janela usa o `Background.webp`, feito dele |

O que saiu diferente dos protótipos, e por quê:

- **A borda do planeta é mais escura**, e os cartões escurecem o que está atrás. Ao rolar, um texto pode parar em cima dela, e com o brilho do protótipo o contraste caía a 1,5 para 1. O tom foi escolhido para a janela em 4K, em que ela fica mais clara.
- **O til sai na Inter.** O da Rajdhani é quase reto, e `~mods` parecia "−mods". Ele foi tirado do arquivo da letra, o que a licença dela permite. Cada letra tem uma pasta em `Assets/Fonts`: com as três juntas, o Avalonia pegava o til e as setas de uma das outras duas.
- **O halo é feito de anéis**, sem desfoque, e só existe em quatro lugares: no item escolhido da lista de cada tela, na caixa marcada, na chave ligada e no nome do que está aberto. O brilho do anel e das linhas do mod que vale, no desenho de **Arquivos em Comum**, veio na etapa 3 e é outra coisa: uma linha azul, mais larga, atrás da branca.
- **Num grupo desligado, só o que está escrito fica mais apagado**, na cor do texto de apoio, e a chave aparece desligada. O cartão, os botões e os campos ficam iguais aos de um ligado. Antes, o grupo inteiro ficava mais transparente: a borda do planeta aparecia mais atrás dele, e o texto não passava no contraste.
- **Os títulos em laranja têm a suavização em tons da própria cor.** A de sempre, que usa os três pontos de cor da tela, deixava franjas verdes e vermelhas nos traços finos. O resto do texto continua com ela.

O que os protótipos não mostram, e como ficou:

- **O texto selecionado é branco**, sobre o azul `#1F5FA8`: 6,44 para 1. Na cor dele, o texto de apoio ficava em 2,82. Na árvore de mudanças, trocar a cor pelo Avalonia refaria a linha no tamanho do texto, e os números encolheriam. Por isso o `OutlineTextBlock` a deixa como está e pinta por cima.
- **O contorno do teclado fica do lado de fora** dos textos que se copiam, das abas, das caixas de marcar, das opções, das chaves e das linhas que abrem um grupo ou as mudanças dele. Por dentro, como o Avalonia o põe, ele cobria o começo e o fim do que está escrito. É uma linha azul com uma escura encostada nela, e uma contrasta com a outra em qualquer fundo. Um campo e uma lista que abre têm a própria borda azul no lugar dele.
- **A barra de rolagem é mais clara**, e o trilho da de andamento não deixa ver o fundo. Em cima da borda do planeta, as partes que andam caíam a 1,89 e a 2,27 para 1.

Rolar a lista com 144 mods, no pior caso, sem placa de vídeo, passou de 12 para 13,6 ms por quadro. O limite de uma tela de 60 Hz é 16,7 ms: antes, 95% dos quadros levavam até 15,5 ms, e agora, até 17,9. No Windows, com a placa de vídeo, isso ainda não foi medido.

## O que a etapa 2 fez

O menu lateral saiu. Em volta das telas há agora o topo, com as abas, a contagem e o perfil, o rodapé, com o idioma e as teclas, e a barra de título da janela. O que cada um mostra, e quando, está na [F8](F8_INTERFACE.md#em-volta-das-telas).

| Onde | O que tem |
|---|---|
| `ShellView` | O topo e o rodapé. Quando falta largura ao lado das abas, um `ContainerQuery` tira o perfil e depois a barrinha, pelo espaço que sobra, e não pela largura da janela: num idioma com nomes mais compridos, eles saem antes |
| `TitleBar` | A barra de título. Cada parte diz ao Windows o que é, pelo `ElementRole` do Avalonia. No botão direito, ela solta o mouse que o Avalonia prende à janela: sem isso, o menu dela só abriria com dois cliques. Para voltar à do sistema, basta tirar três coisas: ela, a margem de 32 px que o `ShellView` deixa para ela e, na `MainWindow`, o `ExtendClientAreaToDecorationsHint` com o `TitleBarDecorations` |
| `MainWindow` | As teclas das telas, num lugar só. Q e E são dela mesma; as outras, cada tela diz em `Shortcuts`, e o rodapé mostra a mesma lista. É também ela que tira o cursor de um campo, com um clique fora dele ou com Esc |
| `ModsStatus` | O que o topo diz, a partir da mesma leitura da tela **Perfis** |

O que saiu diferente dos protótipos, e por quê:

- **O rodapé tem um fundo próprio**, escuro e translúcido. Ele fica em cima da borda do planeta.
- **Uma tecla que a tela aberta não tem some**, em vez de ficar apagada: sem um mod aberto, não há F2. As que ela tem continuam à vista quando não valem, como enquanto se digita num campo.
- **Em Mods, só ficam parados o nome do mod e os botões dele, no alto, e o cartão de Gerar pacote, embaixo.** Com o topo e o rodapé, sobra menos altura, e em 960 px os avisos abertos empurravam esse cartão para fora da janela. Agora o arquivo, o efeito e os avisos rolam com o resto. Outro mod abre sempre do começo.
- **Os títulos em laranja das telas ficaram** até a etapa 3. Agora a aba diz o nome da tela, e em laranja fica o título do que está aberto nela. Uma tela ainda repete o nome: **Downloads**, em cima dos filtros, como no protótipo. **Juntar Mods**, que também o repetia na escolha dos mods, deixou de fazer isso na etapa 4.

## O que a etapa 3 fez

**Mods**, com a aba **Scripts e plugins**, **Downloads**, **Arquivos em Comum**, **Pacotes** e **Perfis** têm o mesmo desenho: a lista à esquerda, o que está escolhido à direita e, embaixo dele, um cartão parado com o que se faz com ele. Há duas exceções: **Arquivos em Comum** não tem esse cartão, e em **Mods** ele só aparece quando há o que editar. Nem todo botão que muda a pasta do jogo está nesses cartões. O que cada tela mostra, e onde ficam os outros botões, está na [F8](F8_INTERFACE.md#as-telas).

| Onde | O que tem |
|---|---|
| `ModDetailView` e `GroupView` | O mod aberto e o que um grupo faz. O mesmo `GroupView` serve ao lado da lista, numa janela larga, e dentro dela, numa estreita |
| `KeyboardView` e `KeyboardViewModel` | O teclado, em três partes que passam para baixo quando falta largura, e a lista de teclas. O lugar de cada tecla está no `KeyboardLayout` |
| `Diagram`, `DiagramView`, `DiagramPanel` e `DiagramLines` | O desenho de **Arquivos em Comum**: o que há nele, as peças, o lugar de cada uma e as linhas. **Juntar Mods** usa o mesmo |
| `DownloadsView` | Os filtros numa coluna, com a contagem de cada um, ou numa lista que abre |
| `PackagesView` | O pacote escolhido: os números, de que ele é feito e o que desfazer faria. O que desfazer faria vem do `Installer.ForeseeUndo`, que usa as regras do plano sem fazê-lo inteiro |
| `ProfilesView` | O perfil escolhido: quantos mods ficariam ligados e o que muda na troca |
| `MergedModsView` | Os mods de que um pacote é feito, igual em **Mods** e em **Pacotes** |
| `Scrolling` | O que faz a parte que rola voltar ao começo quando outro item é aberto |
| `HexIcon` e `SectionTitle` | O hexágono com o tipo do mod e o título de uma parte da tela |

O que saiu diferente dos protótipos, e por quê:

- **Em todas:** não há o botão redondo de ler de novo, porque **F5** está no rodapé, que também é um botão. No rodapé só aparecem as teclas que existem: o **Enter** dos protótipos ficou de fora.
- **Teclado:** as teclas têm um tamanho só, que cabe na menor janela, e não têm halo. A disputada também tem um ponto no canto, para não depender só da cor.
- **Arquivos em Comum:** o nome de cada peça do desenho fica embaixo do hexágono, porque ao lado ele não caberia com seis arquivos. O do mod que vale fica em cima, longe das linhas que descem dele. As partes da lista não se recolhem.
- **Pacotes:** os números são até quatro, com o dos arquivos copiados inteiros. As mudanças em tabelas e em shows somam num número só, e a frase embaixo diz quantos são de cada: com cinco cartões, a data não caberia no dela. Um mod que volta diz "volta ao jogo", e não a pasta. Um que o plano não traria de volta também aparece, com o que acontece com ele: já está no jogo, continua desligado ou não está mais lá. Quando o plano recusaria desfazer, a tela diz por quê, em vez do que ele faria. Um download não muda de nome.
- **Perfis:** há uma coluna para os mods que mudam de lugar e outra para os atualizados, quando há algum. Cada coluna mostra até sete nomes. Quantos mods faltam aparece já na lista.

O nome do que está aberto quebra em linhas no espaço que sobra ao lado do lápis e dos botões. Na primeira versão desta etapa, um nome comprido passava por cima da chave **Ligado** e de **Abrir a pasta**.

O que os testes de tela conferiam continua conferido. Mudou como eles chegam lá, porque escolhem o pacote ou o perfil antes de olhar, e o que procuram, onde o texto da tela mudou: **Guardar**, e não mais "Guardar o conjunto de agora"; a coluna dos atualizados, no lugar da frase que os contava; e "no lugar dos mods originais", em vez de "no lugar deles". As regras das letras e do idioma deixam de fora o que está escrito nas teclas desenhadas, que é o nome delas.

## O que a etapa 4 fez

**Juntar Mods** tem os dois passos de antes. Na escolha, a lista fica à esquerda e o desenho do que está marcado, à direita. Na revisão, as opções do conflito aberto ficam à esquerda, e a roda, à direita. O que cada parte mostra está na [F8](F8_INTERFACE.md#juntar-mods).

| Onde | O que tem |
|---|---|
| `MergeDiagram` | O desenho da escolha: os mods em cima, os arquivos no meio, com os disputados primeiro, e o pacote embaixo. Sai do que já foi lido de cada mod, sem extrair nada |
| `WheelLayout` | Quantas rodas são, o que fica em cada uma e o lugar de cada hexágono |
| `WheelViewModel` | Uma roda: a tabela, as contagens e os conflitos dela |
| `WheelView` | A roda à vista. O `WheelPanel` arruma em círculo os itens de uma lista de verdade, o `WheelFace` desenha o que fica atrás deles, e o `WheelNames` põe os nomes que cabem |
| `knowledge/moves.yaml` | O nome de 80 golpes. O arquivo diz como cada um foi achado |

O que saiu diferente dos protótipos e do plano, e por quê:

- **Todos os conflitos ficam num círculo só**, na mesma distância do centro, a partir do alto. No protótipo, os da mesma família formavam galhos em distâncias diferentes, o que não caberia com 12 numa roda de 340 px. Uma linha liga os vizinhos do mesmo golpe, e o nome deles aparece uma vez só.
- **O desenho dentro do hexágono diz se o conflito foi decidido**, com um visto ou com dois caminhos. No protótipo, ele mudava com o tipo do golpe, e só a cor separava o decidido do que falta.
- **As teclas A, D e 0 a 9 aparecem ao lado do que fazem**, e não no rodapé, que fica com **N** e **Esc**.
- **A roda não tem os raios** do protótipo: com os pontos e as linhas entre os golpes, eles só enchiam o desenho.
- **O nome dos mods em cima da revisão ocupa uma linha.** O que não cabe aparece com o mouse em cima, e cada opção também diz o mod dela. Numa janela de 600 px de altura, cada linha a mais ali tira uma opção da vista.
- **Os quadros de baixo** (células consertadas, mudanças suspeitas, avisos e arquivos que se juntam sozinhos) ficam em duas colunas embaixo da roda, ou numa só, quando falta largura.
- **A opção escolhida tem o halo menor**, o das caixas de marcar. Com o grande, a borda dela ficaria em 2,78 para 1 em cima da parte mais clara do fundo.

Depois do teste no Windows, em 2026-12-31, o usuário aceitou a etapa e pediu duas coisas, que entraram: **Desfazer seleção**, na escolha dos mods, e, na revisão, limpar uma decisão ou todas.

## O que a etapa 5 fez

As três confirmações (instalar ou desfazer, trocar os mods ligados e apagar) ocupam a janela inteira, em duas colunas, como nos protótipos. À esquerda fica o que há para ler e escolher; à direita, o resumo e o cartão com o botão de segurar. O que cada uma mostra está na [F8](F8_INTERFACE.md#as-confirmações).

| Onde | O que tem |
|---|---|
| `HoldButton` | O botão que só vale segurado. Um leitor de tela o aciona direto |
| `IConfirmation` | O que as três têm em comum: o título, o texto do botão, o que falta escolher e o recado |
| `ConfirmationFrame` e `ConfirmationCard` | As duas colunas, e o cartão da direita. Uma confirmação nova que use a moldura já vem com o botão de segurar |
| `ChangeRow` | Uma linha do que entra, sai ou muda, com o sinal |

O que saiu diferente dos protótipos, e por quê:

- **A chave da dica fica na própria janela de apagar**, e o texto diz para desligar ali. No protótipo, ele mandava usar a da tela **Mods**, com outra chave desenhada embaixo.
- **O que acontece com cada mod fica embaixo do nome**, e não à direita dele. As frases de verdade são maiores que as do protótipo, e em 960 px não caberiam ao lado.
- **A tecla Esc aparece no próprio botão "Agora não"**, porque a confirmação cobre o rodapé. O **Enter** não é anunciado: ele só vale com o teclado no botão, como em qualquer outro.
- **O que entra e o que sai aparece uma vez só**, à direita. No protótipo, o pacote estava nas duas colunas.
- **Numa troca, o que vem dos downloads fica à direita**, e os outros grupos, à esquerda, lado a lado. Se falta largura, como em 960 px, eles ficam um embaixo do outro.

## Etapas

Uma branch só, `feat/f11-visual`. Ao fim de cada etapa, a janela funciona inteira, as camadas 1 e 2 da [rubrica](../RUBRIC.md) passaram, este documento e o da F8 dizem o que mudou, e o usuário recebe as imagens das telas. A `main` só recebe a fase completa, para não ficar com o visual pela metade; o que entrar nela no meio do caminho é trazido para a branch no começo de cada etapa.

| Etapa | O que entra | Pronta quando |
|---|---|---|
| 1. Tema (pronta) | Cores, letras, fundo e estilos; sai o tema claro | O contraste passa, e todas as telas de hoje aparecem no visual novo |
| 2. Estrutura (pronta) | Abas, contagem, perfil, rodapé, teclas e barra de título | Tudo se alcança pelo topo e pelo teclado, em 1280 e em 960 px |
| 3. Dia a dia (pronta) | Mods, Scripts e plugins, Downloads, Arquivos em Comum, Pacotes e Perfis | Cada tela faz tudo o que fazia, e os textos não saem cortados |
| 4. Juntar Mods (pronta) | O diagrama, a roda e `moves.yaml` | Os três casos reais abaixo se resolvem só com o teclado e só com o mouse |
| 5. Confirmações (pronta) | "Segure para…" e a dica ao apagar | Nenhum caminho muda a pasta do jogo com um clique |
| 6. Jogo (pronta) | A suíte com o jogo e a janela de verdade, no Windows | A suíte passa sem nenhum teste pulado, os mods voltam ao que eram, e o teste 16 está anotado |

Casos reais para a etapa 4: All-in-One, ESE-Shield e Modified Execution Damage (8 conflitos em 2 tabelas); Black or White Kunoichi (3 arquivos inteiros); Sem Camera Lenta (nenhum conflito).

A etapa 6 é a camada 3 da rubrica. O roteiro dela, o teste 16, é curto: a barra de título, o encaixe na borda, o "Segure para…" e a rapidez ao abrir.

## Riscos

| Risco | O que fazer |
|---|---|
| Uma função de hoje sumir na mudança de lugar | Os testes de tela que existem continuam com as mesmas conferências. Só muda como acham a aba e como confirmam |
| Os testes do tema escuro perderem o sentido sem o claro | São adaptados, não apagados: passam a conferir o tema único, também com o Windows no claro |
| Halos e fundo pesarem na janela | Fundo em imagem pronta e halo sem desfoque ao vivo. Se a lista de 144 mods rolar pior do que hoje, o halo fica só na seleção |
| A roda ser pior que a lista com muitos conflitos | O maior caso real tem 8. Se aparecer um que passe de 5 rodas, parar e perguntar ao usuário sobre uma lista ao lado |
| Um botão solto no fundo, que pode ficar bloqueado, ir para a direita ou para baixo na etapa 3 | Em cima da borda do planeta, o texto apagado dele ficaria em 3,79 para 1. Na etapa 3, os que foram para baixo estão num cartão, que é medido com a cor da borda; a etapa 4 faz o mesmo. Os que ficaram soltos à direita são os do alto, aonde a borda não chega, e os de **Arquivos em Comum**, que somem quando não valem e só ficam bloqueados com a janela inteira, atrás de uma confirmação ou da espera. Os do rodapé têm o fundo dele, e uma tecla que a tela aberta não tem some |
| As imagens dos testes não mostrarem o que o Windows mostra | Publicar uma cópia de teste, quando o usuário pedir, ao fim das etapas 2 e 4 |

## Cenários

Os de todas as etapas estão na [SPEC.md](../specs/SPEC.md#a-interface-com-a-cara-do-jogo). Cada um foi para lá junto com o teste dele.
