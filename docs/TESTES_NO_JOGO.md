# Roteiro de testes no jogo

Só o jogo aberto responde a estas perguntas. Cada teste diz o que instalar, o que olhar e como anotar.

**Antes de começar:** faça uma cópia do seu save. Nada aqui altera saves de propósito, mas vale a precaução.

**Idioma:** os botões e recados citados aqui estão em português. Para vê-los assim, escolha **Português (Brasil)** no rodapé da janela, ou rode `sbmod language pt-BR`.

**Nomes dos pacotes:** os dos testes 3, 4 e 7 começam com `ZZ_`, porque foram gerados antes do resultado do teste 1. Hoje o pacote de um merge começa com `00_`, já que vale o mod que vem primeiro em ordem alfabética. Nestes testes, o nome não muda nada: depois da instalação, nenhum mod ligado traz os mesmos arquivos que eles.

**Para desfazer:** os testes 2 a 4, o 6 e o 7 usam `sbmod install`; desfaça cada um com o `sbmod rollback` que ele mostra no fim. O teste 13 desfaz no próprio roteiro, e o 14 termina de volta no perfil `Custom Mods`. O teste 5 desfaz pela própria interface. O teste 10 termina trocando de volta para o seu perfil. O teste 11 tem a própria limpeza, no fim dele. Nos testes 1, 8 e 10, feche o jogo e apague de `~mods` só as pastas que eles mandaram copiar; todas começam com `SBModKit`.

## 1. Qual mod vence quando dois trazem o mesmo arquivo (F0)

Este teste também confirma que o jogo carrega os paks gerados pelo SBModKit.

