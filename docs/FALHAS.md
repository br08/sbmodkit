# Tentativas que falharam e por quê

Leia antes de escolher uma abordagem. O que está aqui já foi tentado, ou presumido, e não deu certo.

## Tentativas em andamento

### F11, etapa 1, tentativa 1: FALHOU
- Mudança: o tema único, com as cores, as letras e o fundo (`2e8564c`), e os documentos (`8d52a7c`)
- Resultado: a camada 1 passou, e o revisor reprovou os itens 2.1, 2.5 e 2.17
- Causa: o teste das letras só resolve os recursos, e passaria com a janela ainda na Inter. O do contraste só mede os contornos de uma lista de nomes, em que faltava o título dos blocos que abrem e fecham, com 1,57 para 1, e não visita a tela "Não consegui abrir o jogo". O laranja e a letra dos números na árvore não têm teste. Os documentos dizem que toda cor está no `Palette.axaml`, e há cores nos estilos, na chave, no `App.axaml` e no `HaloTextBlock`
- Não repetir: conferir o recurso em vez do que o controle usa de fato, e afirmar "todas" sem procurar as exceções
- Próxima ideia: um teste que abre a janela e lê a letra de cada controle, medir o contorno que faltava e clareá-lo, visitar a tela que faltava e levar as cores para o `Palette.axaml`

### F11, etapa 1, tentativa 2: FALHOU
- Mudança: uma pasta por letra, o contorno dos blocos, as cores no `Palette.axaml` e os testes da letra, das cores e da árvore (`bf32401`, `b01ef29`)
- Resultado: a camada 1 passou, com 1174 testes, e o revisor reprovou de novo os itens 2.1, 2.5 e 2.17, por pontos menores
- Causa: o teste só trata como número o trecho que o código já marca como número, e por isso aceitou "-6" na Rajdhani, nas opções de um conflito. Dois lugares ficam fora da medida do contraste: Downloads sem pasta, e o nome aberto sobre o halo dele. O halo não tem teste. Os documentos dizem que todo aviso tem ícone, e nenhum tem, e resumem demais o laranja e o halo
- Não repetir: usar no teste a mesma marca que o código põe, em vez de olhar o que está escrito; e corrigir só o que o revisor citou, sem conferir contra a folha de peças (`12-pecas.png`) o resto do que o documento promete
- Próxima ideia: o triângulo nos avisos e a Saira nos valores dos conflitos, como na folha de peças; um teste que compara os pontos em volta de cada controle com e sem o halo; e reler frase por frase o que a F8 e a F11 dizem da aparência

### F11, etapa 1, tentativa 3: FALHOU
- Mudança: o triângulo nos avisos, a Saira nos valores dos conflitos, o halo sem recorte e os testes de cada um (`16b0626`, `c503f4a`)
- Resultado: a camada 1 passou, com 1181 testes, e o revisor reprovou pela terceira vez os itens 2.1, 2.5 e 2.17. Pelo protocolo, a etapa parou à espera do usuário
- Causa: pela conta do revisor, a contagem de um grupo desligado fica em 4,14 para 1 quando para em cima da borda do planeta, porque os 80% de opacidade valem também para o fundo do cartão. O teste mede cada tela numa posição só, com poucos grupos. Por isso também é falsa a frase da F11 que diz que esse texto passa no contraste. A imagem de fundo e o laranja dos títulos não têm teste
- Não repetir: medir o contraste só onde a tela de teste põe cada texto
- Próxima ideia: apagar só o que está escrito no grupo, e não o cartão; medir com grupos desligados em cima da borda; e um teste que falhe sem a imagem de fundo ou sem o laranja dos títulos

