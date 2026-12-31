# F9: os arquivos baixados

`sbmod downloads` mostra o que há em cada zip, 7z e rar da pasta de downloads: os mods, se já estão instalados e com que mods ligados eles disputariam arquivos. `sbmod install` põe no jogo os que você escolher, e `sbmod rollback` desfaz. Na interface, as duas coisas ficam na tela **Downloads**. A pasta dos downloads só é lida: nada nela é alterado nem apagado.

```text
sbmod downloads                         todos os arquivos, separados pela situação
sbmod downloads "smooth combat"         os mods de um deles, com os assets de cada um
sbmod downloads deadenemy               o mesmo, pelo nome de um mod que está dentro
sbmod downloads "smooth combat" --all   todos os assets, e não só os seis primeiros
sbmod downloads --json                  tudo, para scripts

sbmod install "smooth combat.zip"       mostra o plano de instalação e pede confirmação
```

A pasta vem de `--downloads`, de `SBMODKIT_DOWNLOADS` ou de `downloads`, no `settings.json`. Sem nada disso, o programa procura `Modding\Stellar Blade\Downloads` em cada unidade. Na interface, **Mudar a pasta…** escolhe outra e a guarda no `settings.json`. As subpastas não são olhadas; elas e os arquivos de outros tipos aparecem no fim, numa lista do que ficou de fora.

A primeira leitura de 132 arquivos, com 3 GB, leva cerca de 30 s. As seguintes só abrem os novos e levam uns 3 s.

## O nome de cada mod

O nome do arquivo nem sempre diz que mod é aquele: `59WDblck_P` é o "WarDress KITSUNE SPECIAL RELEASE". Por isso o programa mostra o nome que o mod tem na página dele no Nexus, com o do arquivo logo abaixo. Isso vale para os downloads e para os mods instalados que vieram de um deles.

- **De onde vem a página.** Quase todo download tem o número dela no nome, como em `ESE-Shield 672 5.0a…zip`. Os renomeados, e os que não têm número, são procurados pelo MD5 do arquivo.
- **Quando o programa pergunta.** Só na primeira vez que vê um download. A resposta fica no cache; os nomes são conferidos de novo a cada 30 dias, e o que o Nexus não achou, uma vez por dia. Sem internet, valem os nomes guardados e, para os outros mods, os dos arquivos.
- **O que é enviado.** O número das páginas e, dos downloads sem número ou com um que o Nexus não acha, o MD5. Não vão os nomes dos arquivos, a lista do que está instalado nem nada sobre você. A API é pública, sem conta nem chave.
- **Como desligar.** `"nexus": false` no `settings.json`, ou `SBMODKIT_NEXUS=0`. O programa deixa de usar a internet, e os nomes já guardados continuam valendo.

Muitas páginas têm vários mods, e todos eles ficam com o mesmo nome, como as partes do Panties Remover. Nas frases, o do arquivo aparece entre parênteses quando outro mod instalado veio da mesma página: "Stellar Blade Panties Remover (SkinSuit_P)".

Os pacotes gerados pelo programa aparecem com o nome digitado ao gerá-los. Continuam só com o nome do arquivo os mods cujo download não está mais na pasta e os que o Nexus não conhece. O nome do arquivo também continua sendo o que decide qual mod vale no jogo e o que vai nos comandos, embora a busca e os comandos aceitem os dois.

### Dar outro nome a um mod