1. Gere os paks: `sbmod lab priority`. Eles saem em `out/testes-no-jogo/prioridade/`.
2. Copie as quatro pastas (`SBModKit_A`, `SBModKit_K1`, `SBModKit_K2`, `SBModKit_Z`) para `D:\Games\Stellar Blade\SB\Content\Paks\~mods\`.
3. Abra o jogo, carregue um save e leia a dica na tela de carregamento. Use uma viagem rápida para ver a tela de novo.

Todas as dicas do jogo viram uma só. A que aparecer diz qual regra vale:

| A dica fala de…    | Texto                                                         | Regra                                      |
| ------------------ | ------------------------------------------------------------- | ------------------------------------------ |
| **Peixe**          | Cada peixe tem um local e uma isca preferidos.                | vence a primeira pasta em ordem alfabética |
| **Telefone**       | Use o Telefone para viajar rapidamente para outros locais.    | vence a última pasta                       |
| **Rabo de cavalo** | Você pode ajustar o comprimento do rabo de cavalo da EVE…     | vence o primeiro nome de arquivo           |
| **Mapa**           | Abra o Mapa para ver os pedidos disponíveis nas proximidades. | vence o último nome de arquivo             |
| Dicas variadas     | as de sempre                                                  | o jogo não carregou os paks                |

Resultado: `Peixe`

### Confirmação com os seus mods, sem instalar nada

Vale com `Eve-All-in-One-Mod_P`, `ESE-Shield_P` e `Modified Execution Damage_P` os três em `~mods`, como estavam antes do teste 2. Eles disputam duas tabelas, e em cada uma só um deles tem efeito:

- **EffectTable**, entre o ESE-Shield e o All-in-One. Com o All-in-One, a varredura do drone deixa os inimigos marcados por 30 s; com o ESE-Shield, por 3,5 s, como no jogo original. A primeira melhoria da varredura acrescenta 5 s no jogo original e 1 s com o All-in-One.
- **SkillResultTable**, entre o All-in-One e o Modified Execution Damage, que estão na mesma pasta. O Bloqueio Perfeito com a espada, fora do Modo Tachy, tira do inimigo 1 ponto de Equilíbrio no jogo original, 2 com o All-in-One e 6 com o Modified Execution Damage.

1. Use a varredura do drone e conte quanto tempo os inimigos ficam marcados. Não conte a onda que se espalha: ela leva 3,5 s com ou sem o All-in-One.
2. Faça bloqueios perfeitos com a espada num inimigo comum e veja quanto o Equilíbrio dele cai em cada um. Se for difícil contar os pontos, conte quantos bloqueios são precisos para quebrá-lo: com 6 por bloqueio, bem menos que com 2.

| Inimigos marcados              | Equilíbrio por bloqueio | Quer dizer                                                                                           |
| ------------------------------ | ----------------------- | ---------------------------------------------------------------------------------------------------- |
| 3,5 s, ou 8,5 s com a melhoria | 2                       | vence o primeiro em ordem alfabética: o ESE-Shield na EffectTable e o All-in-One na SkillResultTable |
| 30 s, ou 31 s com a melhoria   | 6                       | vence o último: o All-in-One na EffectTable e o Modified Execution Damage na SkillResultTable        |
| outra combinação               |                         | a ordem não é a alfabética; anote o que viu                                                          |

O resultado deve concordar com o da dica da tela de carregamento. Ele também mostra o que está valendo hoje: em cada tabela, o que o mod perdedor muda não tem efeito, inclusive a troca de traje do mod que perde a EffectTable. Para ter os três, junte-os na tela **Juntar Mods** da interface ou com `sbmod merge`.

Inimigos marcados: `~8 s` Equilíbrio por bloqueio: `2`

As duas tabelas concordam com a dica da tela de carregamento: vence o primeiro em ordem alfabética, o ESE-Shield na `EffectTable` e o All-in-One na `SkillResultTable`. Os ~8 s batem com o jogo original para quem tem a primeira melhoria da varredura: 3,5 s da linha mais 5 s da melhoria.

A primeira contagem deu 3,5 s porque foi a onda que se contou: o roteiro ainda não dizia o que cronometrar. A onda leva 3,5 s com ou sem o All-in-One.

## 2. All-in-One sem a troca de traje e com o dano de execução (F4)

1. Gere o pacote, se ele ainda não estiver em `out/Eve-All-in-One-Mod_edited_P/`:
   `sbmod edit all-in-one --off "troca de traje" --off "tabela velha"`
2. Instale, tirando também os outros mods que trazem as mesmas tabelas:
   `sbmod install Eve-All-in-One-Mod_edited_P --disable "Modified Execution Damage_P" ESE-Shield_P`
   Se algum deles não estiver instalado, tire-o do comando. O próprio programa avisa se sobrar um mod que atrapalhe o teste.
3. No jogo, confira:

| O que fazer                          | O que deve acontecer                                                                                         | Resultado                          |
| ------------------------------------ | ------------------------------------------------------------------------------------------------------------ | ---------------------------------- |
| Deixar o escudo da EVE chegar a zero | A roupa não muda                                                                                             | `A roupa não muda`                 |
| Executar um inimigo comum atordoado  | Tira bem mais vida que sem o mod                                                                             | `Tira bem mais vida que sem o mod` |
| Executar um chefe atordoado          | Tira bem mais vida que sem o mod                                                                             | `Tira bem mais vida que sem o mod` |
| Usar a varredura do drone            | Os inimigos ficam marcados por cerca de 30 s (no jogo original, 3,5 s, ou 8,5 s com a melhoria da varredura) | `~30 s`                            |

A varredura do drone e a execução do chefe mostram se a `EffectTable` do pacote foi carregada, porque neste pacote elas só mudam nessa tabela; a execução do inimigo comum muda também na `SkillResultTable`. Se os inimigos ficarem marcados pelo tempo do jogo original, o problema é de instalação, e não da edição. Não conte a onda que se espalha: ela leva 3,5 s com ou sem o mod. Na primeira tentativa, foi a onda que se cronometrou.

**Resultado:** o pacote funcionou. As duas tabelas dele carregaram e, como a roupa não mudou, a troca de traje saiu de fato.

## 3. Dois mods da mesma tabela funcionando juntos (F5)

1. Gere o pacote, se ele ainda não estiver em `out/ZZ_Merged_P/`:
   `sbmod merge RemoveSlowMotion DeadEnemy --ignore-suspect DeadEnemy --out ZZ_Merged_P`
2. Instale: `sbmod install ZZ_Merged_P`
3. No jogo, confira:

| O que fazer                                             | O que deve acontecer                                        | Resultado                                                                                                                              |
| ------------------------------------------------------- | ----------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------- |
| Matar inimigos com a arma de fogo                       | Nenhuma câmera lenta na morte (os dois mods fazem isto)     | `Nenhuma câmera lenta ao matar com arma de fogo.`                                                                                      |
| Matar inimigos com a espada, em pé, caídos e no ar      | Nenhuma câmera lenta na morte (só o Smooth Combat faz isto) | `Não houve camera lenta ao matar com espada de pé, caídos ou no ar. Mas ao executar saltando (investida), teve camera lenta na morte.` |
| Jogar alguns minutos, com viagem rápida e troca de área | Nenhum travamento                                           | `Sem travamentos.`                                                                                                                     |

O pacote deixa de fora as 291 mudanças do DeadEnemy que citam shows de morte que não existem (veja o teste 7). Nessas mortes vale o show do jogo, que pode ter câmera lenta; se uma morte ainda tiver câmera lenta, anote o inimigo e a arma.

O único efeito que só o RemoveSlowMotion traz é difícil de achar: o inimigo que o jogo chama de `M_VipGuard`, morto com a arma de fogo, passa a soltar a recompensa 5 s depois. Ele só aparece na luta depois dos créditos do final em que a EVE se une ao Adam: são as guerreiras que ela enfrenta ali. Se você o encontrar, anote: `Ao matar as VIP Guard houve câmera lenta, mas nenhuma soltou qualquer recompensa visível, nem depois de 5s.`

4. Desfaça com `sbmod rollback ZZ_Merged_P`, o comando que a instalação mostra no fim, e confira que os dois mods voltaram a aparecer em `sbmod scan --all`.

Resultado do `rollback`: `Erro: Não consegui ler o registro de instalação …/~mods_disabled/2026-12-16 09-31-45 ZZ_Merged_P.sbmodkit.json: Could not find file …`

**Resultado:** o merge funcionou. As mortes pela espada saíram sem câmera lenta, e isso só o DeadEnemy faz. Antes do merge, ele não tinha efeito, porque na `CharacterDeadTable` valia o RemoveSlowMotion (veja o teste 1); então o jogo carregou a tabela do pacote. Uma tabela é carregada inteira, e por isso valem também as mudanças do RemoveSlowMotion. O `sbmod diff` do pacote instalado mostra 866 mudanças, as 1 157 dos dois mods menos as 291 deixadas de fora, e entre elas está a espera de 5 s do `M_VipGuard`.

A câmera lenta da investida não vem do pacote. A Investida, em que a EVE salta sobre o inimigo, usa os shows `P_Eve_Sword_Air_DropAttack…`, e eles já têm câmera lenta no jogo. Nenhum mod instalado mexe neles: o Smooth Combat tira a câmera lenta da Emboscada, o ataque pelas costas, mas não a da Investida.

Como você reconheceu o `M_VipGuard`, e com que arma ele morreu: `Pesquisei e descobri que são as guerreiras que a Eve enfrenta após a cena pós créditos do final secreto, quando se escolhe se unir ao Adam. São várias que aparecem pra você enfrentar. Usei a espada mesmo, em pé. Não sei se dá pra usar a arma de fogo, e agora não dá mais pra testar isso porque eu voltei o save para um bem distante dessa luta. Deixe como problema conhecido, e quando eu voltar pra essa parte aviso pra refazer o teste.`

**Problema conhecido:** as VIP Guard morreram com câmera lenta pela espada, em pé, ao contrário dos outros inimigos. Elas são mesmo o `M_VipGuard`: ele só aparece em `Nest_EndingVipGuard`, um grupo de inimigos do final, no Ninho. No pacote, a morte em pé dele usa o mesmo show sem câmera lenta que a de dezenas de outros inimigos, e esses morreram pela espada sem câmera lenta. A câmera lenta deve vir de outro lugar: da própria luta ou do golpe que as matou, como na investida. As três mortes dele que ficaram como no jogo, as das colunas Custom1, Custom7 e Custom8, não a explicam: são as causadas por lasers e fogo do cenário e pelo conteúdo do NIKKE (veja o teste 7). A falta da recompensa não diz nada: a espera de 5 s só vale para a morte pela arma de fogo.

Quando o save chegar de novo a essa luta, refaça esta parte: anote o golpe de cada morte e se a câmera lenta aparece em todas ou só na última da luta, e mate uma VIP Guard com a arma de fogo, se der.

Resultado das VIP Guard, refeito: `________`

O `rollback` falhou por um defeito do SBModKit, já corrigido, e não mexeu em nada. O registro estava em `~mods_disabled`. A instalação mostrava o comando com o caminho do registro, que tem espaços, e o programa o quebrou em duas linhas para caber no terminal; colado, o comando levou a quebra de linha para dentro do caminho. Agora a instalação mostra `sbmod rollback ZZ_Merged_P`, que também desfaz esta instalação.

Resultado do `rollback`, refeito: `Desfeito.`

O `rollback` refeito funcionou: o pacote foi para `~mods_disabled/outra cópia 2/ZZ_Merged_P`, o RemoveSlowMotion e o DeadEnemy voltaram para `~mods`, e saíram as 3 pastas vazias que a instalação criou. O `sbmod scan --all` mostra os mods como estavam antes do teste: na `CharacterDeadTable` vale de novo o RemoveSlowMotion, e o DeadEnemy volta a não ter efeito.

## 4. Golpes sem câmera lenta, refeitos a partir do jogo (F6)

Junta os sete mods do Smooth Combat e o RemoveSlowMotion num pacote só: 60 shows de skill e uma tabela.

1. Gere o pacote, se ele ainda não estiver em `out/ZZ_SemCameraLenta_P/`:
   `sbmod merge BetaBurst BlinkRepulse CounterAttacks PerfectDodge PerfectParry Retributions DeadEnemy RemoveSlowMotion --ignore-suspect DeadEnemy --out ZZ_SemCameraLenta`
2. Se o pacote do teste 3 estiver instalado, desfaça-o antes. Instale: `sbmod install ZZ_SemCameraLenta_P`
3. No jogo, confira cada golpe. O que pode dar errado aqui é a linha do tempo quebrar: animação que não toca, som ou efeito que some, golpe que trava a personagem.

| O que fazer                                                      | Sem câmera lenta? | Animação, som e efeitos normais? |
| ---------------------------------------------------------------- | ----------------- | -------------------------------- |
| Bloqueio Perfeito                                                | `sim`             | `sim`                            |
| Esquiva Perfeita                                                 | `sim`             | `sim`                            |
| Contra-ataque depois do Bloqueio Perfeito ou da Esquiva Perfeita | `sim`             | `sim`                            |
| Execução de um inimigo comum                                     | `sim`             | `sim`                            |
| Execução de um chefe                                             | `sim`             | `sim`                            |
| Ataque pelas costas                                              | `sim`             | `sim`                            |
| Habilidades Beta, incluindo a sequência de estocadas             | `sim`             | `sim`                            |
| Habilidades Burst                                                | `sim`             | `sim`                            |
| Blink e Repulse                                                  | `sim`             | `sim`                            |

A Investida, em que a EVE salta sobre o inimigo, continua com câmera lenta: nenhum dos mods mexe no show dela (veja o teste 3).

A sequência de estocadas aprimorada merece atenção: o show dela no BetaBurst tem um byte a mais num trecho que o jogo já desativa, e o pacote o leva exatamente como veio no mod. Como no teste 3, o pacote deixa de fora as 291 citações quebradas do DeadEnemy.

Observações: `No Blink tem um leve corte da animação na hora do teleporte, coisa de menos de 0,5 segundo, e a animação segue. O mesmo aconteceu depois que eu matei o Corruptor no Boss Challenge: na animação que se segue, entre uma transição e outra, especificamente quando a Eve vai fazer o "corte final", dá uma leve travada, mas a animação segue normal em seguida. A Investida ainda tem a câmera lenta, sem travamentos.`

**Resultado:** o pacote funcionou. Os golpes saíram sem câmera lenta, e nenhum perdeu animação, som ou efeito, nem a sequência de estocadas aprimorada, que o pacote copia como veio no BetaBurst. Os shows do pacote são os dos mods: 57 dos 60 são idênticos byte a byte aos originais. Nos outros 3, do Retributions, há uma chave de câmera lenta que o próprio jogo já deixa desligada; o mod grava esse `False` por extenso, e o jogo só o marca como zero. O pacote segue o jogo, e o valor é o mesmo.

O corte no teleporte do Blink é o efeito do mod. No jogo, os dois shows do Blink põem câmera lenta justamente no teleporte: num deles, o tempo cai para 10% por um instante, quando a EVE some; no outro, cai para a metade por meio segundo, enquanto ela some e reaparece. O BlinkRepulse desliga essas duas chaves, e só elas. Sem a câmera lenta, a EVE some e reaparece atrás do inimigo de uma vez, com a câmera junto, e isso parece um corte. Com o BlinkRepulse sozinho, seria igual: os dois shows do Blink no pacote são idênticos byte a byte aos dele.

A travada no fim do Corruptor vem da cena do jogo. O golpe final dele não é um show de skill, e sim uma cena, `MV_DED02_Elite_GrubShooterFinish_Master_BossChallenge`, em duas partes. A primeira tem câmera lenta própria e um QTE que pede o botão de bloqueio: o tempo cai para 30%, sobe para 70% e, quando o QTE começa, logo antes do corte final, cai para 7%, quase parado. Acertado o QTE, a cena pula para a segunda parte, a do corte final. Nenhum mod instalado traz arquivos dessa cena, e ela não usa nenhum arquivo do pacote.

A Investida segue com câmera lenta, como esperado.

## 5. A interface no Windows (F8)

A interface foi testada sem janela, no Linux. Este teste confere a janela de verdade.

1. Gere a pasta do programa: `dotnet publish src/SbModKit.App -c Release -r win-x64 --self-contained -o out/SBModKit-win-x64` e copie `tools/` para dentro dela. Se a pasta já existir em `out/`, use-a.
2. Copie `SBModKit-win-x64` para uma pasta do Windows **fora da pasta do jogo**, por exemplo `D:\Modding\SBModKit`, e abra `SbModKit.exe`. A primeira abertura demora alguns minutos.
3. Na tela **Mods**, clique em `Eve-All-in-One-Mod_P` na lista da esquerda. Não confunda com as duas cópias `Eve-All-in-One-Mod_edited_P`, que aparecem como desligadas. À direita aparecem os 20 grupos de mudanças do mod, cada um num cartão com uma chave **Ligado** ao lado do título. Desligue alguns grupos: a chave passa a dizer **Desligado**, o cartão fica mais apagado e o resumo no rodapé conta as mudanças desligadas. **Desfazer tudo** religa todos.

   O quadro **Isso também desfaz** não deve aparecer neste mod. Ele fica no alto da lista, em amarelo, e só surge quando desligar um grupo obriga a tirar mudanças de outro grupo que dependem dele. O programa já põe no mesmo grupo as mudanças que dependem umas das outras, e nenhum dos mods instalados hoje tem esse caso. O passo seguinte usa um mod feito para mostrar o quadro.

4. Gere o mod de teste do quadro: `sbmod lab dependency`. Ele sai em `out/testes-no-jogo/dependencia/`. Copie a pasta `SBModKit_Dependencia` para uma pasta do Windows **fora da pasta do jogo**, como fez com o programa, e abra o `SBModKit_Dependencia_P.utoc` com **Abrir arquivo…**. Não instale este mod: ele tira de uma tabela do jogo a última linha de uma cadeia de tutoriais de teste, `Test_Final`, e faz a penúltima, `Test_Middle`, parar de citá-la.

   O mod tem dois grupos: `Test_Middle` e `UITutorialTable: provável tabela velha`. Desligue `Test_Middle`. No alto da lista aparece o quadro **Isso também desfaz**, com `UITutorialTable / Test_Final: tira UITutorialTable/Test_Final, que volta a ser citada`, e o cartão do outro grupo diz `1 de 1 sai junto com o que foi desligado`. Desligado, `Test_Middle` volta a citar `Test_Final`, e por isso a linha não pode ficar de fora. Religue `Test_Middle`, e o quadro some.

5. Use **Abrir arquivo…** com um zip da pasta de downloads e veja se o mod aparece na lista.
6. Na tela **Arquivos em Comum**, use **Juntar estes mods** no cartão do RemoveSlowMotion com o DeadEnemy, marque **Ignorar** nas mudanças do DeadEnemy que citam shows que não existem, como no teste 3, e gere o pacote. Na confirmação, confira a lista do que sai e do que entra, escolha **Compactar em zip** e instale. Confira que os dois mods viraram zips nas pastas deles, em `~mods`.
7. Abra o jogo e repita a conferência do teste 3.
8. Feche o jogo e, na tela **Pacotes**, use **Desfazer…** na instalação. Confira se os dois mods voltaram para `~mods` e se os zips sumiram. A cópia do pacote é apagada de `~mods`, com a pasta dele, e o pacote continua em `Documentos\SBModKit`.

| Conferência                                                                           | Resultado |
| ------------------------------------------------------------------------------------- | --------- |
| A janela abriu, com o texto legível no tema do Windows                                | `sim`     |
| Os grupos do All-in-One aparecem e as chaves ligam e desligam                         | `sim`     |
| Desligar `Test_Middle` no mod de teste mostrou **Isso também desfaz**                 | `sim`     |
| Escolher arquivo e **Abrir a pasta** funcionaram                                      | `sim`     |
| O pacote gerado pela interface funcionou no jogo                                      | `sim`     |
| **Desfazer** devolveu os mods                                                         | `sim`     |
| **Compactar em zip** deixou só os zips, e **Desfazer** devolveu os arquivos como eram | `sim`     |

Observações: `Ressalva quanto aos passos 6 e 8: ao desfazer o mod do passo 6, ele cria na própria pasta ~mods um zip do mod dentro de uma pasta com o nome do mod. E se instalar novamente ele instala o mod dentro dessa pasta, e aí quando desfaz ele cria outro zip na mesma pasta, com (2) no final do nome.`

**Resultado:** a interface funcionou no Windows. O defeito estava no que o **Desfazer** fazia com o pacote.

Ao desfazer, o pacote saía de `~mods` pelo mesmo método com que a instalação tirou os mods. Com **Compactar em zip**, ele virava `00_DeadEnemy_RemoveSlowMotion_Merged_P.zip` dentro da pasta dele, em `~mods`, e a pasta ficava, porque não estava vazia. O jogo não lê zips, então nada mudava no jogo, mas `~mods` não voltava ao que era. A instalação seguinte entrava na mesma pasta, ao lado do zip, e o desfazer seguinte, com o nome ocupado, criava o `(2)`. Os dois zips que estão hoje na pasta são cópias idênticas do pacote, que continua na pasta de saída.

A primeira correção mandava o pacote para `~mods_disabled`. Você observou que desfazer não é desativar: o pacote veio do SBModKit, e não de um mod que você instalou, e continua na pasta de saída. Agora, ao desfazer, a cópia do pacote é apagada de `~mods`, e a pasta dele sai por ter ficado vazia. Os mods voltam de onde a instalação os deixou. A segunda correção ainda mandava para `~mods_disabled` a versão instalada quando ela era a única cópia, por exemplo depois de gerar o pacote de novo com o mesmo nome. Pela sua regra, `~mods_disabled` é exclusivamente para mods desativados: agora a confirmação avisa que essa versão se perde e oferece **Guardar uma cópia em…**, numa pasta que você escolhe. Os registros das instalações também saíram de lá e ficam em `%APPDATA%\SbModKit\instalacoes`. A confirmação oferece ainda **Apagar também o pacote de …**, para tirá-lo da pasta de saída. Reinstalar também não é desativar: numa reinstalação, a versão anterior do pacote é apagada de `~mods`, e a confirmação oferece mandá-la antes para uma pasta que você escolhe. Desfeita a reinstalação, ela volta dessa cópia; sem cópia, a confirmação avisa que ela não volta.

Para refazer os passos 6 e 8: copie de novo a pasta do programa, que já foi refeita em `out/SBModKit-win-x64`, por cima da que está no Windows. Instale e desfaça duas vezes, com **Compactar em zip**. Depois de cada **Desfazer**, a pasta do pacote não deve estar em `~mods`, nada dele deve aparecer em `~mods_disabled`, e o pacote deve continuar em `Documentos\SBModKit`. No segundo, marque **Apagar também o pacote de …**: o pacote deve sumir da tela **Pacotes** e de `Documentos\SBModKit`.

Resultado do desfazer, refeito: `Deletou o mod junto com a pasta, como esperado.`

Para conferir a reinstalação: na tela **Juntar Mods**, gere de novo o pacote do passo 6, com o mesmo nome, mas sem marcar **Ignorar** nas mudanças do DeadEnemy; esse merge não tem conflitos, e o **Ignorar** é o que muda o pacote. Instale por cima do que está instalado; não é preciso abrir o jogo. A confirmação deve avisar que a versão instalada hoje não existe em nenhum outro lugar e oferecer **Guardar uma cópia em…**; escolha uma pasta fora do jogo. Depois da instalação, a versão anterior deve estar nessa pasta, e nada dela em `~mods_disabled`. Desfaça a reinstalação: a versão anterior deve voltar para `~mods`, e a cópia continuar na pasta escolhida.

Resultado da reinstalação: `A reinstalação voltou a versão anterior para ~mods e a cópia continuou na pasta escolhida.`

Nesta rodada, o passo pedia uma escolha num conflito que esse merge não tem. O pacote reinstalado acabou sendo uma edição do mod de teste do passo 4, gerada na tela **Mods** com o nome do merge, e ela passou por cima do merge em `Documentos\SBModKit`, sem aviso. Da versão anterior, voltaram da cópia guardada o `.ucas`, o `.utoc` e o `manifest.json`, mas não o `.pak`, como explica o parágrafo seguinte. A pasta `SBModKit_Dependencia` não foi renomeada: a `SBModKit_Dependencia_edited_P` é outro pacote, gerado antes com o nome que a tela sugere. Agora, gerar um pacote com o nome de outro pede **Substituir o que está lá**.

Conferindo `~mods` depois, faltava o `.pak` do merge. O `.pak` que o SBModKit gera é igual em todo pacote, e o desfazer apagou o da versão nova sem devolver o da anterior, porque o achou já no lugar. Sem o `.pak`, o jogo não monta o resto do pacote, e, com o DeadEnemy e o RemoveSlowMotion em `~mods_disabled`, nenhum dos dois valia no jogo. O `.pak` voltou depois, da cópia guardada em `D:\Modding\Stellar Blade\Mods\Backup`, conferido pelo SHA-256. Numa reinstalação interrompida, o desfazer também perdia os arquivos da versão anterior que ela ainda não tinha escondido. Agora, o que a versão anterior tem igual à nova fica onde está, e o resto volta da cópia. Se falta a cópia de algum arquivo, nada dela volta, e o pacote sai do jogo, porque um pacote pela metade pode impedir o jogo de abrir.

Para refazer a reinstalação: com o merge instalado inteiro, com o `.pak`, copie de novo a pasta do programa, refeita em `out/SBModKit-win-x64`, por cima da que está no Windows, e repita o parágrafo da reinstalação, desde gerar o pacote de novo. Ele vai para a pasta de saída escolhida em **Mudar a pasta…**. Desfeita a reinstalação, a pasta do pacote em `~mods` deve ter os quatro arquivos: `.pak`, `.ucas`, `.utoc` e `manifest.json`.

Resultado da reinstalação, refeita: `A cópia nunca chegou na pasta escolhida.`

Nesta rodada, nenhuma das quatro reinstalações chegou a pedir a cópia, como mostram os registros. A pasta escolhida foi `D:\Games\Stellar Blade\SB\Content\Paks\Nova pasta`, criada 9 segundos antes de uma delas. Ela fica dentro da pasta do jogo, e o programa a recusa: o jogo carrega qualquer `.pak` que esteja em `Paks`, e a cópia valeria como mais um mod. O defeito estava no aviso, que aparecia apagado, atrás da janela, e dava para instalar sem perceber. Fechar a caixa de escolher a pasta também não dizia nada. Agora o motivo aparece na própria janela, e **Instalar** só funciona com a cópia pedida ou com **Instalar sem guardar** marcado.

Três outras coisas confundiam, e também foram corrigidas:

- Três das quatro reinstalações trocaram o pacote por outro igual. Gerar de novo com as mesmas escolhas só muda o `manifest.json`, que o jogo não lê. Agora a janela diz que, para o jogo, nada muda.
- Desfeita uma dessas, o pacote saía inteiro do jogo, porque não ficava cópia do `manifest.json` antigo. Agora ele continua no jogo.
- `Backup`, a pasta das cópias, tinha virado também a dos pacotes, e o merge gerado de novo passou por cima da cópia guardada de manhã. Agora o programa pergunta antes. O merge original continua em `D:\Modding\Stellar Blade\Mods\00_DeadEnemy_RemoveSlowMotion_Merged_P`.

Para refazer a reinstalação, do começo, copie de novo a pasta do programa, refeita em `out/SBModKit-win-x64`, por cima da que está no Windows. Duas pastas entram neste teste. Use uma diferente para cada, para ver bem o que vai para onde:

| Pasta       | O que vai para ela                             | Onde você a escolhe                                    |
| ----------- | ---------------------------------------------- | ------------------------------------------------------ |
| dos pacotes | cada pacote, quando você o gera                | na tela **Pacotes**, em **Mudar a pasta…**             |
| das cópias  | a versão que sai do jogo quando você reinstala | na janela de confirmação, em **Guardar uma cópia em…** |

1. Na tela **Pacotes**, use **Mudar a pasta…** e escolha uma pasta nova, só para os pacotes, como `D:\Modding\Stellar Blade\Mods\Pacotes`.
2. Na tela **Arquivos em Comum**, use **Juntar estes mods** no cartão do RemoveSlowMotion com o DeadEnemy. Marque **Ignorar** nas mudanças do DeadEnemy, deixe o nome que a tela sugere, `00_Merged_P`, gere o pacote e instale. Esta é a primeira versão.
3. A tela **Juntar Mods** continua com esse merge aberto. Desmarque **Ignorar** e gere o pacote de novo, com o mesmo nome. A janela deve avisar, em amarelo, que a versão instalada não existe em nenhum outro lugar. **Instalar** deve estar desligado.
4. Clique em **Guardar uma cópia em…** e escolha a pasta das cópias, `D:\Modding\Stellar Blade\Mods\Backup`. Se a caixa do Windows abrir em outro lugar, como na pasta do jogo, vá até ela. No lugar do quadro amarelo deve aparecer um azul, que diz onde a cópia vai ficar: em `Backup\00_Merged_P (2)`, porque já existe uma `00_Merged_P` ali. Se aparecer um recado vermelho, anote o que ele diz.
5. Clique em **Instalar**. O recado no alto da tela deve dizer onde a versão anterior ficou guardada. Confira se essa pasta tem os quatro arquivos: `.pak`, `.ucas`, `.utoc` e `manifest.json`.
6. Na tela **Pacotes**, use **Desfazer…** na instalação mais recente. A pasta `00_Merged_P`, em `~mods`, deve ter os quatro arquivos, agora os da primeira versão, e a cópia deve continuar em `Backup`.

Resultado da reinstalação, do começo: `Deu certo.`

A pasta dos pacotes agora pode ser escolhida. Na tela **Pacotes**, use **Mudar a pasta…** e escolha uma pasta fora da pasta do jogo: o texto do alto deve passar a mostrá-la, e um pacote gerado depois disso deve ir para lá. Escolher uma pasta dentro da pasta do jogo deve ser recusado.

Resultado de **Mudar a pasta…**: `Como esperado.`

## 6. Golpes com JSON malformado (All-in-One e Modified Execution Damage)

Os dois mods trazem as mesmas 4 células malformadas na `SkillResultTable`. Em todas, o autor quis acrescentar um efeito ao golpe, mas fechou a lista antes dele. No primeiro golpe do Reflexo Encadeado I, por exemplo, o jogo tem `[{"Alias":"SkillDamage_Eve"}]`, e os mods trazem:

```text
[{"Alias":"SkillDamage_Eve"}],[{"Alias":"P_Eve_SkillTree_JustParry_StaminaDamage", "CalculationValue":-10}]
```

A primeira lista dá o dano, como no jogo; o resto, que tiraria Equilíbrio do inimigo, fica fora dela. Só o jogo diz o que ele faz com isso.

| Golpe com a célula malformada                | Parte do dano que vem dela             | Equilíbrio que o resto tiraria         |
| -------------------------------------------- | -------------------------------------- | -------------------------------------- |
| Reflexo Encadeado I, o primeiro de 6 golpes  | 10%                                    | 10 pontos                              |
| Reflexo Encadeado II, o primeiro de 3 golpes | 33%                                    | 10 pontos, ou 2 no All-in-One          |
| Onda de Choque, a segunda de 2 ondas         | 50%                                    | nenhum: o jogo não tem o efeito citado |
| Tormenta, o último golpe                     | 80%, ou 20% com a Tempestade de Pulsos | nenhum: o jogo não tem o efeito citado |

Primeiro resultado: `Perdem vida, mas nenhum equilíbrio.`

Ele não responde à pergunta, por um erro deste roteiro, que mandava só segurar o ataque depois da Esquiva Perfeita. Isso aciona o **Reflexo I** ou o **Reflexo II**, que no jogo tiram vida, mas não Equilíbrio, e em que nenhum dos dois mods mexe: o resultado seria o mesmo sem eles. As células malformadas são as do **Reflexo Encadeado I** e **II**, que vêm em seguida, com o **Comando Especial**.

Para refazer, compare o Modified Execution Damage como está com um pacote em que as quatro listas foram fechadas no lugar certo. Assim dá para saber também se juntar as partes funciona. Use o treinamento de habilidades: a energia é infinita, a EVE não sofre dano, e o inimigo é um Droide de Batalha com 5 pontos de Equilíbrio, que aparecem abaixo da vida e do escudo.

1. Gere o pacote, se ele ainda não estiver em `out/Modified Execution Damage_edited_P/`: `sbmod edit "Modified Execution Damage"`. No teste, as quatro listas foram digitadas com `--set`; hoje o programa as conserta sozinho, e o pacote sai igual.
2. Abra o jogo com o Modified Execution Damage instalado, e sem o All-in-One. Num Acampamento, abra o menu de Habilidades, escolha o **Reflexo Encadeado I** e comece o treinamento.
3. Faça uma Esquiva Perfeita, segure o Ataque Rápido até sair o Reflexo I e, logo em seguida, use o Comando Especial. Conte os pontos de Equilíbrio que o Droide perde nessa sequência de golpes; se perder todos, ele fica Zonzo.
4. Faça o mesmo com o **Reflexo Encadeado II**, segurando o ataque forte em vez do fraco.
5. Treine a **Onda de Choque**: use-a uma vez, com o Droide de vida e escudo cheios, e veja que parte da barra de vida sai. Se você já tem a Onda Infinita, que fica no lugar dela, use a **Tormenta**.
6. Feche o jogo, ponha o pacote no lugar do mod com `sbmod install "Modified Execution Damage_edited_P"` e repita os três treinos. Se o Droide morrer com uma só Onda de Choque nas duas vezes, compare num inimigo mais resistente.
7. Feche o jogo e desfaça com `sbmod rollback "Modified Execution Damage_edited_P"`.

| O que anotar                               | Com o mod como está                                       | Com o pacote consertado                          |
| ------------------------------------------ | --------------------------------------------------------- | ------------------------------------------------ |
| Equilíbrio perdido no Reflexo Encadeado I  | `nenhum`                                                  | `total`                                          |
| Equilíbrio perdido no Reflexo Encadeado II | `nenhum`                                                  | `total`                                          |
| Parte da vida que uma Onda de Choque tira  | `mais da metade do escudo ao todo e uma coluna por corte` | `todo o escudo ao todo e duas colunas por corte` |

| Com o mod como está, comparado com o pacote                  | Quer dizer                                                                              |
| ------------------------------------------------------------ | --------------------------------------------------------------------------------------- |
| o Equilíbrio cai igual, e a Onda de Choque tira a mesma vida | o jogo junta as partes: os golpes funcionam como o autor quis, e não há o que consertar |
| o Equilíbrio não cai, e a Onda de Choque tira a mesma vida   | o jogo lê só a primeira lista: o efeito acrescentado nunca funcionou, mas nada quebra   |
| o Equilíbrio não cai, e a Onda de Choque tira só metade      | o jogo descarta a célula: o mod deixa esses golpes sem dano                             |

Se o Equilíbrio não cair nem com o pacote, juntar as partes não traz o efeito.

**Resultado:** o jogo descarta a célula malformada inteira, e fechar a lista no lugar certo conserta o golpe. Foram duas sessões de jogo com cada versão.

- **Equilíbrio:** com o mod como está, nenhum ponto cai; com o pacote, caem todos. Juntar as partes funciona, e o efeito que o autor quis passa a valer.
- **Dano:** a primeira onda da Onda de Choque é igual nas duas versões, então a diferença vem da segunda, que é a da célula malformada. Com o pacote, cada onda tira duas das quatro colunas do escudo. Com o mod como está, as duas juntas tiram pouco mais que isso: só a primeira causa dano. Elas saem com 0,2 s de diferença, e por isso parece que cada uma tira uma coluna.

Então o All-in-One e o Modified Execution Damage deixam os quatro golpes mais fracos que no jogo original: cada um perde a parte do dano que está na primeira tabela deste teste. Por essa conta, o pior caso é o da Tormenta sem a Tempestade de Pulsos, que perde 80%.

Com esse resultado, o SBModKit passou a consertar essas células sozinho, na edição e no merge. O pacote que ele gera para o Modified Execution Damage é idêntico, byte a byte, ao deste teste, então não é preciso repeti-lo. O pacote pode ficar no lugar do mod.

Neste teste você notou também que instalar o pacote deixava a pasta do mod original vazia em `~mods`. O programa só tirava as pastas que ele mesmo tinha criado. Agora a pasta que um mod deixa vazia sai junto, e o `rollback` a cria de novo.

## 7. Mortes que o DeadEnemy aponta para shows que não existem

Para tirar a câmera lenta, o DeadEnemy acrescenta `NoTimeScale` ao nome do show de morte de cada inimigo. O jogo só tem essa versão para 10 dos 38 shows de morte, então 291 das 1156 mudanças do mod citam um show que não existe:

| Show citado                                      | Mudanças | O que aconteceu                                                  |
| ------------------------------------------------ | -------- | ---------------------------------------------------------------- |
| `…NoTimeScaleNoTimeScale`                        | 39       | o jogo já usava a versão `NoTimeScale`, e o mod repetiu o sufixo |
| `Dead_Monster_EffectType_ZoneEffectNoTimeScale`  | 89       | o show só existe sem o sufixo                                    |
| `Dead_Monster_SkillType_Range1_NikkeNoTimeScale` | 80       | o show só existe sem o sufixo                                    |
| `Dead_Monster_SkillType_Laser1NoTimeScale`       | 69       | o show só existe sem o sufixo                                    |
| `Dead_Monster_SkillType_DeathKeepNoTimeScale`    | 13       | o show só existe sem o sufixo                                    |
| `Dead_Monster_StandCommonNoRagdollNoTimeScale`   | 1        | o show só existe sem o sufixo                                    |

As 39 de sufixo repetido atingem o Kokeshi (`M_DollHead`, 14), o Observador da praia (13), o Espinhudo da praia (11) e o Grilo Vomitador (1). O Kokeshi é o mais afetado: tem 16 citações quebradas, inclusive na morte comum.

O SBModKit aponta essas mudanças num grupo próprio do DeadEnemy, e o merge pode deixá-las de fora; os pacotes dos testes 3 e 4 já fazem isso. Falta saber o que o jogo faz com elas. Há um indício de que ele tolera a falta: o próprio jogo cita um show que não existe numa das mortes do Kokeshi.

1. Gere o pacote, se ele ainda não estiver em `out/ZZ_ShowsInexistentes_P/`. Ele junta o RemoveSlowMotion e o DeadEnemy como vêm, com as 291:
   `sbmod merge RemoveSlowMotion DeadEnemy --out ZZ_ShowsInexistentes_P`
2. Se o pacote do teste 3 ou do 4 estiver instalado, desfaça-o antes. Instale: `sbmod install ZZ_ShowsInexistentes_P`
3. Mate alguns Kokeshis e Grilos Vomitadores, que explodem ao morrer, e, se encontrar, um Observador ou um Espinhudo da praia. Confira a animação, a explosão e o som da morte, e se o jogo trava ou fecha.
4. Desfaça com o `sbmod rollback` que a instalação mostrou, instale o pacote do teste 3 e repita. Nele, essas mortes usam o show do jogo.

| Inimigo                          | Com as 291 (este pacote) | Sem elas (pacote do teste 3) |
| -------------------------------- | ------------------------ | ---------------------------- |
| Kokeshi                          | `normal`                 | `normal`                     |
| Grilo Vomitador                  | `normal`                 | `normal`                     |
| Observador ou Espinhudo da praia | `normal`                 | `normal`                     |

**Resultado:** o jogo aceita a falta do show. Os inimigos morrem normalmente, e ele não travou nem fechou. Foram quatro sessões de jogo com as 291, uma delas de mais de uma hora, e uma sem elas.

- **Kokeshi:** é quem responde à pergunta. Com as 291, qualquer morte dele cita um show que não existe, seja pela espada, pela arma de fogo ou por explosão.
- **Grilo Vomitador:** quando é a EVE que o mata, só usa uma dessas células se explodir ao morrer, e a tabela dá a isso 50% de chance.
- **Observador e Espinhudo:** esta linha não conta, por um erro deste roteiro. As variantes da praia só aparecem na Descida Estelar, o começo do jogo, que não tem acampamento para onde viajar, e o roteiro não dizia isso. Pelos registros das sessões, os que morreram foram os comuns, no Grande Deserto e nas Terras Áridas, e as mortes deles pela espada e pela arma de fogo são iguais nos dois pacotes. Não é preciso refazer: o caso das variantes é o mesmo do Kokeshi.

No lugar do show que falta, o jogo deve usar o show padrão que cada inimigo tem na mesma linha da tabela, na coluna `DefaultDeadShowArray`. É o show que derruba o corpo e toca o som e o efeito da morte, então algum tocou. Nenhum dos dois mods mexe nessa coluna, e o próprio jogo parece contar com ela onde deixa as outras vazias, como na morte do Grilo Vomitador no ar.

As tabelas dizem também o que aciona as três colunas que mais aparecem entre as 291, o que este roteiro dava como desconhecido. Fora do conteúdo do NIKKE, nenhuma delas depende de um golpe da EVE:

| Coluna  | Das 291 | O que aciona                                          | Câmera lenta no show do jogo             |
| ------- | ------- | ----------------------------------------------------- | ---------------------------------------- |
| Custom7 | 89      | zonas de fogo do cenário                              | 0,3 s a 60% da velocidade                |
| Custom8 | 80      | o conteúdo do NIKKE e a armadilha de areia do deserto | nenhuma                                  |
| Custom1 | 71      | lasers do cenário                                     | 0,25 s a 15% da velocidade, em 69 das 71 |

O melhor continua sendo deixar as 291 de fora, como fazem os pacotes dos testes 3 e 4. Só 159 delas trocam um show que tem câmera lenta no jogo, sempre breve, e 158 dessas são mortes por fogo ou laser do cenário. Nas outras 132, não havia câmera lenta para tirar. E, se o jogo usa mesmo o show padrão, as 291 pouco ajudam: ele também tem câmera lenta em 136 dos 159 casos, e em 65 dos outros 132 o mod acaba pondo câmera lenta onde não havia.

O pacote do teste 3, o último instalado, pode continuar no jogo: com ele valem os dois mods, sem as 291.

## 8. Qual cópia o jogo lê: a do .ucas ou a do .pak (F0)

Os mods do Smooth Combat trazem cada arquivo duas vezes: uma no container (`.ucas`) e outra, em formato antigo, no `.pak`. O SBModKit lê só a do `.ucas`, supondo que é a que o jogo usa. Este teste confere essa suposição. Com os seus mods, ela só pesa num caso: no BetaBurst, as duas cópias do show da sequência de estocadas aprimorada são diferentes (veja o teste 4).

O pak do teste traz a tabela de dicas da tela de carregamento duas vezes, uma em cada lugar, e cada cópia troca todas as dicas por uma só, diferente. Nenhum mod instalado mexe nessa tabela, e nada da jogabilidade muda. Não faça este teste junto com o 1: os dois mexem nas dicas, e só um deles apareceria.

1. Gere o pak: `sbmod lab copies`. Ele sai em `out/testes-no-jogo/copias/`.
2. Copie a pasta `SBModKit_Copias` para `D:\Games\Stellar Blade\SB\Content\Paks\~mods\`.
3. Abra o jogo, carregue um save e leia a dica na tela de carregamento. Use uma viagem rápida para ver a tela de novo.

| A dica fala de…        | Texto                                                                           | Quer dizer                                                                                       |
| ---------------------- | ------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------ |
| **Modo de Fotografia** | Encontre suas melhores fotos e edite-as como você quiser no Modo de Fotografia. | o jogo lê a cópia do `.ucas`, como o SBModKit supõe                                              |
| **Clyde**              | Se você perdeu itens no Elevador Orbital, fale com o Clyde.                     | o jogo lê a cópia do `.pak`: nos mods que trazem as duas, o SBModKit está olhando a cópia errada |
| Dicas variadas         | as de sempre                                                                    | o jogo não carregou o pak                                                                        |

Se aparecerem as dicas de sempre e o teste 1 tiver funcionado, o problema está no `.pak` com arquivos dentro, já que no teste 1 ele vai vazio. Vale anotar: os pacotes gerados pelo SBModKit também levam arquivos no `.pak` quando um mod traz algum que não é asset.

4. Feche o jogo e apague a pasta `SBModKit_Copias` de `~mods`.

Resultado: `Modo de Fotografia`

## 9. A tela Downloads no Windows (F9)

A tela foi testada sem janela, no Linux, com a sua pasta de downloads, que só é lida. Falta ver a janela de verdade.

1. Copie de novo a pasta do programa, refeita em `out/SBModKit-win-x64`, por cima da que está no Windows, e abra `SbModKit.exe`.
2. Abra a tela **Downloads**. Na primeira vez, a leitura leva cerca de meio minuto, com a contagem na janela. No alto da lista aparece quantos arquivos há na pasta; em 2026-12-19, eram 132.
3. Busque `DeadEnemy`. Deve sobrar o Smooth Combat - No Slow Motion, que traz sete mods. Com todos eles em `~mods`, a marca dele é `todos instalados`.
4. Limpe a busca, escolha o Eve-All-in-One-Mod e use **Ver o que muda**. Ele abre na tela **Mods** com os mesmos 20 grupos do teste 5, sem ter sido instalado.
5. Volte à tela **Downloads**. Ela deve aparecer na hora, no mesmo arquivo. Faça o passo 4 com um 7z ou um rar.
6. Feche o programa e abra-o de novo: agora a lista deve aparecer em poucos segundos.
7. Veja no Explorador se a pasta de downloads continua com os mesmos arquivos, e nenhum a mais.

| Conferência                                                                        | Resultado |
| ---------------------------------------------------------------------------------- | --------- |
| A lista mostra todos os arquivos da pasta                                          | `sim`     |
| **Ver o que muda** abriu um mod de dentro de um zip e um de dentro de um 7z ou rar | `sim`     |
| Na segunda vez, a lista apareceu em poucos segundos                                | `sim`     |
| **Mudar a pasta…** e **Abrir a pasta** funcionaram                                 | `sim`     |
| A pasta de downloads não mudou                                                     | `sim`     |

**Resultado:** a tela funcionou no Windows. A pasta foi lida inteira e continuou igual, os mods abriram de dentro do zip e do 7z ou rar sem serem instalados, e da segunda vez a lista veio do cache.

## 10. Trocar de perfil (F9)

A troca foi testada com uma cópia da sua instalação, e todos os arquivos voltaram iguais. Falta ver no jogo que o conjunto do perfil é mesmo o que vale. O teste usa dois sinais que mudam em sentidos opostos, para um servir de comparação ao outro:

- o **Fast-Intro**, que troca a tela dos logotipos da abertura, está ligado nos seus mods e fica fora do perfil de teste;
- o **SBModKit_Copias**, do teste 8, que troca todas as dicas da tela de carregamento por uma só, entra só no perfil de teste.

O perfil de teste também deixa de fora a pasta `Smooth Combat - No Slow Motion`, com 6 mods ligados, para a troca mover mais coisas. Enquanto ele valer, os golpes voltam a ter câmera lenta.

**Montar os dois perfis**, com o jogo fechado:

1. Copie de novo a pasta do programa, refeita em `out/SBModKit-win-x64`, por cima da que está no Windows, e abra `SbModKit.exe`.
2. Na tela **Perfis**, guarde o conjunto de agora com o nome `Meus mods`. Em 2026-12-20, eram 121 mods ligados.
3. No Explorador, crie uma pasta fora do jogo, como `D:\Perfil de teste`. Recorte de `~mods` para ela as pastas `Fast-Intro` e `Smooth Combat - No Slow Motion`.
4. Copie para `~mods` a pasta `SBModKit_Copias`, de `out/testes-no-jogo/copias/`.
5. De volta à tela **Perfis**, use o botão de recarregar. Devem aparecer 115 mods ligados e, em `Meus mods`, o aviso de que faltam 7. Guarde o conjunto com o nome `Teste`.
6. No Explorador, devolva as duas pastas para `~mods` e apague `D:\Perfil de teste`, já vazia. Recarregue: devem aparecer 122 mods ligados, e trocar para `Meus mods` deve tirar só 1.

**Trocar e olhar no jogo:**

7. Troque para `Meus mods`, abra o jogo, veja a abertura, carregue um save e leia a dica na tela de carregamento. Feche o jogo.
8. Troque para `Teste`. A confirmação deve dizer que 1 mod passa a valer e 7 deixam de valer. Abra o jogo e olhe as mesmas duas coisas. Feche o jogo.
9. Troque de volta para `Meus mods` e olhe pela última vez.

| Perfil                | Logotipos da abertura | Dica da tela de carregamento           | Resultado |
| --------------------- | --------------------- | -------------------------------------- | --------- |
| `Meus mods`           | pulados               | as de sempre, variadas                 | sim       |
| `Teste`               | aparecem              | sempre a mesma, **Modo de Fotografia** | sim       |
| `Meus mods`, de volta | pulados               | as de sempre, variadas                 | sim       |

Se os logotipos forem iguais nos dois perfis, esse sinal não serve, e vale só o da dica: anote mesmo assim.

| Conferência                                                                                   | Resultado |
| --------------------------------------------------------------------------------------------- | --------- |
| Os números de mods dos passos 2, 5, 6 e 8 bateram                                             | sim       |
| Depois do passo 9, `Meus mods` aparece **Em uso**, sem mods faltando                          | sim       |
| **Desfazer…**, na última troca, volta para o `Teste`, e trocar de novo volta para `Meus mods` | sim       |

**Depois do teste:** o `SBModKit_Copias` fica em `~mods_disabled`. Apague a pasta dele de lá e, se quiser, o perfil `Teste`, na tela **Perfis**.

**Resultado:** o conjunto do perfil é o que vale no jogo. Os dois sinais mudaram juntos, em sentidos opostos, e as três conferências bateram. Depois das trocas e dos dois **Desfazer…**, `~mods` tinha todos os arquivos dos 121 mods de `Meus mods`, nos mesmos lugares, e nenhum mod a mais.

## 11. Qual mod vale nos casos que o teste 1 não cobriu (F9)

O teste 1 mostrou que vale o mod que vem primeiro em ordem alfabética, mas só com letras e algarismos, em mods de `~mods` com `_P`. Nos outros casos, o programa diz que não dá para saber. Este teste mede 22 deles de uma vez: nomes que diferem num `_`, num acento ou num símbolo, uma pasta cujo nome é o começo do de outra, números antes do `_P`, paks sem `_P` ou sem container, `LogicMods` contra `~mods` e arquivos soltos no `.pak`.

Cada caso tem dois paks que trazem o mesmo arquivo, com um número diferente em cada um. Os arquivos são novos e nada no jogo os usa. Um script do UE4SS, que você já tem instalado, os carrega e anota qual pak venceu. Não é preciso carregar um save.

1. Gere os arquivos: `sbmod lab order`. Eles saem em `out/testes-no-jogo/ordem`.
2. Com o jogo fechado, copie a pasta `SB` que está lá para `D:\Games\Stellar Blade`, juntando com a que já existe. O Windows não deve pedir para substituir nada; se pedir, cancele. Entram três pastas novas:
   - `SB\Content\Paks\~mods\SBModKit_Ordem`
   - `SB\Content\Paks\LogicMods\SBModKit_Ordem`
   - `SB\Binaries\Win64\ue4ss\Mods\SBModKitOrdem`
3. Abra o jogo, vá até o menu inicial e espere uns 30 segundos.
4. No menu, leia a opção que normalmente é **Carregar Jogo** e anote abaixo. Não escolha nada. Feche o jogo.
5. Abra `SB\Binaries\Win64\ue4ss\Mods\SBModKitOrdem\resultado.txt`. Na primeira linha deve estar `21 de 21 casos com resposta`, ou 20, se o caso 21 ficar sem.

| No menu inicial aparece | Quer dizer                                                         |
| ----------------------- | ------------------------------------------------------------------ |
| **PRIMEIRO PAK!**       | nos arquivos soltos do `.pak`, vale o primeiro em ordem alfabética |
| **ULTIMO PAK!!!**       | nos arquivos soltos do `.pak`, vale o último                       |
| Carregar Jogo           | o jogo não leu os textos desses paks                               |

Texto do menu: `ULTIMO PAK!!!`

| Conferência                                                                   | Resultado |
| ----------------------------------------------------------------------------- | --------- |
| O caso 01, que repete o teste 1, deu `vale a primeira pasta, como no teste 1` | `sim`     |
| Quantos casos tiveram resposta                                                | `20`      |

Se o caso 01 der o contrário, os outros não valem. Se o `resultado.txt` não existir, o script não rodou: anote isso, e o `UE4SS.log`, na pasta `ue4ss`, diz por quê.

**Depois do teste:** com o jogo fechado, guarde o `resultado.txt` fora da pasta do jogo e apague as três pastas do passo 2. Enquanto elas estiverem lá, não guarde um perfil: ele incluiria os paks do teste.

**Resultado:** todos os casos foram respondidos numa abertura do jogo, em 2026-12-20. O único sem arquivo carregado foi o 21, e isso é a resposta dele: o jogo não lê um asset que só existe num pak sem container.

| Caso        | O que vale no jogo                                                                                            |
| ----------- | ------------------------------------------------------------------------------------------------------------- |
| 01          | a primeira pasta, como no teste 1                                                                             |
| 02          | o `_` vem antes das letras: entre `MR09G_P` e `MR09GR_P`, vale o `MR09G_P`                                    |
| 03          | não há diferença entre maiúsculas e minúsculas                                                                |
| 04          | o caminho é comparado inteiro: `Sol - Extra` vem antes de `Sol`                                               |
| 05 e 06     | as letras acentuadas vêm depois de todas as outras, e diferenciam maiúsculas                                  |
| 07 e 09     | um número antes do `_P` passa na frente, e vale o maior                                                       |
| 08, 10 e 11 | o 0 não conta; com o mesmo número, vale a ordem alfabética; 1.3 conta                                         |
| 12, 13 e 14 | o `_P` passa na frente dos nomes sem ele, também em minúscula; sem ele nos dois, vale a ordem alfabética      |
| 15 e 16     | `LogicMods` vem antes de `~mods` se os dois têm `_P`; sem `_P`, perde                                         |
| 17, 18 e 19 | um pak solto segue a mesma ordem das pastas; 10 vem antes de 2; os símbolos como `#` vêm antes dos algarismos |
| 20 e 21     | um asset fora de container perde para o de container e, sozinho, nem é lido                                   |
| 22          | nos arquivos soltos no `.pak`, vale o último                                                                  |

