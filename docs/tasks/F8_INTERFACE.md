# F8: a interface

A interface faz o mesmo que a linha de comando, numa janela só, com seis telas: **Mods**, **Downloads**, **Arquivos em Comum**, **Juntar Mods**, **Pacotes** e **Perfis**. Ela usa o mesmo workspace, então os pacotes, as regras de merge e as verificações são os mesmos.

Nada vai para a pasta do jogo sem você ver o que muda e segurar um botão por 1 segundo para confirmar. Se o Stellar Blade estiver aberto na hora de confirmar, o programa avisa e não muda nada: feche o jogo e confirme de novo.

## Como abrir

| Onde | Como |
|---|---|
| Windows | `SbModKit.exe`, na pasta gerada por `scripts/publicar.py` (veja abaixo). A pasta `tools` precisa estar ao lado dele. |
| A partir do código | `dotnet run --project src/SbModKit.App`, no Windows ou num Linux com tela. |

Para gerar a pasta do Windows, com `tools/` já dentro dela:

```text
python3 scripts/publicar.py                       gera out/SBModKit-win-x64
python3 scripts/publicar.py --destino "D:\Pasta"  gera direto onde você usa o programa, com ele fechado
```

O script confere as ferramentas com os hashes de [versions.json](../../tools/versions.json), e a pasta que estava no destino só sai quando a nova está pronta. Ela fica ao lado, com `.anterior` no nome, até a próxima publicação. A compilação usa uma pasta só dela, `out/.compilacao`, para que o restore de um editor aberto não a atrapalhe; pode ser apagada, e a publicação seguinte a refaz. A pasta do programa pode ficar em qualquer lugar fora da pasta do jogo; o cache e os pacotes vão para as pastas da tabela [Onde ficam as coisas](#onde-ficam-as-coisas).

Ao abrir, o programa procura o jogo como a linha de comando: pela variável `SBMODKIT_GAME`, pelo `settings.json` e, por último, nos lugares de costume. Se não achar, pede a pasta e guarda a escolha no `settings.json`.

A janela abre em inglês. No rodapé, ao lado do globo, dá para passar ao português ou a outro idioma; a troca vale na hora e não perde o que estava aberto. Aqui os rótulos estão em português. Detalhes em [F10_IDIOMAS.md](F10_IDIOMAS.md).

A primeira abertura numa versão nova do jogo demora alguns minutos: o programa indexa os pacotes do jogo e monta o mapa de citações entre as tabelas. A janela mostra cada etapa.

## As telas

A janela é sempre escura, mesmo com o Windows no tema claro, com o visual do menu do jogo ([F11_VISUAL.md](F11_VISUAL.md)). As letras vêm no executável, e as licenças delas, na pasta `licenses`.

- **Laranja:** o título do que está aberto (um grupo de mudanças, um conjunto em **Arquivos em Comum**, os mods de uma junção), quantos mods foram escolhidos em **Juntar Mods**, o dos filtros de **Downloads**, o de cada confirmação, com o do resumo à direita dela, e os dos dois recados que tomam o lugar da tela, quando falta escolher a pasta dos downloads e quando não deu para abrir o jogo; quantos mods estão ligados, no topo, o ponto de uma aba, o número mais importante de um pacote e de um perfil, o valor novo de uma mudança, a tecla disputada, no teclado desenhado, o setor do conflito aberto, na roda, e a barra de quantos já foram decididos, o sinal de menos do que sai do jogo, em **Pacotes**, em **Perfis** e nas confirmações, e, mais claro, o que pede atenção, a contagem de cada conjunto em **Arquivos em Comum**, o arquivo em que mais de um mod mexe, no desenho de **Juntar Mods**, e a etiqueta **Vale hoje** do desenho deles. No item escolhido, que é branco, o que pede atenção e essa contagem ficam num laranja escuro.
- **Branco com um halo azul:** o que está escolhido na lista de cada tela, uma caixa marcada, uma chave ligada e a opção escolhida num conflito. O nome do que está aberto (um mod, um download, um pacote, um perfil ou um conflito) também tem o halo. No desenho de **Arquivos em Comum**, o mod que vale é branco, e o anel e as linhas dele, também brancos, têm um brilho azul. No de **Juntar Mods**, todos os escolhidos são brancos: nenhum ganha do outro.
- **As outras escolhas:** a aba escolhida, das telas ou de uma lista, tem o nome em branco e um traço branco embaixo; o filtro escolhido em **Downloads**, na coluna deles, o nome em branco e o traço à esquerda; o conflito aberto na roda, um anel branco; o item em uso de uma lista que abre é branco, sem halo.
- **Cartão azul, de contorno azul:** o grupo de mudanças mostrado ao lado da lista, em **Mods**, que tem também uma seta branca à esquerda, e cada mod marcado, para instalar em **Downloads**, para juntar em **Juntar Mods** ou para sair numa instalação. Numa janela estreita, o grupo abre dentro da própria linha, e ela não tem essa marca. Um botão que mostra algo embaixo dele, como o dos arquivos de um mod baixado, também fica azul enquanto aquilo está aberto.
- **O hexágono ao lado de cada nome:** cinza, com o desenho claro; avermelhado num mod desligado, em **Mods**. No item escolhido, desligado ou não, ele é escuro, com o desenho branco. Um mod aberto de um arquivo não conta como desligado.
- **As etiquetas:** a azulada informa, a laranja pede atenção, e a cinza é a de um mod desligado, entre os de uma junção ou de um pacote, e a de um pacote que não está no jogo. **não instalado**, em **Mods** e em **Downloads**, só informa, e é azulada. No item escolhido, as cores são as mesmas, mais escuras. Em **Downloads**, **instalado com outro conteúdo** e **instalado, com outra configuração** pedem atenção, e são laranja na lista e no cartão do mod. As outras situações, como **1 de 3 instalado**, são azuladas.
- **Os sinais:** em **Pacotes**, em **Perfis** e nas confirmações, um menos laranja no que sai do jogo, ou do disco, ao apagar um mod, um mais azul-claro no que entra ou volta, e nada no que só muda de lugar, foi atualizado ou fica como está. Na árvore de mudanças, um mais azul-claro no que o mod acrescenta e um menos avermelhado no que ele tira.
- **A seta do que abre e fecha:** aponta para a direita no que está fechado e para baixo no que está aberto.
- **Caixas de recado:** laranja num aviso e vermelha num erro, as duas com um triângulo antes do texto; azul no resto.
- **Mais apagado:** o que está escrito num grupo de mudanças desligado, com o contorno das etiquetas; o cartão e os botões dele ficam iguais. Também o nome de um mod desligado, na lista de **Mods**, o de um pacote que não está no jogo, na de **Pacotes**, e, no desenho de **Arquivos em Comum**, um mod que não vale.
- **Branco sobre azul:** o texto selecionado para copiar, seja qual for a cor dele.
- **Contorno azul:** o que está em foco no teclado. Num campo e numa lista que abre, é a própria borda que fica azul. Sem ser o foco, têm uma borda azul os cartões e os botões azuis descritos acima, cada arquivo no desenho de **Arquivos em Comum** e, no teclado desenhado, as teclas do script e as de outros mods ligados.

Em **Mods**, **Downloads**, **Arquivos em Comum**, **Pacotes** e **Perfis**, a lista fica à esquerda, e o que está escolhido nela, à direita. Nas três últimas, há sempre um escolhido, se há algum: ao abrir, o primeiro da lista ou, em **Perfis**, o que está em uso, se um deles está. Lida de novo, a tela continua no mesmo, enquanto ele existir. Depois de instalar um pacote, o escolhido em **Pacotes** passa a ser ele. Outro item escolhido abre do começo, ainda que o de antes estivesse rolado.

Um leitor de tela recebe, em cada item dessas cinco listas, o nome que se vê nele: o do mod, do download, do pacote ou do perfil e, em **Arquivos em Comum**, os mods do conjunto, na ordem da lista. A situação não entra no nome, porque está sempre escrita no item, onde o leitor também a encontra.

O que se faz com o que está aberto fica num cartão parado embaixo: **Gerar pacote**, em **Mods**; **Instalar…**, em **Downloads**; **Desfazer…**, **Refazer** e **Instalar…**, em **Pacotes**; **Trocar…** ou **Procurar o que falta…**, em **Perfis**. **Arquivos em Comum** não tem esse cartão. Os outros botões que mudam a pasta do jogo, sempre depois de uma confirmação, ficam junto daquilo de que tratam:

- em **Mods**, a chave **Ligado**/**Desligado**, **Apagar…** e **Desligar de vez…**, parados no alto com o nome do mod; **Desfazer a junção…**, no cartão da junção; **Guardar o nome** e, num mod que você renomeou, **Usar o nome do Nexus** ou **Usar o nome do arquivo**, no campo que o lápis abre, porque a pasta do mod muda junto; e **Dar às pastas o nome dos mods…**, em cima da lista;
- em **Downloads**, **Ligar…**, no cartão do mod que já está instalado;
- em **Arquivos em Comum**, **Desligar o …**, ao lado do desenho, embaixo da frase que o explica;
- em **Pacotes**, os mesmos botões do campo do nome, e o **Desfazer…** de cada instalação anterior, no cartão dela;
- em **Perfis**, o **Desfazer…** da última mudança, num cartão à esquerda, embaixo da lista.

A janela abre com 1280 × 820 e aceita até 960 × 600. Quando falta espaço, uma parte passa para baixo da outra, por um `ContainerQuery` no layout da tela: os botões, para baixo do nome, por exemplo. O `LanguageScreenTests` confere os dois tamanhos: nenhum texto sai cortado nem com uma palavra quebrada no meio.

### Em volta das telas

**No topo**, uma aba para cada tela. Um ponto laranja numa aba diz que algo ali pede atenção, mesmo com outra tela aberta, e com o mouse em cima aparece o quê:

- em **Pacotes**, um pacote que, na cópia mais nova, é de uma versão anterior do jogo, ou uma instalação que parou no meio. O recado que aparece ao abrir a janela conta os mesmos pacotes;
- em **Perfis**, o que impede as trocas, um mod desligado que o jogo ainda carrega ou um arquivo de perfil que não deu para ler.

**À direita das abas**, quantos mods em pak estão ligados, de quantos, e o perfil em uso. Se só faltam mods dele, ou se algum foi atualizado, o nome vem com "com diferenças". Se o conjunto não está em nenhum perfil, aparece "conjunto não guardado". Com algo parado no meio, não dá para comparar, e o perfil não aparece. Um clique abre a tela **Perfis**. Quando falta largura, some o perfil, e depois a barrinha.

O topo é lido junto com as telas: ao abrir a janela, depois de cada mudança e com **F5**, e não a cada aba. A leitura planeja uma troca para cada perfil: com 161 mods e 3 perfis, levou 2 segundos no Windows na primeira vez e 1,3 nas outras. Depois de um mod ligado ou desligado sem confirmação, ela é feita sem cobrir a tela, e outra operação a interrompe e a faz recomeçar no fim. Se nessa hora a leitura da tela ou a do topo falha ou é cancelada, a contagem e os pontos somem até a próxima que der certo, para não mostrar um número velho. Na abertura há uma exceção: os pacotes ainda são lidos à parte, por causa do recado, e o ponto de **Pacotes** pode aparecer sem a contagem.

**No rodapé**, a versão do jogo, **Iniciar o jogo**, o idioma e as teclas da tela aberta.

**Iniciar o jogo** abre o `SB.exe` da pasta do jogo, como um clique duplo nele. O botão da pasta, ao lado, escolhe outro arquivo, como um `.bat` que faz algo antes: a escolha fica em `launcher`, no `settings.json`, e escolher de novo o `SB.exe` do jogo a tira de lá. Com o Stellar Blade já aberto, nenhum outro abre. Depois do clique, o botão fica bloqueado até o jogo aparecer, por no máximo 30 segundos. Se o arquivo não abre, um recado diz qual é e por quê.

As teclas dependem da tela. Cada tecla do rodapé também é um botão:

Os números, **A**, **D** e as setas não estão no rodapé: os três primeiros aparecem ao lado do que fazem.

| Tecla | Onde vale | O que faz |
|---|---|---|
| **Q** e **E** | Em todas as telas | Aba anterior e seguinte. Depois da última vem a primeira. Elas aparecem nas pontas das abas, e não no rodapé, e não são botões: com o mouse, clica-se na aba |
| **F5** | Em todas as telas, menos na revisão de uma junção, que é dos mods como estavam ao serem comparados | Lê a tela de novo, com a pasta do jogo |
| **F2** | Em **Mods**, com um mod aberto, em **Pacotes**, com um pacote, e em **Perfis**, com um perfil. Um download não tem essa tecla: o nome dele é o do arquivo baixado | Abre o campo do nome |
| **Esc** | Num campo de texto | Sai do campo, com o que foi escrito. No campo do nome de um mod, de um pacote ou de um perfil, desiste do nome novo |
| **Esc** | Na revisão de uma junção | Volta à escolha dos mods, sem perder as decisões |
| **N** | Na revisão de uma junção com conflitos | Vai ao próximo conflito sem decisão, também em outra roda. Depois do último, volta ao primeiro. Sai do rodapé quando não falta decidir nenhum |
| **1** a **9** | Na revisão de uma junção | Escolhe a opção com esse número. Na de digitar o valor, leva o cursor ao campo |
| **0** | Na revisão de uma junção | Limpa a decisão do conflito aberto. Sem nenhuma opção marcada, não faz nada |
| **A** e **D** | Na revisão de uma junção com mais de uma roda | Roda anterior e seguinte |
| **Setas** | Na revisão de uma junção | Conflito vizinho, na mesma roda |

Fora o **Esc**, nenhuma delas vale num campo de texto: a letra é digitada. Para voltar a usá-las, basta clicar fora do campo, mesmo num lugar vazio, ou apertar **Esc**. Só a barra de título não conta, a não ser com o botão direito. Elas também não valem com uma lista ou um menu aberto, com Ctrl, Alt ou Shift, com uma confirmação aberta nem com algo em andamento. Numa confirmação, **Esc** é o **Agora não**, e **Enter** ou **Espaço**, segurados no botão de confirmar, valem como o mouse.

**A barra de título** é desenhada pela janela, com os botões de minimizar, maximizar e fechar. O Windows continua cuidando de arrastar, de maximizar com dois cliques, de encaixar na borda da tela e do menu do botão direito, com **Mover** e **Fechar**. Ela fica por cima também de uma confirmação. Com a tecla Tab não se chega aos botões dela: no teclado, o Windows já tem Alt+F4 e Alt+Espaço.

### Mods

À esquerda, os mods instalados, em três abas: **Mods**, com os mods em pak, que vão em `~mods`, ligados e desligados; **Logical Mods**, com os Blueprints da pasta `LogicMods`, que o UE4SS carrega; e **Scripts e plugins**, com os scripts do UE4SS, os plugins do CPS e as DLLs. A busca e os filtros valem para todas, e o número em cada aba diz quantos mods dela passam por eles. Abrir um mod a partir de outra tela muda para a aba dele.

Cada mod aparece com o nome da página dele no Nexus e o do arquivo embaixo ([F9](F9_DOWNLOADS.md#o-nome-de-cada-mod)). A busca aceita os dois. Num mod que você renomeou, aparece o nome que você deu. Os filtros separam os ligados, os que mudam tabelas ou shows, os que trazem arquivos que outro mod também traz, os que hoje não têm efeito nenhum, os que têm avisos e os desligados. Um mod em que todos os arquivos perdem para outros mods ligados leva a marca **sem efeito hoje**. Um pacote que o programa fez juntando outros mods leva a marca **junção**, e com o mouse em cima dela aparece de quais. O nome de um mod desligado fica apagado, e o desenho ao lado de cada nome diz o tipo: tabelas, arquivos inteiros, script. Se há mods em pastas com outro nome, um aviso em cima da lista diz quantos são, e **Dar às pastas o nome dos mods…** mostra o plano para mudá-las ([F9](F9_DOWNLOADS.md#a-pasta-de-cada-mod)). **Abrir arquivo…** mostra um mod que não está instalado, a partir do zip, 7z ou rar, ou de um dos arquivos dele. Ele aparece na lista com a marca **não instalado**, só para ver: nada dele vai para o jogo, e nada fica por terminar. **Tirar da lista** o fecha, sem mexer no arquivo. Ele também sai sozinho quando o mod é instalado, e fechar o programa esvazia todos.

À direita, o que o mod escolhido muda. O nome e os botões dele ficam parados no alto, e o cartão de **Gerar pacote**, quando há o que editar, fica parado embaixo. O resto rola. Abaixo do nome, uma linha diz em quantos arquivos dele vale outro mod, e qual. Dois cliques no nome, o lápis ao lado dele ou **F2** abrem um campo para escolher como o mod aparece no programa ([F9](F9_DOWNLOADS.md#dar-outro-nome-a-um-mod)). A pasta dele muda junto, depois de uma confirmação; os arquivos continuam com o nome deles. **Abrir a pasta** mostra no Explorer a pasta em que o mod está, em `~mods`, em `~mods_disabled` ou onde for; num mod aberto de um zip, 7z ou rar, que não tem uma pasta, o botão não aparece. **Apagar…** tira o mod do jogo de vez, depois de [uma confirmação](#a-confirmação-de-apagar). A chave **Ligado**/**Desligado** também abre a confirmação, com o que muda em outros mods, como os trajes que ficariam sem um arquivo ([F9_LIGAR.md](F9_LIGAR.md)). As mudanças aparecem nos mesmos grupos do `sbmod diff`:

- Cada grupo tem uma chave. Desligar um grupo mostra na hora, em **Isso também desfaz**, o que precisa sair junto, como a mudança que cita uma linha que deixaria de existir.
- Os grupos vêm numa lista, com o título, o número de mudanças e a chave de cada um. Embaixo do título, uma linha avisa se o grupo não parece ser o que o autor quis, e outra, se o que foi desligado desfez mudanças dele. Um clique num deles mostra as etiquetas e o que ele faz, numa árvore em que cada nó abre e fecha, como num YAML ([F3](F3_EXPLICACAO.md)). A árvore se abre sozinha, um nível por vez, até umas 25 linhas.
- Numa janela larga, o que o grupo faz fica ao lado da lista, um grupo por vez, com o cartão de **Gerar pacote** embaixo. Até um ser escolhido, ali só há um lembrete. Outro grupo abre do começo, ainda que o de antes estivesse rolado. Numa estreita, o grupo abre dentro da própria lista, e vários podem ficar abertos.
- Dentro do grupo aberto, **Ver as N mudanças, uma a uma** mostra a tabela, a linha e cada campo com o valor antes e depois, 50 por vez. Uma linha nova abre e mostra todos os campos dela. Num valor simples, **Trocar valor** abre um campo para digitar outro.
- Se o mod traz células em que o autor fechou a lista antes da hora, o primeiro cartão diz quantas são, e **Ver cada célula** as mostra consertadas, uma por uma. A chave dele desliga o conserto, e aí elas vão para o pacote como estão no mod. Com o conserto ligado, **Gerar pacote** funciona mesmo sem nada desligado nem trocado.
- Os avisos sobre os arquivos do mod, como um JSON malformado que o programa não sabe consertar, ficam recolhidos num expansor com a contagem.

Num resultado de junção, um cartão no alto diz de que mods ele foi feito: o nome de cada um, o do arquivo e se está **ligado**, **desligado** ou se **não está mais no jogo**. Se um deles também é uma junção, ou uma edição, uma linha diz de quais mods. Dois cliques num deles o abrem, ali mesmo na tela **Mods**; o que não está mais no jogo não tem o que abrir. **Desfazer a junção…** desliga o pacote e liga de volta os mods originais, depois de uma confirmação ([F9_LIGAR.md](F9_LIGAR.md#desfazer-uma-junção)). O botão não aparece quando nenhum deles está mais no jogo, nem quando a junção já está desfeita; o cartão diz por quê.

No cartão do pacote, o resumo do que vai para ele, o nome e **Gerar pacote**. Se o nome já é de outro pacote, feito de outros mods ou de outro tipo, ou de uma cópia que você guardou na pasta dos pacotes, a tela diz o que está lá, e só gera depois de marcar **Substituir o que está lá**; o aceite vale só para aquele nome. O pacote é gerado e conferido como no `sbmod edit`, numa pasta temporária, e em seguida aparece a confirmação de instalação. Ele só vai para a pasta dos pacotes quando você confirma. **Agora não** o descarta: nada é salvo, um pacote que já tinha esse nome continua como estava, e o que você desligou ou trocou continua na tela. Instalado o pacote, a janela vai para a tela **Pacotes**, com ele no alto da lista. Para gerar uma edição sem instalá-la, use o `sbmod edit`.

O programa não compara nem edita o que fazem os mods das abas **Logical Mods** e **Scripts e plugins**, nem os liga ou desliga; só os mostra e, com **Apagar…**, os tira do jogo. De um script do UE4SS, o painel mostra as configurações que o autor deixa mudar e as teclas que ele usa ([F9_UE4SS.md](F9_UE4SS.md)). Uma configuração que é uma tecla a tem desenhada ao lado, com os modificadores. Se duas definem o mesmo atalho, só a primeira a tem.

As teclas aparecem num teclado desenhado: em branco, as do script; escuras, só com o contorno azul, as de outros mods ligados; em laranja e com um ponto no canto, as que os dois usam com os mesmos modificadores. Embaixo, uma lista tem todas as do script, com o atalho inteiro e com quem é a disputa, em laranja, ou que nenhum outro mod ligado a usa, apagado. Um desligado não conta. As que não estão no desenho, como um botão do mouse ou do controle, aparecem na lista, e uma linha diz quais são. As teclas de pontuação ficam sem nome, porque o sinal delas muda do teclado brasileiro para o americano, que é o que o UE4SS usa. Um script sem teclas não tem o teclado nem a lista. Um que só as escolhe ao rodar tem só a lista, que diz isso, sem contar quantas são.

### Downloads

O que há em cada arquivo baixado, e a instalação dos mods que você escolher ([F9](F9_DOWNLOADS.md)). A pasta só é lida. Na primeira vez, a leitura leva uns 30 s, com o andamento na janela; depois, só os arquivos novos são abertos.

Numa janela larga, os filtros ficam numa coluna, cada um com quantos downloads da pasta entram nele; a busca não muda essa conta. Numa estreita, eles viram uma lista que abre, em cima da dos arquivos.

Depois vêm os arquivos, do mais novo para o mais antigo, com a situação de cada um. O título é o nome do mod na página do Nexus, com o do arquivo embaixo ([F9](F9_DOWNLOADS.md#o-nome-de-cada-mod)). A busca procura nos dois e nos nomes dos mods que estão dentro. Os filtros separam os não instalados, os instalados em parte ou com outro conteúdo, os instalados, os que trazem arquivos que um mod ligado também traz e os que não têm mods ou não deu para ler. O que há na pasta e não é zip, 7z nem rar aparece embaixo da lista.

À direita, um cartão por mod, com a situação dele, os arquivos que traz e com que mods ligados os disputaria. **Ver o que muda** abre o mod na tela **Mods**, de dentro do arquivo, e de lá dá para editá-lo, juntá-lo ou, com **Tirar da lista**, fechá-lo; um que já está instalado é mostrado onde está. Embaixo, num cartão parado, ficam **Abrir a pasta**, que mostra no Explorer a pasta dos downloads, **Instalar…** e uma linha que diz em que pasta do jogo vai cada tipo de mod.

**Instalar…** abre a mesma confirmação dos pacotes: o que é copiado e para onde, os mods ligados que disputam os mesmos arquivos, qual valeria em cada caso, e a outra versão, se houver uma instalada. Nenhum deles sai sem ser marcado. Se o download traz mais de um mod, cada um que dá para instalar tem uma caixa no cartão, e só os marcados são instalados; **Marcar todos os que faltam**, em cima deles, marca todas. Um que já está no jogo tem uma marca no lugar da caixa, enquanto há outro para instalar; sem nenhum, não há caixas nem marcas. Se ele está desligado, o cartão tem também **Ligar…**. Quando não dá para instalar, o cartão diz por quê. A instalação aparece em **Pacotes**, com "mods baixados" ao lado da data, e é de lá que se desfaz.

Se o programa não acha a pasta dos downloads, a tela pede que você a escolha. **Mudar a pasta…** troca por outra. A escolha fica no `settings.json` e vale também para a linha de comando.

### Arquivos em Comum

É a matriz de sobreposição da F1 junto com a tela de conflitos. À esquerda, os conjuntos de mods que trazem os mesmos arquivos, com a contagem deles em laranja, em partes. Primeiro vêm os que dá para juntar. Depois, uma parte para cada página do Nexus, com o nome dela e os conjuntos em que todos os mods são de lá, que costumam ser versões da mesma coisa. Por fim, os outros. Se há uma parte só, e ela não é a de uma página, não há título. Em cada conjunto, primeiro vem o nome do mod que vale hoje ou, sem saber qual é, o de um deles.

À direita, o conjunto escolhido, num desenho: no alto, o mod que vale hoje; no meio, os arquivos, com o que um merge faria em cada um; embaixo, os mods que não valem. As linhas do que vale são cheias, e as dos outros, tracejadas. Embaixo de um arquivo, sai em laranja o que os mods disputam nele: quantos conflitos há, que **cada um tem a sua** versão ou que **não deu para comparar**. O desenho mostra até seis arquivos e seis mods, e conta o resto. Sem saber quem vale, nenhum fica no alto.

Ao lado do desenho, ou em cima dele numa janela estreita, uma frase diz o que isso significa: só um deles tem efeito hoje, e dá para juntar com ou sem conflitos; ou eles trazem exatamente o mesmo conteúdo; ou cada um tem a sua versão de um arquivo inteiro, e só dá para escolher um. A frase diz qual deles vale hoje: o que vem primeiro em ordem alfabética, pela pasta e pelo nome do arquivo, como mostraram os testes 1 e 11 do roteiro ([F0_FERRAMENTAS.md](F0_FERRAMENTAS.md)). Quando a regra medida não responde, por exemplo com nomes que diferem num ideograma, uma linha embaixo diz por que não dá para saber.

Entram todos os mods ligados que trazem arquivos, inclusive os de `LogicMods`: é a mesma regra da contagem de arquivos em comum na tela **Mods**. Os de `LogicMods` aparecem com a marca **(LogicMods)** ao lado do nome, e uma nota explica que eles são carregados pelo UE4SS e não entram em pacotes. Num arquivo em que entra um deles, não há valores para juntar, e a comparação é só pelo conteúdo:

- **idêntico nos mods**: os containers guardam o hash de cada pacote, e eles são iguais. Se faltar o hash em algum dos mods, os arquivos de todos são extraídos e comparados byte a byte.
- **cada um tem a sua versão do arquivo**: o conteúdo é diferente, e só uma das versões aparece no jogo.
- **não deu para comparar o conteúdo**: faltou o hash e a extração também falhou. A mesma frase vale para dois mods de `~mods` que trocam um arquivo inteiro sem o hash no container.

É o caso do Herald of Goddess, que traz uma cópia dos três Blueprints do Quick Sprint (`/Game/Mods/QuickSprintAnywhere/*`), idêntica à da pasta `LogicMods/Quick Sprint - 2.5 seconds`. A tela diz que hoje tanto faz qual deles vale, e lembra que, se um dos dois for trocado por outra versão, a cópia do outro pode continuar valendo. O `sbmod conflicts` segue a mesma regra e aceita os mods de `LogicMods` pelo nome.

**Juntar estes mods** abre o assistente de merge já com eles escolhidos e comparados. O botão só aparece quando todos os mods do conjunto podem ir para um pacote e mudam valores, e não só arquivos inteiros. Quando a frase diz para desligar um mod, **Desligar o …** faz isso, com a mesma confirmação da tela **Mods**, e em cima do botão aparece o mod que passaria a valer, se der para saber qual. Sem saber qual deles vale, ou se é um que o programa não desliga, como os de `LogicMods`, o botão não aparece.

### Juntar Mods

1. **Escolher os mods.** À esquerda, a lista mostra os que mudam tabelas ou shows; uma caixa mostra também os que só trocam arquivos inteiros. Embaixo do nome, uma marca diz se o mod está **ligado**, **desligado** ou **não instalado**, e os pacotes que o programa fez juntando outros mods levam também **resultado de junção**, com os mods que eles juntam numa linha. **Adicionar arquivo…** inclui um mod que não está instalado. À direita, um desenho mostra os mods marcados, os arquivos em que cada um mexe, com os disputados em laranja, e o pacote que sairia. Ele mostra até seis mods e seis arquivos e conta o resto. Nada é extraído para isso. **Comparar**, embaixo, também não grava nada. Ao lado dele, havendo algum mod marcado, **Desfazer seleção** desmarca todos, também os que a busca esconderia, sem tirar nenhum da lista.
2. **Decidir os conflitos.** À direita, uma roda para cada tabela com conflitos.
   - No centro, o nome da tabela, quantas mudanças se juntam sozinhas e quantas são iguais nos mods. Em volta, um hexágono por conflito: com um visto nos decididos, e com dois caminhos nos que faltam. O aberto tem um anel e um setor laranja. Os pontos são as mudanças que se juntam sozinhas, até 24.
   - Uma tabela com mais de 12 conflitos vira mais de uma roda, "1 de 3", "2 de 3"… Os arquivos que não se comparam por dentro ficam numa roda só deles, **Arquivos inteiros**. Sem nenhum conflito, a roda diz **Nenhum conflito**.
   - A próxima roda aparece na borda, se couber. As setas ao lado, com **A** e **D**, passam de uma a outra.
   - À esquerda, o conflito aberto: o nome do golpe no jogo ou, sem um, o da linha; do que se trata, se der para saber; o endereço técnico; e as opções. São o valor de cada mod, o do jogo e, num valor simples, um campo para digitar outro. O lado sugerido leva a marca **sugerido**, sem vir escolhido.
   - Embaixo delas, os botões para usar um mod em todos os que faltam ou para aceitar as sugestões, e quantos já foram decididos.
   - **Limpar decisão**, ao lado de **Qual vale**, ou a tecla **0** deixa o conflito aberto de novo sem decisão. **Limpar decisões**, ao lado de quantos já foram decididos, faz o mesmo com todos, em todas as rodas, sem pedir confirmação. Os dois apagam também o valor digitado, e só aparecem havendo uma opção marcada: o primeiro, no conflito aberto; o segundo, em qualquer um. As caixas das mudanças suspeitas e das células consertadas ficam como estão.
   - O leitor de tela diz, em cada hexágono, o nome do conflito e se ele já foi decidido.
   - Se você manda juntar outros mods, por **Arquivos em Comum**, e essa comparação falha ou é cancelada, a revisão de antes continua na tela, com as decisões dela. Se dá certo, a nova começa sem nenhuma.
   - Embaixo da roda, as células malformadas dos mods, consertadas, com a mesma chave da tela **Mods**; as mudanças com cara de tabela velha, com uma caixa para ignorá-las, que refaz a comparação sem perder as decisões; os avisos; e os arquivos que se juntam sozinhos.
3. **Gerar o pacote.** O botão só funciona com todos os conflitos decididos. Se o nome já é de outro pacote ou de uma cópia guardada, a tela avisa, como na tela **Mods**, e pede **Substituir o que está lá**. O pacote aparece com o nome que você digitou, e só os arquivos levam também o final `_P`, de que o jogo precisa. Ao comparar outros mods, o nome volta a ser `00_Merged_P`. Se alguma mudança tiver de sair por depender do que perdeu um conflito, a confirmação de instalação avisa. Como na tela **Mods**, o pacote só vai para a pasta dos pacotes quando você confirma a instalação, e **Agora não** o descarta; as decisões continuam na tela. Instalado o pacote, a janela também vai para a tela **Pacotes**. Para gerar um merge sem instalá-lo, use o `sbmod merge`.

### Pacotes

À esquerda, uma lista só, com os pacotes gerados e o que foi instalado pela tela **Downloads**, primeiro o que mudou por último. A linha de um pacote junta a cópia da pasta de saída, a instalada e as instalações; cada instalação de um download tem a sua. Ela diz se o pacote está instalado, desligado, só gerado ou se não está mais no jogo, se a instalação parou no meio, se há uma versão mais nova para instalar e se ele foi feito para outra versão do jogo.

À direita, o que está escolhido:

- **Os números:** quantas mudanças ele traz, e em quantas tabelas e shows de skill; quantos arquivos foram copiados inteiros; quantas mudanças suspeitas foram ignoradas; e a versão do jogo para a qual foi feito. Só aparecem os que ele tem. Um download não tem nenhum, nem um pacote de que só sobrou o registro da instalação.
- **Junção de**, **Versão editada de** ou **O que veio nele:** os mods de que ele é feito, cada um com a situação de hoje. Dois cliques num deles o abrem na tela **Mods**; o que não está mais no jogo não tem o que abrir. De um pacote de que só sobrou o registro, não se sabe quais são, e a lista não aparece.
- **Se você desfizer a instalação:** o que sai do jogo e o que volta a ele, pelas mesmas regras do instalador, com os arquivos como estão agora.
  - **O que ela pôs** "sai do jogo". Se você o levou para outra pasta à mão, ele "fica no jogo, porque está em outra pasta"; o que a janela ou o `sbmod` mudou de lugar é seguido e sai. Num download com vários mods, cada um é visto à parte, e um já apagado fica de fora.
  - **O que ela tirou** "volta ao jogo" se está onde ela o deixou: em `~mods_disabled`, com `.disabled` no nome ou no zip. Se não está, "já está no jogo", "continua desligado", quando foi levado para outra pasta, ou "não está mais lá para voltar", como quando o zip foi apagado.
  - **Uma versão anterior do pacote** volta se ainda há uma cópia dela. Sem uma, o pacote sai do jogo, e a tela diz isso. Se as duas têm os mesmos arquivos de jogo, ele fica no jogo.
  - **Quando não dá para desfazer,** a tela diz por quê, em vez da lista: o pacote, ou um dos mods do download, está desligado, e ela diz qual é preciso ligar antes; outro arquivo ocupa o lugar de um mod que voltaria; uma troca de mods parou no meio; ou nada do que a instalação fez está mais lá.

  Embaixo, a tela lembra que o pacote continua na pasta dos pacotes, se a versão que está lá é a do jogo e se ela não precisa ser refeita. O que só o plano da confirmação diz é cada arquivo, e quais deles não existem em nenhum outro lugar.

**Desfazer…** aparece em tudo o que tem uma instalação para desfazer. Se o mesmo pacote foi instalado mais de uma vez, o botão do cartão de baixo desfaz a última, e as anteriores ficam em **Instalações anteriores**, cada uma com o seu. As já desfeitas não aparecem; o `sbmod rollback`, sem nada, ainda as lista. Um pacote que está em `~mods` sem um registro, como um copiado à mão, diz **sem registro da instalação** e não tem o botão.

**Mudar a pasta…** escolhe onde os pacotes novos são gravados, sempre fora da pasta do jogo, e guarda a escolha no `settings.json`. Os pacotes que já estavam na pasta anterior ficam lá, e a tela só os mostra se estiverem instalados. **Refazer** faz o mesmo que o `sbmod rebase`: uma edição é refeita direto; um merge abre a revisão, com as decisões do manifesto já marcadas, porque pode haver conflitos novos. Com **Agora não**, o pacote de antes continua como estava.

Dois cliques num item da lista abrem a tela **Mods** com ele escolhido; de um download com vários mods, o primeiro deles. Um pacote que não está no jogo aparece lá como um mod aberto de um arquivo. Para dar outro nome a um pacote, há **F2**, o lápis e dois cliques no nome dele, aqui ou na tela **Mods**.

### Perfis

À esquerda, quantos mods estão ligados e um campo para guardar esse conjunto; um nome já usado pede **Guardar por cima dele**. Embaixo, os perfis guardados, com quantos mods cada um tem, o que a troca para ele faria, se muda alguma coisa, e as marcas **Em uso**, de quantos mods faltam e, se há um problema só dele, de que não dá para usá-lo agora. No fim fica a última mudança, seja uma troca de perfil, um mod ligado, desligado ou renomeado, ou a mudança do nome das pastas, com **Desfazer…** ou, se ela já não pode ser desfeita, o motivo.

À direita, o perfil escolhido: quantos mods estão ligados agora e quantos ficariam, como em "3 → 11", e os que entram, os que saem, os que mudam de lugar e os que foram atualizados desde que ele foi guardado. Cada coluna mostra até sete nomes e conta o resto; a confirmação mostra todos. Se faltam mods dele, a tela diz quantos e quais, até cinco nomes. Um perfil em uso não tem o que trocar: aparece só quantos mods estão ligados, mais os que faltam e os que foram atualizados, se houver. De um para o qual não dá para trocar agora, aparecem quantos mods ele tem e, se o problema é só dele, o motivo. Cada perfil pode mudar de nome, também com **F2**, ou ser apagado, sem mexer nos mods. O que impede qualquer troca aparece no alto da tela.

O cartão de baixo diz o que a troca faz e se dá para voltar: em que perfil está o conjunto de agora, ou que ele não está em nenhum. Sem o que trocar, ele diz que esse já é o conjunto ligado, ou que não dá para trocar agora.

**Trocar…**, ou dois cliques no perfil, na lista, abre a confirmação, com o que entra, o que sai e cada arquivo, e só troca com o jogo fechado. Se o conjunto de agora não está em nenhum perfil, ela oferece guardá-lo antes.

Se faltam mods do perfil, uma pergunta vem antes da confirmação: **Procurar nos downloads**, **Trocar sem eles** ou **Agora não**. Os achados entram na mesma troca, e a confirmação diz de que arquivo baixado vem cada um e o que continuou faltando. Num perfil em uso com mods faltando, o botão é **Procurar o que falta…**, e os dois cliques fazem o mesmo que ele. As regras da troca estão em [F9_PERFIS.md](F9_PERFIS.md).

### As confirmações

Instalar, desfazer, ligar, desligar, trocar de perfil, desfazer uma junção, mudar o nome das pastas e apagar passam por uma confirmação, que ocupa a janela inteira. À esquerda fica o que há para ler e escolher. À direita, o resumo e um cartão com o botão, que diz o que vai acontecer: **Segure para instalar**, **Segure para desligar**, **Segure para apagar**. Ligar ou desligar um mod sem aviso nem conflito não passa por ela: muda [na hora](F9_LIGAR.md#quando-a-confirmação-aparece).

- **Um clique não basta.** O botão é segurado por 1 segundo, com o mouse ou com **Enter** ou **Espaço**, e um anel mostra quanto falta. Soltar antes, sair de cima, ir para outra janela ou mudar uma opção cancela. Para confirmar outra vez, é preciso soltar e apertar de novo. Um leitor de tela o aciona direto.
- **Bloqueado**, ele tem um cadeado no lugar do anel, e uma linha em cima diz o que falta escolher.
- **Vermelho** é só o de apagar, que não tem volta.
- **Agora não**, ou **Esc**, fecha sem mudar nada.

Se o Stellar Blade está aberto, a confirmação já o diz, em cima do botão, sem ninguém segurar nada. Ela olha ao abrir e a cada 2 segundos: o aviso aparece se o jogo for aberto depois e some quando ele fecha. Segurar o botão assim mesmo não muda nada, porque o jogo é conferido de novo quando o anel se completa. A pergunta sobre os mods que faltam num perfil não muda nada, e continua com um clique, num cartão no meio da tela.

### A confirmação de instalação

Antes de instalar ou desfazer, a janela mostra o que muda na pasta do jogo: que mods saem e como, e que pacote entra. **Ver cada arquivo** lista cada cópia, movimentação, renomeação e compactação, na ordem. A lista termina com as pastas que vão ficar vazias: ao instalar, as dos mods que saem de `~mods`; ao desfazer, as que a instalação criou. O resumo, à direita, avisa que elas saem.

Na instalação, a janela pergunta como os mods que saem deixam de valer: **Mover para ~mods_disabled** (o padrão), **Renomear no lugar**, com `.disabled` no nome, ou **Compactar em zip**, na pasta de cada mod. Trocar refaz o plano, e a escolha fica guardada no `settings.json` para a próxima instalação. Ao desfazer, não há escolha de método: os mods voltam de onde estão, e a cópia do pacote é apagada de `~mods`. Nada dela vai para `~mods_disabled`, que é só para mods desativados. Se a versão instalada não existe em nenhum outro lugar, nem na pasta de saída, a janela avisa que ela se perde e oferece **Guardar uma cópia em…**, que pede uma pasta fora do jogo e refaz o plano; **Não guardar** volta atrás. Para desfazer sem a cópia, é preciso marcar **Desfazer sem guardar**. Quando a pasta de saída guarda a versão instalada, a janela oferece **Apagar também o pacote de …**, desmarcada: marcada, o plano é refeito, e o pacote sai também da pasta de saída e da tela **Pacotes**. Desfeita uma reinstalação, a versão anterior volta inteira: o que ela tem igual à versão nova, como o `.pak`, fica onde está, e o resto volta da cópia que ficou dela. Se falta a cópia de algum arquivo de jogo, a janela avisa que ela não volta e que o pacote sai do jogo. Se a versão anterior tem os mesmos arquivos de jogo, o pacote continua no jogo, e a janela diz isso.

Numa reinstalação, a versão do pacote que já está instalada é apagada de `~mods`, porque reinstalar não é desativar. A janela oferece **Guardar uma cópia em…**, que a manda antes para uma pasta que você escolher, e avisa, em laranja, quando ela não existe em nenhum outro lugar. Nesse caso, **Segure para instalar** só funciona com uma pasta escolhida ou com **Instalar sem guardar** marcado. A escolha aparece num quadro azul, com a pasta; a cópia é feita ao instalar, e o recado do fim diz onde ela ficou. Se a versão instalada tem os mesmos arquivos de jogo que a nova, a janela diz que para o jogo nada muda. O resumo diz o que acontece com o que sai; com zip, que os originais só saem depois que o zip é relido e conferido.

Os mods que continuariam ligados e trazem arquivos do pacote aparecem num cartão, com uma caixa para tirá-los também; marcar uma refaz o plano, e o cartão fica azul. Embaixo de cada um, uma linha diz quem valeria nesses arquivos se ele ficar: ele ou o pacote. Ao confirmar, o programa olha se o Stellar Blade está aberto. Se estiver, nada muda, e a janela continua aberta com o aviso, para confirmar de novo depois de fechar o jogo. Um recado que chega com a janela aberta, como o de uma pasta recusada, aparece no cartão da direita, acima do botão.

### A confirmação de apagar

**Apagar…**, na tela **Mods**, mostra de que pasta os arquivos saem, cada um deles e o que mais muda: os mods ligados que usam arquivos dele, as junções feitas com ele, que depois não o trazem mais de volta, os perfis em que ele está ligado e a última mudança, se ela não puder mais ser desfeita. Não há como desfazer. Se o mod está ligado, uma dica à direita pergunta se você quer só tirá-lo do jogo: a chave **Ligado** dela fecha a janela sem apagar nada e abre a confirmação de desligar.

A janela procura outra cópia igual do mod, no arquivo baixado de onde ele veio ou na pasta do pacote, e diz onde ela está. Se não acha, avisa, e **Segure para apagar** só funciona depois de escolher uma pasta em **Guardar uma cópia em…**, fora do jogo, ou de marcar **Apagar sem guardar**. A cópia de um mod desligado fica com os nomes de um ligado. Como nas outras confirmações, nada muda com o jogo aberto, e se algo falhar no meio tudo volta ao lugar.

Saem só os arquivos do mod, o manifesto se ele é um pacote, e as pastas que ficam vazias. O que mais houver na pasta, como um Leia-me, fica, assim como o arquivo baixado, o nome que você deu e a linha de um script em `mods.txt`. O botão não aparece nas DLLs que carregam o UE4SS e o CPS, nos scripts que vêm com o UE4SS, porque outros mods dependem deles, nem num mod aberto de um arquivo.

## Onde ficam as coisas

| O quê | Onde, no Windows |
|---|---|
| Pacotes gerados | `Documentos\SBModKit`, ou a pasta escolhida em **Mudar a pasta…**; a linha de comando usa `./out`. A escolha fica em `output`, no `settings.json`, e vale também para a linha de comando, como `SBMODKIT_OUT`. |
| Cache | `%LOCALAPPDATA%\SbModKit` |
| Downloads | a pasta escolhida em **Mudar a pasta…**, na tela **Downloads**, ou `Modding\Stellar Blade\Downloads` em alguma das unidades. O programa só a lê. A escolha fica em `downloads`, no `settings.json`. |
| Configurações | `%APPDATA%\SbModKit\settings.json` |
| Registros das instalações | `%APPDATA%\SbModKit\instalacoes`. Os das versões anteriores, em `~mods_disabled`, continuam sendo lidos. |
| Perfis | `%APPDATA%\SbModKit\perfis`, um arquivo por perfil |
| Nomes que você deu aos mods e pacotes | `%APPDATA%\SbModKit\nomes.json` |
| Erros que o programa não soube explicar | `%LOCALAPPDATA%\SbModKit\erros.log`. A janela mostra a mensagem e o caminho do arquivo, e continua aberta. |

A janela e o `sbmod` usam as mesmas pastas, também quando ele roda no WSL: lá, ele pergunta ao Windows onde fica `%APPDATA%`, e os caminhos são gravados sempre no formato do Windows. O que se instala, desfaz, troca de perfil ou renomeia num lado aparece no outro. Só o cache é separado, porque é refeito sozinho. Com a janela aberta, o que o `sbmod` faz aparece quando você volta para ela. Num Linux sem Windows, tudo fica em `~/.config/SbModKit`.

## O que fica só na linha de comando

- Gerar um merge ou uma edição sem instalar.
- Digitar uma lista ou uma estrutura inteira. A interface troca só valores simples: números, textos, nomes, enums e booleanos.
- Decidir conflitos por arquivo (`--resolutions res.json`) e manter, num rebase, as mudanças que só desfariam a atualização (`--keep-reversions`).
- `sbmod vanilla build` e `sbmod lab`.

## Como foi testado

- **Modelos das telas:** busca e filtros sem perder o mod aberto, o que sai junto ao desligar um grupo, o pedido de edição que vai para o workspace, as decisões de um merge (inclusive valor digitado e refazer a comparação), a confirmação de instalação e de desfazer, erros e cancelamento. Tudo com um kit falso, sem o jogo.
- **Telas desenhadas:** o Avalonia.Headless desenha cada tela com Skia, sem abrir janela. Os testes clicam como o mouse, conferem que nenhum binding falha e salvam uma imagem de cada tela. Foi assim que apareceram dois defeitos: o estilo que esconde as telas inativas valia também para as listas de dentro delas, e o Avalonia apagava o `_` de nomes como `ESE-Shield_P` em botões e caixas de marcar.
- **Contraste:** um percurso abre as seis telas, também a **Downloads** sem uma pasta escolhida, uma confirmação de cada tipo, a espera e o aviso de que o jogo não abriu. Em cada parada, os testes comparam a cor de cada texto e ícone à vista com o que foi desenhado atrás dele, e a do contorno de cada botão, campo e lista que abre com o que está logo fora dele. O nome do que está aberto é comparado com o halo, que é o que fica atrás das letras. Os testes rodam como se o Windows estivesse no tema claro, e conferem que a janela continua escura.
- **Contraste em cada estado:** à parte, cada tipo de botão, campo, caixa, aba e lista é medido parado, com o mouse em cima, apertado, em foco e bloqueado. Os itens de uma lista aberta e os dos menus do botão direito, também; da dica, basta como ela abre. As barras de rolagem são medidas paradas, com o mouse em cima e apertadas; a de andamento não tem estados. O percurso não mostra tudo: ficam de fora, por exemplo, uma lista vazia, a espera pela comparação de um mod e a escolha de como os mods saem. Esses usam os mesmos textos e controles, que são medidos à parte, soltos no fundo ou num cartão.
- **Texto selecionado:** no percurso, os testes selecionam cada texto que se pode copiar, inclusive cada trecho da árvore de mudanças, e o que está em cada campo preenchido, e medem as cores que saem na tela. Outro teste compara as letras de um mod aberto, ponto por ponto, antes e depois da seleção: só a cor muda.
- **Contorno do teclado:** com a tecla Tab, um teste passa por tudo o que ela alcança nas seis telas, na revisão de uma junção e na confirmação de instalação. Em cada parada, ele confere o contraste entre as duas linhas do contorno e que ele não cobre nada do que está escrito ou marcado, no controle e nos vizinhos. Os campos e as listas que abrem mudam a própria borda, que é medida com os outros estados.
- **Contraste ao rolar:** o fundo fica parado, e um texto pode parar em cima da parte mais clara dele, a borda do planeta. Por isso o percurso é feito também com uma cor só no lugar da imagem, a do pedaço mais claro dela, numa janela de 1280 px de largura e alta o bastante para nada ficar por rolar. Esse pedaço é procurado em seis tamanhos de janela, de 960×600 a 3840×2160, porque a imagem cresce com ela; o mais claro aparece na maior. O que nunca chega à borda, que são o topo da janela, a coluna da esquerda e o alto das telas que não rola, é medido com a cor mais clara dessa parte da imagem. As peças soltas, as que ficam em cartões e as barras também são medidas com a cor da borda. A exceção é o que está solto e bloqueado: os botões que podem ficar assim com a janela livre, como **Aceitar as sugestões**, estão à esquerda ou no alto, longe dela. Os de **Arquivos em Comum**, soltos à direita, somem quando não valem, e só ficam bloqueados com a janela inteira, atrás de uma confirmação ou da espera.
- **Cores:** no que foi desenhado, o `AppearanceTests` confere a imagem de fundo, os títulos em laranja e sem franjas, a aba da tela aberta, o ponto e a contagem do topo, o que pede atenção, as marcas das escolhas sem halo, as caixas de recado e o grupo desligado.
- **As marcas de cada estado:** o `AppearanceTests` lê, na janela desenhada, a marca de quem está em cada estado e a falta dela nos outros: o hexágono e o nome de um mod desligado, o grupo mostrado ao lado, o mod marcado e o botão aberto em **Downloads**, a cor de cada etiqueta, no item escolhido e fora dele, o número em laranja, a chave do mod, a seta do que abre e as peças e as linhas do desenho de **Arquivos em Comum**. Os sinais de mais e de menos são lidos no `PackagesScreenTests`, no `ProfilesScreenTests`, no `DownloadInstallScreenTests` e, na árvore, no `OutlineScreenTests`; as teclas e a legenda delas, no `KeyboardScreenTests`; e o halo do item escolhido nas cinco listas, no `ThemeTests`.
- **Letras:** no mesmo percurso, em português, um teste lê a letra com que cada trecho saiu de fato, que é outra se a pedida não existe. O que é um número ele decide pelo que está escrito, menos nas teclas desenhadas, em que o número é o nome da tecla.
- **Cada item aberto:** o percurso escolhe um por um os grupos de um mod, ligados e desligados, os conjuntos de **Arquivos em Comum**, os pacotes e os perfis, também com o campo do nome aberto e com um perfil prestes a ser apagado.
- **Nomes compridos:** em 1280 e em 960 px, em **Mods**, **Downloads**, **Pacotes** e **Perfis**, os testes conferem que o nome do que está aberto quebra em linhas dentro da janela, sem passar por cima dos botões, da chave ou da lista, e que o lápis fica junto dele.
- **O teclado e o desenho:** o `KeyboardScreenTests` confere que teclas o desenho marca e de que cor, que as de um mod desligado não contam, que as que não estão no desenho são ditas embaixo dele e que não há desenho quando o script só as escolhe ao rodar. O `SharedScreenTests` confere que as linhas ligam cada mod aos arquivos dele, que nada fica em cima de nada e que o que não cabe é contado.
- **A roda:** o `WheelScreenTests` decide os 8 conflitos de uma junção como a do All-in-One, uma vez só com o mouse e outra só com o teclado, e confere que cada hexágono muda de desenho, que as decisões ficam ao trocar de roda, de tela e de idioma e que a roda cabe em 960 × 600. O `WheelLayoutTests` confere que nenhum conflito se perde nem se repete entre as rodas, e que os hexágonos não encostam. O `DiagramScreenTests` confere o desenho da escolha. O `MoveNamesTests` procura cada nome de golpe nos textos do jogo, em inglês e em português. Com os mods de verdade, o `RealScreenTests` faz as três junções que o plano pediu.
- **O botão de segurar:** o `HoldButtonTests` abre cada confirmação que muda a pasta do jogo e confere que um clique não a muda, e que com o jogo aberto ela avisa antes, e nem segurar muda. O aviso aparece e some com o jogo, sem ninguém tocar na janela. Com o mouse, Enter e Espaço, ele confere que o anel cheio confirma uma vez só, mesmo que se continue segurando, e que soltar, sair de cima, trocar de janela ou mudar uma opção volta o anel ao começo. O segundo inteiro é medido uma vez; nos outros testes, o botão pede menos.
- **Em volta das telas:** o `NavigationScreenTests` aperta as teclas e clica nos botões do rodapé, com **F5** nas seis telas, confere o topo com o instalador de verdade numa pasta de teste, e estreita a janela até o perfil e a barrinha saírem. Da barra de título, ele confere o que a janela responde ao Windows na faixa e em cada botão, o que os três botões fazem, e que o botão direito não prende o mouse à janela, o que impediria o menu dela. Arrastar, os dois cliques, o encaixe na borda e o menu aberto só dá para ver no Windows.
- **Triângulo e halo:** no mesmo percurso, um teste acha as caixas de recado pela cor e confere que as de aviso e de erro têm o triângulo, e as azuis, não. Outro compara os pontos desenhados em volta do que está escolhido com os mesmos pontos sem a escolha: o halo já sumiu uma vez por recorte, com a propriedade certa. Um terceiro confere, no mesmo percurso, que há espaço dos lados de cada caixa de marcar e de cada item das listas para o halo caber.
- **Cada parte dos layouts:** o `LayoutPartsTests` lê nos `.axaml` cada comando, evento e marca de estado (`Classes.nome`) e acusa os que nenhum teste diz acionar, com `[Triggers("Tela", "Nome")]`. No fim, o teste marcado falha se a parte não foi acionada na janela: chamar o comando pelo modelo não conta. Se ele lê mesmo o efeito, só quem o revisa sabe. Duas partes de mesmo nome na mesma tela contam como uma, e as caixas de marcar, as listas e os campos ficam de fora. As que já estavam sem teste quando a conferência nasceu, em 2026-12-30, ficam na lista `Untested`, que só pode diminuir. Contam também a marca de um trecho de texto, como um valor da árvore, o comando que uma tela passa a uma parte dela, como a lista dos mods de uma junção, e o evento que não chega aos controles em volta, como o do campo do nome de um perfil, que só conta quando o campo aparece.
- **Iniciar o jogo:** o `StartGameScreenTests` clica no botão nas seis telas e confere que arquivo abriria, que um segundo clique não abre outro e que a escolha fica guardada. O `GameProcessTests` abre um script de verdade. O jogo mesmo, os testes não abrem.
- **Com o jogo de verdade:** um teste de integração percorre as telas com os mods instalados, desliga a troca de traje do All-in-One, gera o pacote, para na confirmação e desiste, sem instalar nem salvar nada. A confirmação lista o All-in-One saindo e o ESE-Shield e o Modified Execution Damage como mods que continuariam disputando arquivos com o pacote. Outro abre a tela **Downloads** com a pasta de verdade, escolhe um mod de tabelas que não está instalado e o compara com o jogo, de dentro do arquivo.
- **No Windows:** a janela de verdade e o que depende do sistema, como escolher arquivos e abrir pastas, foram conferidos nos testes 5, 9, 10 e 12 do [roteiro](../TESTES_NO_JOGO.md).

**Não testado:** a janela num Linux com tela.