Na tela **Mods**, dois cliques no nome do mod escolhido abrem um campo para trocar o nome com que ele aparece no programa. O lápis ao lado do nome e **F2** fazem o mesmo. Na tela **Pacotes**, isso também vale para o pacote escolhido. Dá para renomear os pacotes feitos aqui, que não têm página no Nexus, e qualquer outro mod. Se ele está em `~mods`, a [pasta dele](#a-pasta-de-cada-mod) também muda de nome, e por isso há uma confirmação antes. Na linha de comando:

```text
sbmod rename 00_AllInOne_ESE_P "Combate do meu jeito"
sbmod rename 00_AllInOne_ESE_P --reset
```

Com uma pasta a mudar, o comando mostra o plano e só guarda o nome depois de confirmado, com `sim` ou com `--confirm` e o código.

- **Os arquivos continuam com o nome deles.** O jogo decide qual mod vale pelo nome deles: sem o `00_` do começo, um pacote poderia perder para os mods que ele junta. Os perfis, os manifestos e os registros também guardam o do arquivo, que aparece embaixo do nome escolhido.
- **O nome acompanha o mod.** Ele fica ligado ao nome do arquivo, e continua valendo se o mod é desligado, ganha outra versão com o mesmo nome de arquivo ou, no caso de um pacote, é gerado de novo.
- **Para voltar atrás,** o campo tem **Usar o nome do Nexus** ou **Usar o nome do arquivo**. Se a pasta mudou junto, **Desfazer…**, na tela **Perfis**, devolve os dois nomes de uma vez.
- **Onde fica.** Em `nomes.json`, ao lado do `settings.json`, e não no cache. Se o arquivo não puder ser lido, os mods aparecem com os outros nomes, e o programa não grava por cima dele.

### A pasta de cada mod

A pasta de um mod em `~mods`, ou em `~mods_disabled`, tem o nome com que ele aparece no programa: o que você deu, o da página do Nexus ou o do arquivo, nessa ordem. É assim com o que o programa instala e com o que você renomeia.

Para os mods que já estavam lá com outra pasta, a tela **Mods** diz quantos são e tem **Dar às pastas o nome dos mods…**. Na linha de comando, `sbmod folders` mostra o plano e, confirmado, muda. Os dois mostram cada pasta, com o nome de antes e o novo, e dá para desfazer na tela **Perfis** ou com `sbmod profile undo`.

- **Só a primeira pasta muda.** As que há dentro dela continuam, com o mesmo nome. Os arquivos são movidos como estão, e nenhum é apagado.
- **Mods com o mesmo nome dividem a pasta,** como os que vieram da mesma página. Se dois deles têm um arquivo com o mesmo nome, o segundo fica em `<nome> (2)`.
- **O que não é mod vai junto,** como um texto de instruções, se todos os mods da pasta vão para o mesmo lugar. Se eles se separam, fica onde está.
- **O Windows não aceita alguns caracteres** no nome de uma pasta, como `:` e `?`. Eles viram `_`. No programa, o nome aparece inteiro.
- **A pasta conta na ordem de carga.** Entre dois mods que trazem o mesmo arquivo, com o mesmo final de nome, vale o que vem primeiro em ordem alfabética, e a pasta conta antes do arquivo. Se por isso outro mod passa a valer, o plano diz em quantos arquivos, qual passa a valer e se o outro fica sem efeito.
- **Os perfis continuam servindo.** Um mod que já está na pasta com o nome dele fica nela, mesmo que o perfil o tenha guardado noutra.
- **Se uma página muda de nome no Nexus,** a pasta fica com o antigo até você usar o botão de novo.

Os mods de LogicMods, do UE4SS e do CPS ficam nas pastas que têm: o UE4SS acha os scripts pelo nome da pasta. Renomear um deles só muda o nome no programa. Trocar só maiúsculas por minúsculas também não muda a pasta, porque para o Windows os dois nomes são o mesmo.

## O que ele reconhece

| Tipo | Como é reconhecido | Onde vai na instalação |
|---|---|---|
| Mod em pak | o trio `.utoc`/`.ucas`/`.pak`, ou só o `.pak` | `SB\Content\Paks\~mods` |
| Blueprint de LogicMods | o pak está numa pasta `LogicMods`, ou tem o nome da pasta do Blueprint que traz (`/Game/Mods/<nome do pak>/ModActor`), que é como o UE4SS o acha | `SB\Content\Paks\LogicMods` |
| Mod do UE4SS | uma pasta com `Scripts/main.lua`, `dlls/main.dll` ou `enabled.txt` | `SB\Binaries\Win64\ue4ss\Mods` |
| Plugin do CPS | um `.cps` | `SB\Binaries\Win64\CPS\Plugins` |
| DLL carregadora | uma DLL com o nome de uma do Windows, como `dwmapi.dll` ou `winmm.dll` | `SB\Binaries\Win64` |

Um arquivo sem nenhum mod diz o que é: um programa, configurações do jogo, só textos e imagens. Os scripts que ficam dentro de um programa, como os que o StellarTool põe nos pacotes que gera, são parte dele, e não mods.

Todos podem ser instalados pelo programa, menos as DLLs carregadoras.

## Instalar

Na tela **Downloads**, **Instalar…** mostra o plano e só copia depois da confirmação. Se o download traz mais de um mod, marque os que quer. Nenhum vem marcado, porque muitos downloads trazem versões do mesmo traje, e só uma delas valeria.

```text
sbmod install "2BThiccV2.rar"                       o arquivo, pelo nome na pasta ou pelo caminho
sbmod install "Cabelos.zip/Azul_P"                  um dos mods dele
sbmod install Cabelos.zip --mod Azul_P --mod Rosa_P alguns
sbmod install Cabelos.zip --all                     todos os que ainda não estão instalados
sbmod install Traje.zip --disable TrajeAntigo_P     desliga outro mod na mesma instalação
sbmod rollback Traje                                desfaz
```

Com mais de um mod no arquivo e nenhuma escolha, o comando os lista e não faz nada. A confirmação é a mesma dos pacotes ([F5](F5_MERGE.md#instalar-e-desfazer)): você digita `sim`, ou repete o comando com `--confirm` e o código do plano.

**Para onde vai cada um.** Os mods em pak vão para `~mods/<nome do mod>`, e os Blueprints para `LogicMods/<nome do mod>`, com o [nome que o mod tem no programa](#a-pasta-de-cada-mod). Se lá já há um arquivo com o mesmo nome, a pasta nova se chama `<nome do mod> (2)`. Um script do UE4SS vai para uma pasta com o nome dele em `ue4ss/Mods`, e um plugin, para `CPS/Plugins`. Os arquivos são copiados como estão, com o mesmo nome e o mesmo conteúdo.

**Nada é sobrescrito, e nenhum mod sai sem você pedir.** O plano mostra os mods ligados que trazem os mesmos arquivos, qual valeria neles, e se um deles é outra versão do que está entrando. Marque na janela, ou ponha em `--disable`, os que devem ser desligados. Eles saem do jeito escolhido, como numa instalação de pacote: para `~mods_disabled`, com `.disabled` no nome ou num zip.

O plano também avisa quando:

- o mod precisa de arquivos de outro que não está instalado ou está desligado;
- um script usa a mesma tecla de um mod ligado, ou não traz o `enabled.txt`, sem o qual o UE4SS só o carrega se ele estiver no `mods.txt`;
- um Blueprint precisa do UE4SS, e ele não está instalado;
- o download traz arquivos que o programa não copia, porque não são parte de nenhum mod que ele reconhece. É o caso dos `.txt` que o SBItemRadarMap guarda em `CPS/Configs/SBRadar`. O aviso diz quais são e em que pasta do download estão.

**Desfazer** tira do jogo o que a instalação copiou e devolve os mods que ela desligou. É o botão **Desfazer**, na tela **Pacotes**, ou o `sbmod rollback`. O arquivo baixado continua na pasta, e dá para instalar de novo. Se você mudou um arquivo depois de instalar, como a configuração de um script, ou se o download não está mais lá, o plano avisa o que se perde e oferece guardar uma cópia antes (`--backup <pasta>`). O que o próprio mod criou na pasta dele, e não veio do download, fica.

### O que ele não instala

O motivo aparece no cartão do mod e em `sbmod downloads`.

| O quê | O que fazer |
|---|---|
| uma DLL carregadora, como as do UE4SS e do CPS | seguir as instruções do autor: ela muda como o jogo inteiro abre |
| um mod que já está instalado | nada; se ele está desligado, **Ligar…** ou `sbmod toggle --on` |
| um script já instalado com outra configuração | mudar os valores no arquivo instalado; o cartão diz quais são diferentes |
| outra versão de um script, plugin ou Blueprint instalado | tirar a antiga à mão, guardando a configuração, se houver, e instalar a nova |
| um mod com problema, como um trio incompleto | baixar de novo |

Se falta a pasta do UE4SS ou a do CPS, a instalação do script ou do plugin é recusada, com o que instalar antes.

## A situação de cada mod

| Situação | Quer dizer |
|---|---|
| instalado | há na instalação um mod com o mesmo conteúdo, ainda que com outro nome ou em outra pasta |
| instalado, mas desligado | o mesmo, mas ele está em `~mods_disabled`, com `.disabled` no nome ou desligado no UE4SS |
| instalado, com outra configuração | há um script do UE4SS com este nome e os mesmos arquivos, fora os de configuração; o programa diz quais valores mudam ([F9_UE4SS.md](F9_UE4SS.md)) |
| instalado com outro conteúdo | há um mod com este nome, mas não é este: é outra versão, ou é esta com algum arquivo mudado |
| não instalado | nenhum dos dois |

O conteúdo é comparado pela mesma impressão digital do inventário. Num trio, ela vem do `.utoc`, que guarda o hash de cada pedaço do mod.

**Teclas em comum com um mod ligado** querem dizer que, com os dois instalados, a mesma tecla faz as duas coisas. Valem só para os scripts do UE4SS, e o de mesmo nome também não conta.

**Arquivos em comum com um mod ligado** querem dizer que, com os dois instalados, só a versão de um deles aparece no jogo em cada arquivo ([F0](F0_FERRAMENTAS.md)). O mod de mesmo nome não conta, porque instalar a outra versão o substitui. O programa também aponta os mods do próprio download que trazem os mesmos arquivos. É o caso das variantes, como as sete cores de um cabelo, em que se instala uma só, e dos complementos, que trocam partes do mod principal.

## Abrir um mod de dentro do arquivo

`diff`, `edit`, `merge` e `conflicts` aceitam o caminho de um zip, 7z ou rar. Se ele traz mais de um mod, ponha no fim do caminho o nome do que você quer:

```text
sbmod diff "D:\Modding\Stellar Blade\Downloads\Smooth Combat.zip/DeadEnemy_NoSlowMo_P"
```

Na interface, é o botão **Ver o que muda**. O mod abre na tela **Mods**, e de lá dá para desligar partes dele e gerar um pacote, ou escolhê-lo em **Juntar Mods**. Só o mod pedido é extraído, para o cache.

## Quando não dá para ler

O motivo aparece no lugar dos mods, e os outros arquivos continuam sendo lidos.

| Motivo | O que fazer |
|---|---|
| o arquivo está vazio | baixar de novo |
| apesar do nome, não é um zip, 7z nem rar | baixar de novo; pode ser uma página de erro salva no lugar do mod |
| está incompleto ou corrompido | baixar de novo |
| está protegido por senha | extrair com o 7-Zip ou o WinRAR e abrir o `.utoc` |
| é uma parte de um arquivo dividido | o mesmo |
| usa uma compressão desconhecida | o mesmo |

Um mod pode ter um problema só dele num arquivo bom, como um trio incompleto ou um container que o `retoc` não abre. Aí o aviso fica no mod.

## Detalhes que enganam

- **O `.ucas` quase nunca é extraído.** O `retoc` lista um container pelo `.utoc`; do `.ucas`, só confere o tamanho. No lugar dele vai um arquivo oco, e de 8,8 GB de mods são extraídos 4 MB. Em 2 dos 439 mods testados, o cabeçalho do container está comprimido, e aí o `.ucas` de verdade é extraído. O oco não ocupa espaço no disco, nem no NTFS, onde ele precisa ser marcado como esparso.
- **Um defeito no `.ucas` só aparece ao abrir o mod.** É a consequência do item anterior: a lista não o lê. Ao abrir o mod, cada arquivo extraído é conferido, e um danificado é recusado.
- **O .NET não confere o CRC de um zip, nem o SharpCompress o de um zip ou 7z.** Um byte trocado sairia como conteúdo bom. O programa confere por conta própria.
- **O SharpCompress pergunta o tamanho do arquivo a cada byte de um zip com LZMA.** No WSL, cada pergunta vai até o Windows, e abrir um mod de 30 MB levaria mais de uma hora. O leitor do programa guarda o tamanho e lê em blocos.
- **O formato vem do conteúdo, e não da extensão.** Há 7z com nome de zip.
- **Os mods escolhidos passam pelo cache antes de ir para o jogo.** Só eles são extraídos, com o CRC de cada arquivo conferido, e saem do cache depois de instalados. Se você desiste, ficam lá até a próxima instalação planejada mais de uma hora depois.
- **O Nexus corta a resposta em 80 mods sem avisar.** Mesmo pedindo 100, vêm 80. O programa pergunta de 50 em 50.
- **Um download pode ser da seção de outro jogo no Nexus.** O Ultimate Engine Tweaks é um caso: o número 2349 dele não é de uma página do Stellar Blade, e ele fica com o nome do arquivo. Os números se repetem de um jogo para outro: se houvesse aqui um mod com o mesmo número, o download apareceria com o nome desse mod.
- **Pode haver um arquivo compactado dentro de outro.** O programa avisa, mas não o abre. Um sem extensão, como um `Outfit v2.0.2`, é reconhecido pelo começo do conteúdo. Num 7z ou rar sólido, isso obrigaria a descompactar tudo, e só a extensão conta.

## O que foi verificado

**Aceite da leitura:** listar tudo o que há em `D:\Modding\Stellar Blade\Downloads`, sem instalar nem alterar nada, com um motivo claro para cada arquivo que não puder ser lido. Um teste de integração confere que cada arquivo da pasta aparece uma vez, com os mods, o que ele é ou o motivo, e que os nomes, tamanhos e datas da pasta são os mesmos antes e depois.

Na pasta de hoje, com 94 zips, 26 7z e 12 rars:

- todos foram lidos. São 460 mods: 436 em pak, 3 Blueprints de LogicMods, 15 mods do UE4SS, 4 plugins do CPS e 2 DLLs carregadoras. Quatro arquivos não trazem nenhum mod;
- nenhum mod em pak ficou sem a lista de assets, o que seria uma falha silenciosa das ferramentas;
- a lista feita com o `.ucas` oco foi comparada com a do `.ucas` inteiro em 96 mods, e saiu igual em todos;
- os 132 arquivos foram extraídos por completo, 10,6 GB, com cada arquivo conferido, e nenhum foi recusado por engano;
- a linha de comando rodou no Windows e no Linux, e os mods, a situação de cada um e os assets saíram iguais. No Windows, com o cache vazio, levou 31 s, já contando a indexação do jogo;
- a tela foi conferida no Windows, no teste 9 do [roteiro](../TESTES_NO_JOGO.md).

**Nomes do Nexus:** em 2026-12-27, com 143 downloads, 140 receberam o nome da página, 10 deles pelo MD5. Dos 119 mods instalados, 102 receberam o nome; os outros são pacotes gerados pelo programa, um plugin próprio, partes do UE4SS e mods que o Nexus não conhece ou cujo download não está na pasta. O resto do inventário saiu igual ao de antes. Sem conexão, a lista abre com os nomes já guardados, depois de esperar no máximo alguns segundos.

**Aceite da instalação:** o que vai para o jogo é igual, byte a byte, ao que está no download; nada é sobrescrito; e desfazer deixa a pasta do jogo como era antes. Os testes automáticos conferem isso com um zip, um 7z e um rar, extraídos com as ferramentas de verdade para uma pasta de jogo montada só para o teste.

Com a pasta de verdade, foi feito só o plano, sem confirmar, de seis downloads: um traje num rar, um arquivo com dois mods, um plugin do CPS, um script do UE4SS, um Blueprint com script e um mod já instalado, mas desligado. Os arquivos iriam para os lugares certos, os avisos apareceram, e nada na pasta do jogo mudou.

Em 2026-12-26, o usuário instalou dois downloads pela janela, no Windows, e deu certo: um rar com um traje, que ele instalou e depois desfez, e um zip que entrou no lugar de um mod ligado, desligado na mesma instalação.

Como a pasta não tem nenhum arquivo estragado, os motivos foram testados com cópias cortadas, com bytes trocados, vazias, cifradas e divididas. Em 440 cópias com um único bit trocado, entre 7z, rar e zip com LZMA, nenhuma saiu com o conteúdo errado.