A regra completa está em [F0_FERRAMENTAS.md](tasks/F0_FERRAMENTAS.md).

## 12. Ligar e desligar mods pela tela (F9)

Numa cópia da sua instalação, os mods desligados e religados voltaram iguais. Falta ver duas coisas no jogo: que o botão liga e desliga mesmo, e o que acontece com um traje quando o mod de que ele depende é desligado. Hoje o programa só diz que ele "pode aparecer com defeito".

São dois sinais, cada um de um mod:

- o **Fast-Intro_P**, que pula a tela dos logotipos da abertura, como no teste 10;
- o **AA_SBPR_MANDATORY_P**, que tem a pele usada por 58 trajes dos seus mods. O traje a olhar é o **Traje de Pele**: nos seus mods, ele é do `SkinSuit_P`, que usa essa pele, e nenhum outro mod o disputa. Se ele não estiver no seu inventário, use o **Traje de Proteção para Mergulho Planetário (7º)**, que está no mesmo caso. A comparação é a **Engenheira da Orca** ou o **Jeans do Dia a Dia**, trajes do próprio jogo em que nenhum dos seus mods mexe.

**Antes**, com o jogo fechado:

1. Copie de novo a pasta do programa, refeita em `out/SBModKit-win-x64`, por cima da que está no Windows, e abra `SbModKit.exe`.
2. Na tela **Perfis**, troque para `Meus mods`.
3. Abra o jogo, veja a abertura, carregue um save num acampamento e vista o **Traje de Pele**. Ele desativa o escudo, então não saia para lutar. Tire uma foto da tela, vista o traje de comparação, olhe e feche o jogo.

