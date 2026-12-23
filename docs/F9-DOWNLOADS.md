# F9: os arquivos baixados

`sbmod downloads` mostra o que há em cada zip, 7z e rar da pasta de downloads, antes de instalar: os mods, se já estão instalados e com que mods ligados eles disputariam arquivos. Só lê. Nada é instalado, e nada muda na pasta. Na interface, é a tela **Downloads**.

```text
sbmod downloads                         todos os arquivos, separados pela situação
sbmod downloads "smooth combat"         os mods de um deles, com os assets de cada um
sbmod downloads deadenemy               o mesmo, pelo nome de um mod que está dentro
sbmod downloads "smooth combat" --all   todos os assets, e não só os seis primeiros
sbmod downloads --json                  tudo, para scripts
```

A pasta vem de `--downloads`, de `SBMODKIT_DOWNLOADS` ou de `downloads`, no `settings.json`. Sem nada disso, o programa procura `Modding\Stellar Blade\Downloads` em cada unidade. Na interface, **Mudar a pasta…** escolhe outra e a guarda no `settings.json`. As subpastas não são olhadas; elas e os arquivos de outros tipos aparecem no fim, numa lista do que ficou de fora.

A primeira leitura de 132 arquivos, com 3 GB, leva cerca de 30 s. As seguintes só abrem os novos e levam uns 3 s.

## O que ele reconhece

| Tipo | Como é reconhecido | Onde vai na instalação |
|---|---|---|
| Mod em pak | o trio `.utoc`/`.ucas`/`.pak`, ou só o `.pak` | `SB\Content\Paks\~mods` |
| Blueprint de LogicMods | o pak está numa pasta `LogicMods`, ou tem o nome da pasta do Blueprint que traz (`/Game/Mods/<nome do pak>/ModActor`), que é como o UE4SS o acha | `SB\Content\Paks\LogicMods` |
| Mod do UE4SS | uma pasta com `Scripts/main.lua`, `dlls/main.dll` ou `enabled.txt` | `SB\Binaries\Win64\ue4ss\Mods` |
| Plugin do CPS | um `.cps` | `SB\Binaries\Win64\CPS\Plugins` |
| DLL carregadora | uma DLL com o nome de uma do Windows, como `dwmapi.dll` ou `winmm.dll` | `SB\Binaries\Win64` |

Um arquivo sem nenhum mod diz o que é: um programa, configurações do jogo, só textos e imagens. Os scripts que ficam dentro de um programa, como os que o StellarTool põe nos pacotes que gera, são parte dele, e não mods.

O programa não instala os mods originais, só os pacotes que ele mesmo gera. Para instalar um download como está, extraia-o à mão na pasta da tabela.

## A situação de cada mod

| Situação | Quer dizer |
|---|---|
| instalado | há na instalação um mod com o mesmo conteúdo, ainda que com outro nome ou em outra pasta |
| instalado, mas desligado | o mesmo, mas ele está em `~mods_disabled`, com `.disabled` no nome ou desligado no UE4SS |
| instalado, com outra configuração | há um script do UE4SS com este nome e os mesmos arquivos, fora os de configuração; o programa diz quais valores mudam ([F9-UE4SS.md](F9-UE4SS.md)) |
| instalado com outro conteúdo | há um mod com este nome, mas não é este: é outra versão, ou é esta com algum arquivo mudado |
| não instalado | nenhum dos dois |

O conteúdo é comparado pela mesma impressão digital do inventário. Num trio, ela vem do `.utoc`, que guarda o hash de cada pedaço do mod.

**Teclas em comum com um mod ligado** querem dizer que, com os dois instalados, a mesma tecla faz as duas coisas. Valem só para os scripts do UE4SS, e o de mesmo nome também não conta.

**Arquivos em comum com um mod ligado** querem dizer que, com os dois instalados, só a versão de um deles aparece no jogo em cada arquivo ([F0](F0-FERRAMENTAS.md)). O mod de mesmo nome não conta, porque instalar a outra versão o substitui. O programa também aponta os mods do próprio download que trazem os mesmos arquivos. É o caso das variantes, como as sete cores de um cabelo, em que se instala uma só, e dos complementos, que trocam partes do mod principal.

## Abrir um mod de dentro do arquivo

`diff`, `edit`, `merge` e `conflicts` aceitam o caminho de um zip, 7z ou rar. Se ele traz mais de um mod, ponha no fim do caminho o nome do que você quer:

```text
sbmod diff "D:\Modding\Stellar Blade\Downloads\Smooth Combat.zip/DeadEnemy_NoSlowMo_P"
```

Na interface, é o botão **Ver o que muda**. O mod abre na tela **Mods**, e de lá dá para desligar partes dele e gerar um pacote, ou escolhê-lo em **Juntar mods**. Só o mod pedido é extraído, para o cache.

## Quando não dá para ler

O motivo aparece no lugar dos mods, e os outros arquivos continuam sendo lidos.

| Motivo | O que fazer |
|---|---|
| o arquivo está vazio | baixar de novo |
| apesar do nome, não é um zip, 7z nem rar | baixar de novo; pode ser uma página de erro salva no lugar do mod |
| está incompleto ou corrompido | baixar de novo |
| está protegido por senha | extrair com o 7-Zip ou o WinRAR e abrir o `.utoc` |
| é uma parte de um arquivo dividido | o mesmo |
| usa uma compressão que o programa não conhece | o mesmo |

Um mod pode ter um problema só dele num arquivo bom, como um trio incompleto ou um container que o `retoc` não abre. Aí o aviso fica no mod.

## Detalhes que enganam

- **O `.ucas` quase nunca é extraído.** O `retoc` lista um container pelo `.utoc`; do `.ucas`, só confere o tamanho. No lugar dele vai um arquivo oco, e de 8,8 GB de mods são extraídos 4 MB. Em 2 dos 439 mods testados, o cabeçalho do container está comprimido, e aí o `.ucas` de verdade é extraído. O oco não ocupa espaço no disco, nem no NTFS, onde ele precisa ser marcado como esparso.
- **Um defeito no `.ucas` só aparece ao abrir o mod.** É a consequência do item anterior: a lista não o lê. Ao abrir o mod, cada arquivo extraído é conferido, e um danificado é recusado.
- **O .NET não confere o CRC de um zip, nem o SharpCompress o de um zip ou 7z.** Um byte trocado sairia como conteúdo bom. O programa confere por conta própria.
- **O SharpCompress pergunta o tamanho do arquivo a cada byte de um zip com LZMA.** No WSL, cada pergunta vai até o Windows, e abrir um mod de 30 MB levaria mais de uma hora. O leitor do programa guarda o tamanho e lê em blocos.
- **O formato vem do conteúdo, e não da extensão.** Há 7z com nome de zip.
- **Pode haver um arquivo compactado dentro de outro.** O programa avisa, mas não o abre. Um sem extensão, como um `Outfit v2.0.2`, é reconhecido pelo começo do conteúdo. Num 7z ou rar sólido, isso obrigaria a descompactar tudo, e só a extensão conta.

## O que foi verificado

**Aceite:** listar tudo o que há em `D:\Modding\Stellar Blade\Downloads`, sem instalar nem alterar nada, com um motivo claro para cada arquivo que não puder ser lido. Um teste de integração confere que cada arquivo da pasta aparece uma vez, com os mods, o que ele é ou o motivo, e que os nomes, tamanhos e datas da pasta são os mesmos antes e depois.

Na pasta de hoje, com 94 zips, 26 7z e 12 rars:

- todos foram lidos. São 460 mods: 436 em pak, 3 Blueprints de LogicMods, 15 mods do UE4SS, 4 plugins do CPS e 2 DLLs carregadoras. Quatro arquivos não trazem nenhum mod;
- nenhum mod em pak ficou sem a lista de assets, o que seria uma falha silenciosa das ferramentas;
- a lista feita com o `.ucas` oco foi comparada com a do `.ucas` inteiro em 96 mods, e saiu igual em todos;
- os 132 arquivos foram extraídos por completo, 10,6 GB, com cada arquivo conferido, e nenhum foi recusado por engano;
- a linha de comando rodou no Windows e no Linux, e os mods, a situação de cada um e os assets saíram iguais. No Windows, com o cache vazio, levou 31 s, já contando a indexação do jogo;
- a tela foi conferida no Windows, no teste 9 do [roteiro](TESTES-NO-JOGO.md).

Como a pasta não tem nenhum arquivo estragado, os motivos foram testados com cópias cortadas, com bytes trocados, vazias, cifradas e divididas. Em 440 cópias com um único bit trocado, entre 7z, rar e zip com LZMA, nenhuma saiu com o conteúdo errado.
