# Tentativas que falharam e por quê

Leia antes de escolher uma abordagem. O que está aqui já foi tentado, ou presumido, e não deu certo.

## Tentativas em andamento

### F11, etapa 4, tentativa 1: FALHOU

- Mudança: a roda em que se decidem os conflitos, no lugar da lista (`MergeView`, `WheelView` e `MergeViewModel`)
- Resultado: o `revisor` reprovou os itens 2.1, 2.6 e 2.17
- Causa:
  - `StartAsync` esvaziava os conflitos antes de ter a comparação nova. Se ela falhava, a roda de antes continuava clicável, com zero conflitos na conta e o pacote liberado
  - Dois cenários diziam mais do que o teste conferia: o da janela pequena não media a altura, e o do nome do golpe lia o modelo, e não a janela
  - O nome para o leitor de tela não tinha teste. Ele chegava ao item da lista, ao contrário do que a revisão concluiu: o item usa o nome do painel que tem dentro
- Não repetir: apagar o que está na tela antes de ter o que pôr no lugar
- Próxima ideia: trocar tudo de uma vez, quando o plano novo chega, e quebrar de propósito o que cada teste novo confere

### Ligar e desligar na hora, tentativa 1: FALHOU

- Mudança: a chave de um mod sem aviso nem conflito dispensa a confirmação (`ToggleModAsync` e `ToggleAdvisor`)
- Resultado: o `revisor` reprovou os itens 2.1, 2.5 e 2.12
- Causa:
  - O conflito só era visto ao desligar. Ao ligar, valiam os avisos, que contam como desligado um mod de `~mods_disabled` que o jogo ainda carrega
  - Um mod que não pôde ser lido não tem lista de arquivos, e "não sei" passou por "não há conflito"
  - A leitura do topo que uma operação interrompia recomeçava, e outra começava por cima dela, sem ninguém para interromper a primeira
- Não repetir: tratar a falta de aviso como prova de que nada mais muda
- Próxima ideia: o conflito vale para quem entra e para quem sai, o ilegível avisa, e uma leitura só começa depois de parar a anterior

### Ligar e desligar na hora, tentativa 2: FALHOU

- Mudança: o conflito visto também ao ligar, com os mods de `~mods_disabled` que o jogo ainda carrega (`ToggleAdvisor.HasConflict`)
- Resultado: o `revisor` reprovou o item 2.12
- Causa: `Inventory.OverlapsOf` junta os mods de mesmo ID, e o ID não diz em qual das duas pastas o mod está. Duas versões no mesmo lugar das duas contavam como um mod só
- Não repetir: usar o ID para distinguir um mod de `~mods` de um de `~mods_disabled`
- Próxima ideia: comparar os arquivos de quem muda direto com os de quem fica