**Desligar os dois:**

4. Na tela **Mods**, escolha `Fast-Intro_P` e use **Desligar…**. A confirmação não deve ter nenhum aviso. Confirme.
5. Escolha `AA_SBPR_MANDATORY_P` e use **Desligar…**. O aviso deve falar em 58 mods. Confirme.
6. Abra o jogo, veja a abertura e vista o **Traje de Pele** no mesmo lugar, e depois o de comparação. Se o jogo travar, anote em que momento. Feche o jogo.

**Ligar de novo:**

7. Na tela **Mods**, use o filtro **Desligados**, escolha cada um dos dois e use **Ligar…**. A confirmação não deve ter nenhum aviso.
8. Na tela **Perfis**, `Meus mods` deve aparecer **Em uso**, sem diferenças.
9. Abra o jogo e olhe as mesmas duas coisas pela última vez.

| Momento                          | Logotipos da abertura, esperado | Logotipos, visto | Como a EVE aparece com o Traje de Pele |
| -------------------------------- | ------------------------------- | ---------------- | -------------------------------------- |
| Antes (passo 3)                  | pulados                         | nenhum           | normal                                 |
| Com os dois desligados (passo 6) | aparecem                        | todos            | skin bugada (pele cinza)               |
| Com os dois religados (passo 9)  | pulados                         | nenhum           | normal                                 |