### F11, etapa 1, tentativa 4: FALHOU
- Mudança: a borda do planeta mais escura, o grupo desligado apagado pela cor do texto, os títulos sem franjas e os testes de cada um (`8069473`, `9de2a2a`). O usuário liberou esta tentativa
- Resultado: a camada 1 passou, com 1196 testes, e o 2.17 também. O revisor reprovou os itens 2.1 e 2.5. A etapa parou de novo à espera do usuário, e só resta uma tentativa
- Causa: o texto selecionado com o mouse guarda a cor dele sobre o azul da seleção, `#1F5FA8`, e nenhum teste seleciona um texto. Desenhado e medido depois da revisão: texto de apoio em 2,82 para 1, valor novo em laranja 2,92, recado de erro 4,14. Por isso é falsa a frase da F11 que diz que cada par de texto e fundo é medido. A da F8 sobre os seis tamanhos de janela também é: eles só servem para achar a cor mais clara da imagem, e as telas são medidas em 1280 de largura
- Não repetir: tratar os estados dos controles como todos os estados do texto
- Próxima ideia: texto selecionado em branco, que dá 6,44 para 1; um teste que selecione cada texto que se pode copiar, também na árvore, e o meça; e corrigir as duas frases

Pelo [protocolo do loop](../AGENTS.md#protocolo-do-loop), cada tentativa que falha entra aqui na hora, em poucas linhas:

```markdown
### F10, tentativa 2: FALHOU
- Mudança: o que foi alterado, e em que arquivo
- Resultado: o teste ou o item da rubrica que reprovou, com a mensagem
- Causa: por que falhou
- Não repetir: o que a próxima tentativa não deve fazer
- Próxima ideia: o que tentar em seguida
```

Ao fechar a fase, apague o que já virou teste e reduza o resto a uma linha nas listas abaixo, no formato delas: **o que não repetir**, o que aconteceu e por quê, e o que vale *hoje*, com a decisão, o teste ou o commit em que dá para conferir. O que deu certo de primeira vai para o [DECISOES.md](DECISOES.md).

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

## Testes

- **Escrever o roteiro de um golpe sem conferir que comando o aciona.** O teste 6 mandava fazer o Reflexo, e as células testadas eram as do Reflexo Encadeado: a sessão de jogo não respondeu nada. *Hoje:* a skill `roteiro-de-teste` confere golpe, inimigo e zona nas tabelas.
- **Começar as partes da suíte no mesmo instante.** Cada processo abre o `StellarBlade.usmap` só para si, e outro cai com `is being used by another process`. *Hoje:* ela roda em partes simultâneas, com 3 segundos entre um início e outro. (skill `suite`)
- **Conferir a volta do perfil comparando o plano dela com o da ida, nome por nome.** Um mod do perfil aparece com o nome de quando ele foi guardado: numa volta certa, 47 dos 68 nomes não batiam. *Hoje:* um `sbmod scan` depois da ida e outro antes da volta mostram se alguém mexeu nos mods. (skill `suite`)
- **Conferir a saída do `sbmod` só neste computador.** No GitHub, o Spectre.Console liga as cores, e no Windows de lá a codificação do console (437) não tem o `ã`: 4 testes do idioma passavam aqui e falharam depois do merge. *Hoje:* os testes rodam o `sbmod` sem as cores, com a variável do GitHub ligada em um deles, e num console em UTF-8. (`LanguageCommandTests`)

## Ainda sem explicação

- **As VIP Guard morrem em câmera lenta** mesmo com o pacote que a tira dos outros inimigos. O show da morte em pé é o mesmo que funciona nos outros, então a causa deve estar na luta ou no golpe. Falta refazer o teste 3 quando o save chegar lá. ([TESTES_NO_JOGO.md](TESTES_NO_JOGO.md))

## Descartado sem tentar

Não proponha de novo sem um motivo novo.

- **Descrições escritas por um LLM.** Trabalho demais para um extra desnecessário: o objetivo é juntar mods. Decisão do usuário, em 2026-12-25. ([F9](tasks/F9_DESCRICOES.md))
- **Rodar os scripts do UE4SS num interpretador de Lua fechado para ler as configurações.** Seria executar código de um download só para listá-lo. (decisão 107)