Pelo [protocolo do loop](../AGENTS.md#protocolo-do-loop), cada tentativa que falha entra aqui na hora, em poucas linhas:

```markdown
### F10, tentativa 2: FALHOU
- Mudança: o que foi alterado, e em que arquivo
- Resultado: o teste ou o item da rubrica que reprovou, com a mensagem
- Causa: por que falhou
- Não repetir: o que a próxima tentativa não deve fazer
- Próxima ideia: o que tentar em seguida
```

Ao fechar a fase, apague o que já virou teste e reduza o resto a uma linha nas listas abaixo, no formato delas: **o que não repetir**, o que aconteceu e por quê, e o que vale *hoje*, com a decisão ou o teste em que dá para conferir. Não cite um commit da branch: com o squash, ele não chega à `main`. O que deu certo de primeira vai para o [DECISOES.md](DECISOES.md).

## Ferramentas e formato dos arquivos

- **Confiar no código de saída do `retoc`.** Sem o `global.utoc`, ele termina com código 0 e não extrai nada; só o texto diz `Extracted 0 (1 failed)`. *Hoje:* os contadores da saída são lidos. ([F0](tasks/F0_FERRAMENTAS.md))
- **Extrair um mod sozinho, com `to-legacy` na pasta dele.** Os imports de um container são só números, e sem o pacote citado por perto viram `/Engine/UnknownPackage`. Empacotar isso quebra o asset. *Hoje:* a extração põe ao lado os pacotes do jogo e os mods vizinhos que ele cita. ([F0](tasks/F0_FERRAMENTAS.md), [F9](tasks/F9_TRAJES.md))
- **Abrir juntos os containers do jogo e os dos mods.** As versões do índice são diferentes, e o `retoc` recusa. *Hoje:* o `global` é reempacotado na versão dos mods. ([F0](tasks/F0_FERRAMENTAS.md))
- **Copiar os dados crus de um mod, sem converter.** O `pack-raw` não refaz o cabeçalho: tirado um arquivo de dois, o container continuou anunciando os dois. *Hoje:* tudo passa pela conversão, com os vizinhos. ([F9](tasks/F9_TRAJES.md))
- **Usar `retoc verify` para julgar mods de outras pessoas.** Outros empacotadores gravam o hash do cabeçalho de outro jeito, e o `WalkFix_P`, íntegro, é reprovado. *Hoje:* ele só vale para os pacotes gerados aqui. ([F0](tasks/F0_FERRAMENTAS.md))
- **Usar o mesmo usmap para todos os assets.** Ao ler um Blueprint, o UAssetAPI registra o schema dele no usmap, e a versão do mod mudaria a gravação da versão do jogo. *Hoje:* cada asset usa uma cópia isolada. ([F0](tasks/F0_FERRAMENTAS.md))
- **Carregar a `EffectTable` do jeito padrão.** Menos de 1 MB em disco ocupava 515 MB de memória, quase tudo em nomes repetidos. *Hoje:* os nomes são compartilhados, e ela ocupa 104 MB. (`158e920`)

## Comparar e juntar

- **Tratar como conflito todo arquivo tocado por dois mods**, como faz o StellarTool. Dois mods podem mudar entradas diferentes do mesmo arquivo, e aí não há o que escolher. Além disso, os paks que ele gerou saíram corrompidos. *Hoje:* o merge é por valor, e todo pacote é relido e comparado antes de ser gravado. ([PLANO, §5.1](tasks/PLANO.md))
- **Chamar o pacote de `ZZ_Merged_P`, para carregar por último.** Neste jogo vale o mod que vem primeiro em ordem alfabética, e o pacote perdia para qualquer outro que trouxesse os mesmos arquivos. *Hoje:* `00_Merged_P`. O final `_P` dos arquivos também não pode sair, porque quem não o tem perde. (decisões 59, 99 e 133)
- **Copiar como estão as células em que o autor fechou a lista antes da hora.** O jogo descarta a célula inteira, e o golpe fica mais fraco que no original. *Hoje:* a lista é consertada antes da comparação. (teste 6, decisão 80)
- **Usar a data do arquivo como idade do jogo ou do mod.** Ela muda a cada cópia ou instalação. *Hoje:* vale a data de compilação do executável e a de publicação do download. (decisões 6 e 7)
- **Diferenciar maiúsculas ao conferir os imports.** O jogo não diferencia, e pacotes corretos eram recusados por `materials` no lugar de `Materials`. *Hoje:* só os imports são comparados sem essa diferença. (`41ec8e1`)
- **Descrever a troca de traje do All-in-One pelos nomes das linhas.** O plano citava `TR_Player_EquipDefaultNanoSuit`, que é da sala de treino e em que o mod não mexe. *Hoje:* a cadeia vem do grafo de citações de todas as tabelas. (decisões 12 e 13)

## Instalar e desfazer

- **Desativar um mod só mudando-o de pasta.** A Unreal procura `.pak` em todas as subpastas de `Paks`. *Hoje:* os arquivos ganham também o final `.disabled`. (decisão 21)
- **Guardar em `~mods_disabled` o pacote desinstalado, a versão anterior ou os registros.** Foram três versões do desfazer e duas da reinstalação até a regra do usuário: a pasta é só para mods desativados. *Hoje:* a cópia do pacote é apagada, com aviso e a oferta de guardar outra, e os registros ficam em `%APPDATA%\SbModKit`. (decisões 51, 62, 63, 65, 67, 68 e 71)
- **Devolver só os arquivos que faltam da versão anterior.** O `.pak` é igual em todo pacote e parecia já estar no lugar: o desfazer o apagou, e o merge ficou pela metade em `~mods`. Depois, a correção passou a contar o `manifest.json`, que muda a cada geração, e tirava do jogo um pacote que estava certo. *Hoje:* a versão anterior volta inteira ou não volta, e o manifesto não conta. (decisões 73 e 74)
- **Mostrar a recusa da cópia só na faixa do alto da janela.** Ela ficava apagada atrás da confirmação, o usuário não viu, e a única cópia foi apagada. *Hoje:* o recado aparece na própria confirmação, que exige uma cópia ou o aceite explícito da perda. (decisão 77)
- **Confiar que mover um arquivo no WSL é uma operação só.** Quando não consegue renomear, o .NET cria o nome novo antes de tirar o antigo; com o jogo aberto, o mod ficava nos dois lugares. *Hoje:* a cópia que sobra é tirada. (`6231490`)
- **Guardar registros e perfis em `~/.config` no WSL.** A janela, no Windows, não via o que o `sbmod` fazia, e o `rollback` de um lado calculava o plano errado. *Hoje:* os dois usam `%APPDATA%\SbModKit`. (decisão 132)
- **Normalizar os caminhos de `~mods` a cada passo.** No Windows, um caminho com `~` faz o .NET ir ao disco, e planejar com 120 mods levava 10 segundos. *Hoje:* as pastas são lidas uma vez só. (`0196605`, `aa70bbc`)

## Janela e linha de comando

- **Mostrar o caminho do registro no comando de `rollback`.** O terminal o quebrou em duas linhas, e a quebra foi junto ao colar. *Hoje:* o comando usa o nome do pacote. (teste 3, decisão 61)
- **Gravar o pacote na pasta de saída antes da confirmação, na janela.** Quem clicava em **Agora não** ficava com um pacote que não quis. *Hoje:* ele fica numa pasta temporária até a instalação. (decisão 131)
- **Pedir ao usuário que marcasse "o jogo está fechado".** Dava para marcar com o jogo aberto. *Hoje:* isso é conferido na hora de confirmar. (decisão 130)
- **Explicar um grupo de mudanças em frases.** Um só grupo ocupava várias telas. *Hoje:* a explicação é uma árvore que começa recolhida. (decisão 140)
- **Contar só com o erro do leitor de JSON para achar um arquivo de tradução estragado.** Um `null` ou um campo vazio é JSON válido: o arquivo de quem ainda está traduzindo derrubava a janela e o `sbmod` ao abrir, em qualquer idioma. E, com a palavra `yes` vazia, o Enter de quem desiste confirmaria a mudança no jogo. *Hoje:* o que está vazio conta como falta e sai em inglês, e o resto vira um recado. (`LanguagesTests`, [F10](tasks/F10_IDIOMAS.md))
- **Procurar o que falta traduzir só no que passa pelas funções de tradução.** Os motivos do recado acima foram escritos direto no erro: saíam em inglês no meio da frase em português, com todos os testes passando. *Hoje:* um teste acusa qualquer frase do código fora da tradução. (`TranslationTests`)
- **Mandar o usuário fazer algo que ninguém experimentou.** Quando a escolha do idioma não era guardada, a janela dizia "escolha de novo". O idioma já estava em uso, e escolher o mesmo na lista não faz nada. *Hoje:* ela manda escolher na próxima vez que for aberta, e o teste segue o conselho até a escolha ficar guardada. (`LanguageScreenTests`, [F10](tasks/F10_IDIOMAS.md))
- **Escrever o `--json` na codificação do console do Windows.** Caracteres viravam `??`. *Hoje:* o que não é ASCII sai como `\uXXXX`. (`d9fb612`)
- **Conferir as telas só na largura em que a janela abre.** Com 960 px, que ela aceita, os botões de Mods e Downloads saíam cortados ou deixavam uma letra por linha para o nome do mod. *Hoje:* eles passam para baixo do nome, e o teste usa as duas larguras. (`LanguageScreenTests`)
- **Pôr o fundo da janela num `ImageBrush`.** Ele refaz a imagem inteira a cada quadro, e a rolagem ficava pesada. *Hoje:* o fundo é uma `Image` atrás de tudo, que só redesenha o pedaço que mudou, com a interpolação mais simples (`LowQuality`). Só essa última troca levou o teste numa janela alta de 31 para 9 s. ([F11](tasks/F11_VISUAL.md))
- **Pôr todas as letras embutidas na mesma pasta.** Quando falta um sinal numa letra, o Avalonia o procura nas outras da pasta antes de seguir a ordem pedida: o til de `~mods` saía na Michroma, mais alto que o texto, e não na Inter. *Hoje:* uma pasta por letra. (`ThemeTests.Cada_texto_sai_na_letra_do_lugar_dele`)
- **Dar um halo a um controle só com `BoxShadow`.** Os controles com modelo do Avalonia recortam o que sai deles, e o halo some sem nenhum aviso. As listas (`ItemsControl`) e as rolagens em volta também recortam: em **Juntar Mods**, a caixa marcada perdia o lado esquerdo. *Hoje:* os controles com halo e as listas não recortam, e as rolagens têm uma folga. (`ThemeTests.O_que_esta_escolhido_tem_um_halo_azul_em_volta` e `ThemeTests.Todo_halo_cabe_dos_lados`)
- **Dar às abas uma lista que se enche aos poucos.** O `TabStrip` escolhe a primeira aba assim que ela entra. A janela abria **Mods** antes de as outras cinco telas existirem, e o topo procurava uma que ainda não estava lá: aparecia "Sequence contains no elements", sem a contagem. *Hoje:* as seis entram juntas. (`NavigationScreenTests`)
- **Pôr um texto numa linha mais baixa que a letra.** O número do topo saía sem a parte de baixo, e o teste dos textos cortados não viu, porque só comparava o tamanho da linha com o lugar dela. *Hoje:* ele também compara o que cada letra desenha. (`LanguageScreenTests.Nenhum_texto_sai_cortado`)
- **Mudar de passagem a conta de um recado que já existia.** O ponto da aba **Pacotes** e o recado da abertura passaram a usar a mesma conta, e a do recado deixou de somar um pacote já refeito, sem estar na spec nem ter um teste. O revisor reprovou a 1ª tentativa da etapa 2 da F11 por isso. *Hoje:* a regra está na spec e nas decisões, com um teste de um pacote que tem as duas cópias. (`PackagesScreenTests.Um_pacote_ja_refeito_nao_pede_atencao`)
- **Testar que uma tecla não vale num campo, e não como se sai dele.** O teste punha o cursor no campo pelo código e nunca tentava sair com o mouse. O usuário clicou na busca e ficou sem Q e E até clicar numa aba. *Hoje:* um clique em outro lugar ou Esc sai do campo, e o teste clica em cada tipo de lugar. (`NavigationScreenTests.Sai_se_do_campo_com_um_clique_fora_dele_ou_com_Esc`)
- **Contar que o Windows abre o menu da barra de título só por ela dizer que é uma.** O Avalonia prende o mouse à janela ao apertar o botão direito, e o soltar, que abriria o menu, deixa de contar na barra. Com dois cliques, abria. *Hoje:* a barra solta o mouse ao apertar. (`NavigationScreenTests.O_botao_direito_na_barra_de_titulo_nao_prende_o_mouse`)
- **Pôr o nome aberto numa coluna do tamanho dele, com o lápis ao lado.** Uma coluna `Auto` mede o texto sem limite, e um nome comprido passava por cima da chave **Ligado** em vez de ir para a linha de baixo. O teste dos textos cortados não viu, porque nada saía cortado: só ficava em cima de outra coisa. Apareceu ao olhar as imagens. *Hoje:* o nome fica com o que sobra ao lado do lápis, e um teste confere que ele não encosta em nada. (`ToggleScreenTests` e `PackagesScreenTests`)
- **Contar que outro item da lista abre do começo.** O Avalonia aproveita a mesma rolagem para o item seguinte, e ele abria já rolado até onde o anterior estava, no grupo ao lado da lista de **Mods**, em **Downloads**, em **Arquivos em Comum** e em **Pacotes**. O primeiro caso foi o revisor que apontou; os outros apareceram ao procurar o mesmo defeito nas telas vizinhas. *Hoje:* a rolagem volta ao começo quando o item é outro. (`NavigationScreenTests.Outro_item_da_lista_abre_no_comeco`)

## Testes

- **Escrever o roteiro de um golpe sem conferir que comando o aciona.** O teste 6 mandava fazer o Reflexo, e as células testadas eram as do Reflexo Encadeado: a sessão de jogo não respondeu nada. *Hoje:* a skill `roteiro-de-teste` confere golpe, inimigo e zona nas tabelas.
- **Começar as partes da suíte no mesmo instante.** Cada processo abre o `StellarBlade.usmap` só para si, e outro cai com `is being used by another process`. *Hoje:* ela roda em partes simultâneas, com 3 segundos entre um início e outro. (skill `suite`)
- **Conferir a volta do perfil comparando o plano dela com o da ida, nome por nome.** Um mod do perfil aparece com o nome de quando ele foi guardado: numa volta certa, 47 dos 68 nomes não batiam. *Hoje:* um `sbmod scan` depois da ida e outro antes da volta mostram se alguém mexeu nos mods. (skill `suite`)
- **Conferir a saída do `sbmod` só neste computador.** No GitHub, o Spectre.Console liga as cores, e no Windows de lá a codificação do console (437) não tem o `ã`: 4 testes do idioma passavam aqui e falharam depois do merge. *Hoje:* os testes rodam o `sbmod` sem as cores, com a variável do GitHub ligada em um deles, e num console em UTF-8. (`LanguageCommandTests`)
- **Conferir a aparência pela marca que o código põe.** O teste das letras passaria com a janela na letra errada, e o dos números não viu um "-6" fora da Saira, porque só olhava o que já estava marcado como número. *Hoje:* os testes leem o que saiu desenhado, e o que é um número eles decidem pelo que está escrito. (`ThemeTests` e `AppearanceTests`)
- **Medir o contraste só onde a tela de teste põe cada texto.** Faltavam a borda do planeta, por onde um texto passa ao rolar e que clareia numa janela maior, o texto selecionado, que caía a 2,82 para 1, e o contorno do teclado, que cobria letras. Por isso a etapa 1 da F11 levou 5 tentativas: em cada revisão aparecia mais um caso. *Hoje:* cada um tem um teste. Numa peça nova, liste antes os estados e os lugares em que ela pode aparecer. (`ThemeTests`, [F8](tasks/F8_INTERFACE.md#como-foi-testado))
- **Escrever "todo" ou "cada" num documento sem procurar a exceção.** O revisor reprovou o item 2.5 quatro vezes por frases assim, sobre as cores, os avisos e o contraste, e mais uma na etapa 3 da F11, sobre onde ficam os botões e o que cada tela mostra. *Hoje:* a F8 e a F11 dizem também o que fica de fora. ([F11](tasks/F11_VISUAL.md#as-peças))
- **Conferir uma tela refeita pelo modelo dela.** Na 1ª tentativa da etapa 3 da F11, alguns testes novos liam o que a tela deveria mostrar, e não o que ela mostrava: sem a linha no layout, eles passariam. Um deles tinha trocado uma conferência que lia a tela. O teste de F2 também só apertava a tecla em **Mods**, com a spec já dizendo que ela vale em três telas. *Hoje:* os textos novos são procurados na janela desenhada, menos três que só aparecem com o mouse em cima, e F2 é testada nas três telas, pela tecla e pelo rodapé. (`NavigationScreenTests`, `PackagesScreenTests` e `ProfilesScreenTests`)
- **Dizer o que uma instalação de vários mods desfaria olhando para um só.** Bastava um dos mods do download ainda estar no jogo para a tela dizer que todos sairiam, inclusive um já apagado. *Hoje:* cada mod é procurado à parte. (`PackagesScreenTests`)
- **Escrever uma frase da tela pensando só no caso mais comum.** Na 2ª tentativa da etapa 3 da F11, **Pacotes** prometia a volta de um mod compactado em zip sem ver se o zip ainda existe, e chamava de tabela também os shows: um pacote com 59 shows e 1 tabela diria "60 tabelas". *Hoje:* o que volta sai das mesmas regras do instalador, e o teste compara a tela com o plano em cada jeito de desativar; e a tela diz quantas são tabelas e quantos são shows. Numa frase nova, liste antes cada situação em que ela aparece: cada jeito de desativar um mod, cada tipo de arquivo. (`PackagesScreenTests`)
- **Escrever no cenário mais do que o teste dele confere.** A 3ª tentativa da etapa 3 da F11 reprovou por isso. O teste do desenho de **Arquivos em Comum** pulava duas peças exatamente no mesmo lugar, porque as comparava pelo valor; o de Esc, em **Perfis**, não tinha escrito nada antes; e três dos quatro testes do nome comprido não olhavam a lista. *Hoje:* cada parte do "Então" de todos os cenários da etapa 3 tem uma linha do teste que a confere, e cada conferência nova foi vista falhar com o código quebrado de propósito. Nos outros também faltavam partes, como a posição ao lado da lista, o que aparece dentro de um grupo e o limite de sete nomes em cada coluna de um perfil. Releia o "Então" do cenário, palavra por palavra, ao lado do teste, e quebre de propósito o que cada parte diz. (`SharedScreenTests`, `ProfilesScreenTests`, `ToggleScreenTests`, `PackagesScreenTests`, `DownloadsScreenTests`, `KeyboardScreenTests`, `NavigationScreenTests` e `ThemeTests`)
- **Procurar só o tipo de lacuna que a revisão anterior apontou.** A etapa 3 da F11 passou por cinco revisões assim, e a 5ª ainda achou quatro comportamentos escritos na F8 que nenhum teste acionava, como o lápis ao lado do nome. *Hoje:* antes de chamar o revisor, a F8 é relida frase por frase, cada uma com o teste dela, e o `LayoutPartsTests` cobra um teste para cada comando, evento e marca dos layouts. ([F8](tasks/F8_INTERFACE.md))
- **Conferir numa peça nova o texto e o lugar, e não a marca que diz o estado dela.** A 4ª tentativa da etapa 3 da F11 reprovou por isso: tirar do layout a cor de um mod desligado, a do grupo aberto ou a de um mod marcado em **Downloads** não derrubava nenhum teste, e a F8 não dizia o que elas querem dizer. *Hoje:* cada uma está na F8 e tem um teste que lê, na janela desenhada, a cor, a forma ou a presença dela, e a falta dela em quem não está nesse estado. O inventário passou por todas as telas da etapa 3, e cada conferência foi vista falhar sem a marca. Uma delas passava: o contorno de uma tecla comum também puxa para o azul do fundo, e olhar só o tom não o distinguia. Numa peça nova, procure no `.axaml` cada classe que muda com o estado (`Classes.…`) e ache o teste e a frase de cada uma. (`AppearanceTests`, `ThemeTests`, `KeyboardScreenTests`, `OutlineScreenTests`, `PackagesScreenTests` e `ProfilesScreenTests`)
- **Reprovar uma mudança por qualquer teste ou frase que falte, relendo tudo a cada rodada.** O revisor trabalha por amostra: na etapa 3 da F11, as lacunas da 5ª rodada já estavam no código nas anteriores, e o critério não tinha fim. *Hoje:* só um defeito reprova, a rodada seguinte vê só o que mudou, e o que nenhum teste aciona numa tela sai de uma lista feita pelo `LayoutPartsTests`. (decisão 176)
- **Reler o disco no kit de teste a cada vez que uma tela pede um nome.** A lista de **Mods** o pede uma vez por mod, e com 144 mods cada uma relia 432 arquivos: aqui eram 7 s, e no Windows, mais de um minuto. O teste do topo passou do limite de 60 s no GitHub duas vezes. *Hoje:* o kit guarda a última leitura, como o workspace de verdade. (`NavigationScreenTests.O_topo_diz_quantos_estao_ligados_e_o_perfil`)
- **Medir o lugar de um botão logo depois de clicar nele.** Apertado, ele encolhe a 98%, e a volta é uma animação, que segue o relógio: às vezes a medida sai no meio dela, 1 ou 2 px fora do lugar. No GitHub, falhou uma vez em duas execuções; aqui, a medida saiu no meio em 2 de 301 cliques. *Hoje:* o teste espera o botão voltar ao tamanho dele, com `Screen.ReleaseAsync`. (`NavigationScreenTests.O_grupo_escolhido_abre_ao_lado_e_na_janela_estreita_dentro_da_lista`)
- **Anotar o lugar de uma peça que ainda anda e só depois desenhar a janela.** O bloco de uma chave leva 0,12 s para chegar à outra ponta. O teste do contraste a desligava, anotava onde o bloco estava e tirava a imagem com ele já fora dali. No GitHub, passou nas execuções da branch e falhou no Windows depois do merge da F11, com 1,02 para 1. A 1ª correção esperava todas as chaves e travou no GitHub, no Linux e no Windows: o Avalonia só anima o que está visível, e uma chave escondida no caminho não chega nunca. *Hoje:* a medição espera só as chaves visíveis pararem. Um teste que depende da velocidade só está consertado depois de passar com a máquina mais lenta: aqui, uma pausa de 3 a 15 ms em cada quadro mostrou a trava. (`ThemeTests.Uma_chave_so_e_medida_depois_de_parar` e `ThemeTests.Uma_chave_escondida_no_caminho_nao_prende_a_medicao`)

## Ainda sem explicação

- **As VIP Guard morrem em câmera lenta** mesmo com o pacote que a tira dos outros inimigos. O show da morte em pé é o mesmo que funciona nos outros, então a causa deve estar na luta ou no golpe. Falta refazer o teste 3 quando o save chegar lá. ([TESTES_NO_JOGO.md](TESTES_NO_JOGO.md))

## Descartado sem tentar

Não proponha de novo sem um motivo novo.

- **Descrições escritas por um LLM.** Trabalho demais para um extra desnecessário: o objetivo é juntar mods. Decisão do usuário, em 2026-12-25. ([F9](tasks/F9_DESCRICOES.md))
- **Rodar os scripts do UE4SS num interpretador de Lua fechado para ler as configurações.** Seria executar código de um download só para listá-lo. (decisão 107)