O teste do traje só vale se a primeira e a última linha forem iguais. Se a do meio também for, desligar aquele mod não faz falta para este traje: anote mesmo assim, porque o aviso precisa mudar.

| Conferência                                                               | Resultado                          |
| ------------------------------------------------------------------------- | ---------------------------------- |
| O aviso do passo 5 falou em 58 mods, e os dos passos 4 e 7 não apareceram | sim                                |
| No passo 8, `Meus mods` estava **Em uso**, sem diferenças                 | sim                                |
| O traje de comparação apareceu normal no passo 6                          | apareceu normal em todos os passos |

**Resultado:** o botão liga e desliga de verdade, e o aviso diz o que acontece. Sem o `AA_SBPR_MANDATORY_P`, o Traje de Pele aparece com a pele cinza; com ele de volta, fica normal, e o traje de comparação ficou normal o tempo todo. Os logotipos apareceram só com o `Fast-Intro_P` desligado. No fim, o programa confirmou, pela pasta de mods, que os 121 mods ligados são exatamente os de `Meus mods`. Feito em 2026-12-20.

## 13. Trajes editados e juntados (F9)

Os mods de traje que citam arquivos de outro mod, ou uma física que o autor não incluiu, agora podem ser editados e juntados. Os pacotes foram gerados e conferidos sem o jogo. Falta ver no jogo que um traje editado aparece como pedido. O teste usa dois pacotes, um para cada caminho novo:

- **A edição** do `HighHeelsForPlanetDivingSuit3rdSeriesWithoutTail_p`, sem a malha do **Traje de Mergulho Planetário (3º)** e com a do **Protótipo do Traje de Mergulho Planetário**. A malha do Protótipo cita uma física que não está no mod. O programa descobre o nome dela.
- **O merge** do `CakeUnveiledAlice_P`, que muda o **Traje Resfriador**, com o `SkinSuit_P`, que muda o **Traje de Pele**. Os dois usam a pele de outro mod: o primeiro, a do `BcaseHorsenSkin_P`, e o segundo, a do `AA_SBPR_MANDATORY_P`. O programa lê os dois mods como vizinhos.

Nenhum outro mod ligado traz os mesmos arquivos que esses pacotes. Os quatro trajes estão no seu save de 2026-12-21. Pelo nome do mod, a diferença do 3º deve estar nos calçados: o mod põe salto alto.

**Antes**, com o jogo fechado:

1. Gere os pacotes, se eles ainda não estiverem em `out/`:
   - `sbmod edit HighHeelsForPlanetDivingSuit3rdSeriesWithoutTail_p --off f67e8aee21`
   - `sbmod merge CakeUnveiledAlice_P SkinSuit_P`

   O código `f67e8aee21` é o do arquivo `CH_P_EVE_14`, a malha do 3º. A edição deve dizer `1 de 4 mudanças` desligada. O merge deve avisar que o pacote usa arquivos do `BcaseHorsenSkin_P` e do `AA_SBPR_MANDATORY_P`.
2. Em `sbmod scan --all`, confira que cinco mods aparecem sem a marca `desligado`: os três dos pacotes, `HighHeelsForPlanetDivingSuit3rdSeriesWithoutTail_p`, `CakeUnveiledAlice_P` e `SkinSuit_P`, e os dois vizinhos, `BcaseHorsenSkin_P` e `AA_SBPR_MANDATORY_P`. Em 2026-12-22, no perfil `Antes dos testes 2026-12-22`, os cinco estavam ligados.
3. Abra o jogo, carregue um save num acampamento e vista os quatro trajes, um de cada vez, com uma foto da tela de cada. O Traje de Pele desativa o escudo, então não saia para lutar. Feche o jogo.

**Com os pacotes:**

4. Instale a edição: `sbmod install HighHeelsForPlanetDivingSuit3rdSeriesWithoutTail_edited_P`. O plano deve tirar só o mod original, sem nenhum aviso.
5. Instale o merge: `sbmod install 00_Merged_P`. O plano deve tirar o `CakeUnveiledAlice_P` e o `SkinSuit_P`, sem aviso de vizinho desligado.
6. Abra o jogo e vista os quatro trajes no mesmo lugar, comparando com as fotos do passo 3. Se o jogo travar, anote em que momento. Feche o jogo.

**Desfazer:**

7. `sbmod rollback 00_Merged_P` e `sbmod rollback HighHeelsForPlanetDivingSuit3rdSeriesWithoutTail_edited_P`. Os três mods originais devem voltar para o lugar deles em `~mods`.
8. Abra o jogo e vista os quatro trajes pela última vez.

| Traje                                     | Com os pacotes (passo 6), esperado              | Com os pacotes, visto | Depois de desfazer (passo 8), esperado |
| ----------------------------------------- | ----------------------------------------------- | --------------------- | -------------------------------------- |
| Traje de Mergulho Planetário (3º)         | **mudou**: como no jogo sem mods, sem salto     | mudou, sem salto      | como no passo 3                        |
| Protótipo do Traje de Mergulho Planetário | como no passo 3                                 | como no passo 3       | como no passo 3                        |
| Traje Resfriador                          | como no passo 3                                 | como no passo 3       | como no passo 3                        |
| Traje de Pele                             | como no passo 3, sem a pele cinza do teste 12   | como no passo 3       | como no passo 3                        |

Nos passos 4 a 6, os mods originais estão em `~mods_disabled`. Se o Protótipo, o Traje Resfriador e o Traje de Pele continuarem como no passo 3, são os pacotes que fazem isso; sem eles, os três apareceriam como no jogo sem mods. A pele cinza no Traje de Pele seria o sinal de que o merge perdeu a pele do vizinho, como no teste 12 com o `AA_SBPR_MANDATORY_P` desligado.

| Conferência                                                                                | Resultado |
| ------------------------------------------------------------------------------------------ | --------- |
| A edição disse `1 de 4 mudanças`, e o merge avisou dos dois vizinhos no passo 1            | sim       |
| As instalações dos passos 4 e 5 não tiveram nenhum aviso                                   | sim       |
| Depois do passo 7, os três mods originais estavam de volta e `00_Merged_P` saiu de `~mods` | sim       |

Se o 3º não mudar no passo 6, a edição não chegou ao jogo. Se os quatro trajes aparecerem como no jogo sem mods, os pacotes não foram carregados. Anote nos dois casos.

**Resultado:** no jogo, um traje editado aparece como pedido, e um merge de trajes que usam a pele de outro mod aparece igual aos originais. Com os pacotes no lugar dos mods, o 3º voltou a ser como no jogo, sem salto, e os outros três trajes ficaram como antes, sem a pele cinza. Depois de desfazer, os quatro voltaram a ser como no passo 3, e `~mods` ficou com os três mods originais. Feito em 2026-12-22.

## 14. O merge sem câmera lenta instalado de vez (F5)

O `00_SemCameraLenta_P` junta o RemoveSlowMotion e o DeadEnemy na `CharacterDeadTable`, como o pacote do teste 3, e ficou instalado no perfil `Custom Mods`. São as mesmas 866 mudanças, mas o pacote foi gerado de novo em 2026-12-22, com o programa de hoje. Este teste confere que ele tira a câmera lenta das mortes pela espada e compara com o perfil sem ele, em que a câmera lenta tem de aparecer.

**De onde vem a câmera lenta.** O golpe que mata escolhe o tipo de morte, e a linha do inimigo na `CharacterDeadTable` diz que show toca para esse tipo:

| Morte                              | Tipo, pela `SkillTable` | Show do jogo                       | Câmera lenta no jogo           |
| ---------------------------------- | ----------------------- | ---------------------------------- | ------------------------------ |
| Espreitador, só Ataque Rápido      | `Step1`                 | `Dead_Monster_SkillType_Step1`     | 25% da velocidade, por 0,25 s  |
| Espreitador, só Ataque Pesado      | `Step2`                 | `Dead_Monster_SkillType_Step2`     | 20% da velocidade, por 0,35 s  |
| Espreitador, tiro                  | `Custom6`               | `Dead_Monster_SkillType_Range1`    | 30% da velocidade, por 0,3 s   |
| Rastejador, por golpe de espada    | `Step1` ou `Step2`      | `Dead_Monster_AnimalRank`          | 50% da velocidade, por 0,3 s   |

O DeadEnemy troca esses shows pelas versões `NoTimeScale` do próprio jogo, que não têm câmera lenta. O RemoveSlowMotion troca só o do tiro. Sem o pacote, vale a tabela do RemoveSlowMotion inteira, e por isso as mortes pela espada mantêm a câmera lenta (veja o teste 1).

**Os inimigos** são do Grande Deserto, onde foi a sua última sessão. Antes, este roteiro mandava matar o Grilo Mutilador, mas ele não aparece no Grande Deserto: pela `EventSpawnTable`, só em Eidos 7, Eidos 9 e na Matriz 11. No lugar dele entra o Espreitador, que tem as mesmas mortes, mudadas do mesmo jeito pelos dois mods e pelo pacote.

- **Espreitador** (`M_LurkerA`, e também `M_LurkerB`, que o Códex conta como Espreitador; as duas linhas mudam igual): Naytiba sem cabeça, de tentáculos. A maioria fica enterrada na areia e sai para atacar quando você chega perto.
- **Rastejador** (`M_Antlion`): pequeno, de cauda afiada, anda em bando. Não confunda com o **Rastejador Mutante** (`M_AntlionC`), vermelho com manchas fluorescentes, uma vez e meia maior e com quase cinco vezes a vida (15 660 contra 3 200). A morte do Mutante usa os shows do Espreitador, não os do Rastejador. Se matar um pela espada, anote à parte. Os Rastejadores que se autodestroem, de que o Códex fala, são outra variante (`M_AntlionB`), que não aparece no Grande Deserto.

Os dois aparecem por todo o centro do Grande Deserto, a zona dos acampamentos Oásis, Grande Deserto Central e Ponto do Acidente. Lá, a `EventSpawnTable` põe 32 Espreitadores e 45 Rastejadores comuns.

**Como matar.** Na sequência de golpes, use um ataque só, desde o primeiro golpe, e repita a sequência até o inimigo morrer. Todos os golpes da sequência de Ataque Rápido (`LightAttack1` a `4`) dão `Step1`, e todos os da de Ataque Pesado (`StrongAttack1`, `2` e `5`) dão `Step2`. Misturar os dois troca o golpe: Ataque Rápido seguido de Ataque Pesado é um golpe de finalização (`FinishAttack`), que dá `Step2`. Uma execução, um contra-ataque, uma habilidade Beta ou Burst e a investida têm outros golpes e outros shows. A investida, em especial, tem câmera lenta no próprio golpe (veja o teste 3). Todos os tiros, de qualquer arma de fogo, dão `Custom6`.

**Sem o pacote**, com o jogo fechado:

1. Troque para o perfil de antes: `sbmod profile use "Antes dos testes 2026-12-22"`. O plano deve dizer `1 sai, 2 entram`: sai o `00_SemCameraLenta_P`, e entram o RemoveSlowMotion e o DeadEnemy.
2. Abra o jogo, carregue o save no Grande Deserto e mate:
   - um Espreitador só com Ataque Rápido;
   - outro só com Ataque Pesado;
   - um terceiro com a arma de fogo;
   - um Rastejador comum com a espada.
3. Feche o jogo.

**Com o pacote:**

4. Volte ao seu perfil: `sbmod profile use "Custom Mods"`. O plano deve dizer `2 saem, 1 entra`.
5. Abra o jogo e mate os mesmos inimigos, do mesmo jeito. Feche o jogo.

| Morte                                     | Sem o pacote, esperado  | Sem o pacote, visto | Com o pacote, esperado | Com o pacote, visto |
| ----------------------------------------- | ----------------------- | ------------------- | ---------------------- | ------------------- |
| Espreitador, só Ataque Rápido             | câmera lenta breve      | câmera lenta        | nenhuma                | nenhuma             |
| Espreitador, só Ataque Pesado             | câmera lenta mais longa | câmera lenta        | nenhuma                | nenhuma             |
| Espreitador, tiro                         | nenhuma                 | nenhuma             | nenhuma                | nenhuma             |
| Rastejador comum, espada                  | câmera lenta leve       | câmera lenta        | nenhuma                | nenhuma             |

O teste só vale se a câmera lenta aparecer sem o pacote, em alguma das mortes pela espada: é ela que mostra que dá para vê-la. Se não aparecer em nenhuma, anote assim mesmo; o sinal é curto demais, e vale outra forma de medir. O tiro serve de comparação ao contrário: nos dois perfis, ele fica sem câmera lenta.

Se uma morte pela espada tiver câmera lenta com o pacote, anote o inimigo e o golpe.

**Depois do teste:** os mods ficam como antes, no perfil `Custom Mods`. Confira com `sbmod profile`: ele deve aparecer como o de agora.

**Resultado:** o pacote tira a câmera lenta das mortes. Sem ele, o Espreitador e o Rastejador morreram em câmera lenta com todos os ataques, menos o tiro; com ele, não houve câmera lenta em nenhuma morte. O tiro ficou sem câmera lenta nos dois perfis, como esperado. A diferença de duração entre os ataques não foi anotada. Depois do teste, o `sbmod profile` mostrou o `Custom Mods` como o de agora. Feito em 2026-12-23.

Na primeira abertura com o pacote, o jogo travou no menu, uns 15 s depois de abrir, antes de carregar o save. O registro aponta uma exceção lançada dentro do UE4SS, e não se repetiu na abertura seguinte, em que o teste foi feito.

## 15. O All-in-One junto com o ESE-Shield e o Modified Execution Damage (F5)

O `00_AllInOne_ESE_P` junta três mods em duas tabelas, a `EffectTable` e a `SkillResultTable`, com 1 032 mudanças. Foi instalado em 2026-12-23, no lugar do ESE-Shield e do Modified Execution Damage editado. Do All-in-One, ficaram de fora a troca de traje, porque o ESE-Shield já tem a dele, os grupos 12, 13, 18 e 20 e uma mudança do grupo 2, que contaria em dobro. Nos 7 conflitos, vale o Modified Execution Damage.

Cada conferência mostra um dos mods funcionando:

- **All-in-One, pela Taxa de Crít.:** o **Componente de Impulso Crít.** dá muito mais do que a descrição diz. A descrição continua com o valor do jogo, porque o mod não muda os textos, e é ela que serve de comparação.
- **All-in-One, pela varredura do drone:** os inimigos ficam marcados por 30 s, ou 31 s com a primeira melhoria. Sem o All-in-One, você contou uns 8 s (veja o teste 1).
- **ESE-Shield, pela troca de traje:** quando o escudo chega a zero, o traje muda, e volta quando o escudo passa de 498 pontos, ou de 998 com a habilidade Mk2 que aumenta o Escudo Máximo.
- **Modified Execution Damage, pelo Bloqueio Perfeito:** com a espada, fora do Modo Tachy, ele tira 6 pontos de Equilíbrio. Só com o All-in-One, tirava 2, como você contou no teste 1.

| Descrição do Componente de Impulso Crít. | O que ele deve dar com o pacote | Visto       |
| ---------------------------------------- | ------------------------------- | ----------- |
| +4,5%                                    | +18%                            | +18%        |
| +6,5%                                    | +36%                            | +36%        |
| +8%                                      | +48%                            | +48%        |
| +7% (Mk2)                                | +35%                            | não testado |
| +10% (Mk2)                               | +75%                            | não testado |
| +12% (Mk2)                               | +95%                            | não testado |

**No jogo:**

1. Abra o jogo e carregue o save.
2. No menu de equipamento, anote a Taxa de Crít. da EVE com um Componente de Impulso Crít. equipado e sem ele. A diferença é o que o Componente dá.
3. Perto de inimigos, use a varredura do drone e conte quanto tempo eles ficam marcados. Não conte a onda que se espalha, que leva 3,5 s com ou sem o mod.
4. Num inimigo comum, faça um Bloqueio Perfeito com a espada, fora do Modo Tachy, e veja quantos pontos de Equilíbrio ele perde.
5. Deixe os inimigos zerarem o seu escudo e veja se o traje muda. Espere o escudo voltar e veja se o traje volta.
6. Feche o jogo.

| Conferência                                | Esperado                              | Visto                         |
| ------------------------------------------ | ------------------------------------- | ----------------------------- |
| O jogo abre e o save carrega               | sim                                   | sim                           |
| Taxa de Crít. que o Componente dá          | o valor da tabela, não o da descrição | o da tabela, nos três sem Mk2 |
| Tempo dos inimigos marcados pelo drone     | 30 s, ou 31 s com a melhoria          | ~30 s                         |
| Equilíbrio tirado por um Bloqueio Perfeito | 6                                     | 6                             |
| O traje muda quando o escudo zera          | sim, uma troca só, como antes         | sim, uma vez só               |
| O traje volta quando o escudo se recupera  | sim                                   | sim                           |

Se o traje mudar duas vezes seguidas, piscar ou não voltar, anote qual traje a EVE usava.

**Depois do teste:** se tudo der certo, guarde o conjunto novo no seu perfil, com `sbmod profile save "Custom Mods" --replace`. Se algo der errado, `sbmod rollback 00_AllInOne_ESE_P` devolve o ESE-Shield e o Modified Execution Damage editado.

**Resultado:** os três mods funcionam juntos num pacote só. A Taxa de Crít. e a varredura do drone mostram o All-in-One; o Bloqueio Perfeito, o Modified Execution Damage; e a troca de traje, o ESE-Shield, que mudou o traje uma vez só, sem a do All-in-One por cima, e o devolveu quando o escudo se recuperou. Os Componentes Mk2 não foram testados, porque só existem no Novo Jogo+, que você ainda não tem; no pacote, os valores deles são os da tabela. O jogo não travou. O conjunto novo ficou guardado no perfil `Custom Mods`. Feito em 2026-12-25.

## 16. A janela nova no Windows (F11)

Os testes automáticos conferem as telas da F11 sem abrir uma janela. O que depende do Windows só se vê na cópia de teste: a barra de título, o encaixe na borda, o que acontece com um botão segurado ao ir para outra janela e a rapidez ao abrir. O jogo não entra neste teste, e nenhum passo muda os mods.

**Por que os passos são esses:** quase tudo já foi visto por você nas cópias das etapas 2 e 5, e está preenchido na tabela. Faltam duas conferências:

- **O botão segurado e o Alt+Tab.** Quando a janela perde a vez, o Windows não avisa a ela que o botão foi solto. Por isso, ela tem de cancelar sozinha.
- **A rapidez ao abrir.** O visual novo tem fundo, letras e desenhos que o antigo não tinha. A comparação é com a cópia de uso normal, a 0.3.1, no mesmo computador e com os mesmos mods.

As duas cópias ficam em `D:\Modding\Stellar Blade\Tools`: a nova em `SBModKit-teste-f11`, e a de uso normal em `SBModKit-win-x64`.

**O botão segurado**, na cópia nova:

1. Na tela **Mods**, escolha **Sem Camera Lenta** e clique na chave **Ligado**. Aparece a confirmação, com **Segure para desligar**.
2. Dê um clique rápido no botão. Nada deve acontecer.
3. Segure o botão com o mouse e, antes de o anel se fechar, aperte Alt+Tab. O anel leva 1 segundo. Volte à janela: o anel deve estar vazio, e a confirmação, ainda aberta.
4. Clique em **Agora não**. O mod deve continuar ligado.

Se o anel se fechar sem querer, o mod é desligado. Para voltar, clique na chave dele de novo e segure **Segure para ligar**.

**A rapidez ao abrir**, com as duas cópias fechadas:

5. Abra a cópia de uso normal e feche, sem contar o tempo: a primeira vez é sempre mais lenta.
6. Abra e feche a mesma cópia mais três vezes. Em cada uma, conte os segundos do duplo clique até a lista de mods aparecer.
7. Faça o mesmo com a cópia nova: uma vez sem contar e três contando.

Só conta uma diferença de segundos que se repita nas três vezes. Décimos de segundo, não.

| Conferência                                        | Esperado                                 | Visto                                 |
| -------------------------------------------------- | ---------------------------------------- | ------------------------------------- |
| Arrastar a janela pela barra de título             | ela acompanha o mouse                    | bom (2026-12-29)                      |
| Dois cliques na barra de título                    | maximiza, e depois volta                 | bom (2026-12-29)                      |
| Levar a janela até a borda da tela                 | ela se encaixa na metade da tela         | bom (2026-12-29)                      |
| Um clique com o botão direito na barra de título   | abre o menu, com **Mover** e **Fechar**  | sim, depois da correção (2026-12-29)  |
| Rolar a lista de mods                              | sem engasgar                             | bom (2026-12-29)                      |
| As confirmações com "Segure para…"                 | só valem com o botão segurado até o fim  | "Testei e ficou ótimo" (2026-12-31)   |
| Alt+Tab com o botão segurado                       | cancela, e o mod continua ligado         | cancelou (2026-12-31)                 |
| Tempo para abrir a cópia de uso normal             | serve de comparação                      | não cronometrado                      |
| Tempo para abrir a cópia nova                      | o mesmo, sem segundos a mais             | diferença de no máximo 1 s, de cabeça |

Observações: "não abrem no mesmo tempo. A diferença é pequena, de no máximo 1s. Não cronometrei, claro. Chutei de cabeça."

**O que cada resultado quer dizer:**

- **Tudo como o esperado:** a fase está pronta para a `main`.
- **O mod foi desligado depois do Alt+Tab:** é um defeito, e a fase espera a correção. Anote se foi com o mouse ou com o teclado.
- **A cópia nova leva segundos a mais, sempre:** anote os tempos das duas. O que pesa ao abrir é medido e corrigido antes da `main`.
- **Só uma das vezes foi lenta:** não conta. O antivírus e o disco fazem isso com as duas cópias.

**Depois do teste:** não há nada para desfazer. A cópia de teste pode ficar até a versão nova sair.

**Resultado:** a barra de título, o encaixe na borda e as confirmações funcionam no Windows, e o Alt+Tab cancela o botão segurado. As duas cópias não abrem no mesmo tempo: a diferença foi estimada de cabeça em no máximo 1 s. Ela não chega aos segundos a mais que o roteiro pedia para corrigir antes da `main`, e fica como está. Os tempos não foram medidos, e a causa não foi procurada. Feito em 2026-12-31.

## 17. Iniciar o jogo pela janela (F8)

Os testes automáticos conferem que arquivo o botão abre, mas nenhum abre o jogo. Falta ver, no Windows, se **Iniciar o jogo** abre o Stellar Blade pelo `SB.exe` e pelo seu `sb.bat`, e se a janela percebe quando ele abre e fecha. Nenhum passo muda os mods.

**Por que os passos são esses:** o `sb.bat` roda o `game4` antes do jogo e o `restore` depois. Se o botão abrisse o `.bat` de outra pasta ou sem esperar, um dos dois falharia. O aviso do jogo aberto também só foi conferido com um jogo de mentira.

A cópia de teste fica em `D:\Modding\Stellar Blade\Tools\SBModKit-teste-iniciar`. Comece com o jogo fechado.

1. Abra o `SbModKit.exe` da cópia de teste e clique em **Iniciar o jogo**, no rodapé. O recado "O Stellar Blade está abrindo…" some quando o jogo aparece.
2. Com o jogo aberto, volte à janela e clique em **Iniciar o jogo** de novo. Nada deve abrir.
3. Na tela **Perfis**, clique duas vezes num perfil que não esteja em uso. A confirmação deve dizer que o Stellar Blade está aberto, sem segurar nada. Se faltam mods nele, uma pergunta vem antes: clique em **Trocar sem eles**, ou **Trocar sem ele**, se falta um só.
4. Sem segurar o botão, feche o jogo e olhe a confirmação. O aviso deve sumir em uns 2 segundos. Clique em **Agora não**.
5. Clique no botão da pasta, ao lado de **Iniciar o jogo**, e escolha `C:\Users\braya\Bin\sb.bat`.
6. Clique em **Iniciar o jogo**. O jogo deve abrir como pelo seu atalho, com o `game4` antes. Feche o jogo e veja se o `restore` rodou.
7. Feche a janela, abra de novo e passe o mouse em **Iniciar o jogo**. A dica deve dizer "Abre o sb.bat".

| Conferência                                  | Esperado                                      | Visto                  |
| -------------------------------------------- | --------------------------------------------- | ---------------------- |
| **Iniciar o jogo**, pelo `SB.exe`            | o jogo abre, com os mods                      | deu certo (2026-12-31) |
| O mesmo botão, com o jogo aberto             | "O Stellar Blade já está aberto."             | deu certo (2026-12-31) |
| Dois cliques num perfil, com o jogo aberto   | a confirmação já traz o aviso                 | deu certo (2026-12-31) |
| Fechar o jogo com a confirmação na tela      | o aviso some sozinho                          | deu certo (2026-12-31) |
| **Iniciar o jogo**, pelo `sb.bat`            | o `game4` roda, o jogo abre, o `restore` roda | deu certo (2026-12-31) |
| Abrir a janela de novo                       | a dica diz "Abre o sb.bat"                    | deu certo (2026-12-31) |

Observações: "Deu tudo certo no teste".

**O que cada resultado quer dizer:**

- **Tudo como o esperado:** a mudança está pronta para a `main`.
- **O jogo abre pelo atalho, mas não pelo botão:** é um defeito. Anote o recado que apareceu no alto da janela.
- **O `game4` ou o `restore` não roda pelo botão:** anote o que apareceu na janela preta do `.bat`.
- **O aviso não some com o jogo fechado:** espere uns 10 segundos, porque o jogo pode demorar a sair. Se continuar, é um defeito.

**Depois do teste:** a escolha do `sb.bat` fica guardada e vale também para a versão nova, quando ela sair. Para voltar ao padrão, escolha o `SB.exe` da pasta do jogo no mesmo botão.

**Resultado:** o botão abre o jogo pelo `SB.exe` e pelo `sb.bat`, e a confirmação acompanha o jogo aberto e fechado. Feito em 2026-12-31.
