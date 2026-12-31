# SBModKit — Inspetor, editor e merger de mods do Stellar Blade

> Nome provisório. Plano para levar ao VSCode e implementar por fases.
> Ambiente-alvo: Windows, Stellar Blade (PC) em `D:\Games\Stellar Blade`.

---

## 1. Objetivo

Um programa que:

1. **Lê** todos os mods instalados (paks em `~mods` e `LogicMods`, scripts UE4SS, plugins CPS).
2. **Compara cada mod com o vanilla** e mostra *exatamente* o que mudou (tabela → linha → campo, valor vanilla → valor do mod).
3. **Explica** cada mudança em linguagem humana (ex.: "adiciona o efeito `P_Eve_BrokenNanoSuit`, disparado quando o escudo da EVE chega a zero, que equipa `BS_102` = troca para o Traje de Pele").
4. Permite **editar** um mod: desligar mudanças específicas ou alterar valores, gerando um pak novo (sem tocar no original).
5. Permite **mesclar** vários mods num único pak, **por valor e não por arquivo**: dois mods que mexem no mesmo arquivo em entradas diferentes são mesclados automaticamente. Só há conflito quando os dois mudam **a mesma entrada** para valores diferentes (regras na §5.1).

### Caso que motivou o projeto (vira teste de aceitação)

O `Eve-All-in-One-Mod_P` substitui `EffectTable` e `SkillResultTable` inteiras. No meio disso vem a mecânica "o escudo zerou → Traje de Pele" (`BrokenShield`, `P_Eve_BrokenNanoSuit`, `RestoreNanoSuit*`), que **não existe** na `EffectTable` vanilla. O programa deve permitir **manter o dano de execução e desligar só a troca de traje**.

---

## 2. Fundamentos: como os mods do Stellar Blade funcionam

Esta seção existe para que nenhuma decisão de código dependa de suposições.

### 2.1 Engine e formato de pacote
- Unreal Engine **4.26** (fork da Shift Up). Nas ferramentas, a versão é `VER_UE4_26` / `UE4_26`.
- O jogo usa **IoStore** ("Zen"). Cada pacote é um trio:
  - `.utoc`: índice (quais assets existem e onde estão);
  - `.ucas`: container com os dados dos assets (comprimidos com **Oodle**);
  - `.pak`: stub pequeno (~347 bytes) exigido pela engine.
- Os mods seguem o mesmo trio, com sufixo `_P` (*patch*, prioridade maior que os paks do jogo).
- Também existem paks **legacy**, sem utoc/ucas. Exemplo: `Fast-Intro_P.pak` contém `SB/Config/DefaultGame.ini`. Eles são lidos e escritos com o **repak**.

### 2.2 Formato "legacy" dos assets
- Para ler ou editar, o asset Zen é convertido para o formato legacy: `.uasset` (cabeçalho, NameMap, imports e exports) + `.uexp` (dados).
- As propriedades são **unversioned** (sem nome/tipo serializado). Para interpretá-las é preciso o **mapping** `StellarBlade.usmap`, que descreve as classes e structs do jogo.

### 2.3 Onde ficam os mods
| Local | O que é | Mesclável? |
|---|---|---|
| `SB\Content\Paks\~mods\**\*_P.{pak,ucas,utoc}` | Substitui assets do jogo (tabelas, shows de skill, meshes, texturas) | **Sim** para tabelas e propriedades; não para binários (mesh/textura) |
| `SB\Content\Paks\LogicMods\**` | Blueprints carregados pelo BPModLoader do UE4SS (`/Game/Mods/<nome>/ModActor`) | Não (apenas inventário) |
| `SB\Binaries\Win64\ue4ss\Mods\` + `mods.txt`/`enabled.txt` | Mods em Lua | Não (inventário + leitura de config) |
| `SB\Binaries\Win64\CPS\Plugins\*.cps` + `winmm.dll` | Plugins nativos do CPS | Não (inventário) |
| `dwmapi.dll`, `winmm.dll` em `Win64` | Proxies de DLL (UE4SS, CPS) | Não (inventário) |

### 2.4 Tipos de asset que os seus mods tocam hoje
- **DataTables** em `/Game/Local/Data/`: `EffectTable`, `SkillResultTable`, `CharacterDeadTable`, `CharacterLevelTable`, `SoundEquipmentSetTable`. As linhas têm chave (`RowName`) e colunas tipadas. **Muitas colunas guardam JSON dentro de string**, por exemplo `[{"Alias":"SkillDamage_Melee"}, {"Alias":"HitImpactBlunt_Strong"}]`. O diff precisa parsear esse JSON embutido.
- **Shows de skill** (`/Game/Art/Show/CH_P_EVE_01/Skill/P_Eve_*`, classe `SBShowData`): timelines com chaves `SBShowTimeScaleKey`, `SBShowEffectKey` etc. É aqui que os mods "No Slow Motion" atuam.
- **Widgets/UI** (`WB_Splash_Set`) e **ini** (`DefaultGame.ini`).

### 2.5 Um ponto crítico: mods trazem a tabela inteira
Um mod de tabela não traz "só a mudança": ele traz **a tabela completa**, copiada da versão do jogo em que foi feito. Consequências:
- Dois mods que mexem na mesma tabela se **anulam**: só um é carregado. Isso já acontece na sua instalação: `RemoveSlowMotion_P` (Better Gunplay) e `DeadEnemy_NoSlowMo_P` (Smooth Combat) substituem ambos a `CharacterDeadTable`.
- Um mod feito para uma versão antiga **reverte** silenciosamente o que o jogo mudou depois. O zip do Eve-All-in-One é de 2025-08 e o executável do jogo é de 2026-05. Por isso o diff contra o vanilla **atual** é a base de tudo, e o programa precisa sinalizar mudanças que podem ser só "tabela velha".

---

## 3. Cadeia de ferramentas (já validada pelo StellarTool na sua máquina)

> Do StellarTool aproveitamos **só os binários e as receitas de linha de comando** (extrair e empacotar). A lógica de merge, a interface e o fluxo dele **não** são reaproveitados: o merge dele trata como conflito qualquer arquivo tocado por dois mods, e os paks mesclados por ele saíram corrompidos.

As ferramentas estão em `D:\Modding\Stellar Blade\Tools\StellarTool-0.6.10\tools\`:

| Ferramenta | Uso |
|---|---|
| `retoc.exe` (+ `oo2core_9_win64.dll` na mesma pasta) | Zen ↔ legacy, empacotar e verificar |
| `repak.exe` | Paks legacy (ini, mods antigos) |
| `StellarBlade.usmap` | Mappings das propriedades unversioned |
| `UAssetGUI.exe` | CLI `tojson`/`fromjson` (usado pelo StellarTool; aqui só como referência e fallback) |
| `cue4parse.exe` | Leitura alternativa de IoStore (fallback para listagem) |

Receitas comprovadas (tiradas de `Builder/compiler/toolchain.py` e `table_compiler.py`):

```text
# Extrair asset do vanilla (ou de um mod) para legacy
retoc to-legacy -f <NomeDoAsset> --version UE4_26 <pasta_com_utoc> <saida>

# Ler/escrever com UAssetGUI (referência)
UAssetGUI tojson   <in.uasset> <out.json> VER_UE4_26 StellarBlade.usmap
UAssetGUI fromjson <in.json>   <out.uasset> StellarBlade

# Empacotar e verificar
retoc to-zen <pasta_package> <Nome>_P.utoc --version UE4_26
retoc verify <Nome>_P.utoc        # deve responder "verified"
```

Layout de staging para empacotar: `package\SB\Content\Local\Data\<Tabela>.uasset(+.uexp)`.

### Armadilhas já documentadas pelo StellarTool
- **FName novo fora do NameMap**: o `fromjson` termina com exit 0 e **não escreve nada**. Sempre verificar se o arquivo de saída existe e adicionar os nomes ao NameMap antes de salvar.
- **UAssetGUI não aceita instâncias concorrentes**: falha de forma intermitente, sem erro.
- **EffectTable é enorme**: cerca de 262 MB de JSON modificado e 435 MB de JSON vanilla. Não dá para trafegar JSON gigante; o trabalho tem de ser feito por linha.
- **Linhas novas em `ItemTable` não registram** no jogo cozinhado. Linhas novas na `EffectTable` funcionam (o próprio AiO adiciona).

---

## 4. Decisões de arquitetura

### 4.1 Stack recomendada: C# / .NET 8
- **UAssetAPI** (a biblioteca por trás do UAssetGUI) usada **direto como biblioteca**, via submódulo git ou referência de projeto. Ela carrega o `.uasset` com o usmap e expõe exports, DataTables e propriedades como objetos. Vantagens:
  - elimina o JSON intermediário de centenas de MB;
  - elimina as armadilhas do UAssetGUI (concorrência, falha silenciosa);
  - leitura e escrita usam o mesmo modelo de objetos.
- **retoc** e **repak** chamados como processo (`System.Diagnostics.Process`), com versões fixadas.
- **SQLite** como cache (snapshots do vanilla, índices de mods, resultados de diff).
- **CLI primeiro**, interface depois (Avalonia ou WPF; decidir na fase 8).

Alternativa: Python + PySide6 chamando UAssetGUI, como faz o StellarTool. Funciona, mas herda o JSON gigante e as falhas silenciosas. Só vale a pena se você quiser reaproveitar o código Python dele.

### 4.2 Regras invioláveis
1. **Nunca escrever na pasta do jogo sem confirmação explícita** do usuário, e **nunca apagar**. Na janela, a chave de um mod sem aviso nem conflito já é a confirmação (decisão 191). Desativar um mod = mover para `Paks\~mods_disabled\` com `.disabled` no nome (o padrão), renomear no lugar com `.disabled` ou compactar num zip na pasta do mod. `~mods_disabled` é exclusivamente para mods desativados: nada mais vai para lá, nem cópias de pacotes desinstalados, nem a versão anterior de um pacote reinstalado, nem cópias de segurança, nem registros. Há quatro exceções ao "nunca apagar", todas pedidas pelo usuário. A do zip: os originais só saem depois que o zip é relido e o SHA-256 de cada arquivo confere, e, ao desfazer, o zip só sai depois que cada arquivo volta, conferido. A das pastas que ficam vazias: ao instalar, saem de `~mods` as dos mods que saíram de lá, e desfazer a instalação as cria de novo; ao desfazer, saem as que ela mesma criou. Uma troca de perfil segue a mesma regra, em `~mods` e em `~mods_disabled`, e só move arquivos, fora os mods que faltavam e que o usuário mandou procurar nos downloads: esses são copiados. Uma pasta que já estava vazia, ou que tem qualquer coisa dentro, fica. A do pacote: ao desfazer, a cópia que a instalação pôs em `~mods` é apagada, e, numa reinstalação, a versão anterior também, porque reinstalar não é desativar. Nos dois casos, o usuário pode mandar antes uma cópia para uma pasta que escolher, fora do jogo, e o plano avisa quando não há outra igual em lugar nenhum, conferida pelo SHA-256. Tirar o pacote também da pasta de saída só acontece se o usuário pedir. Os mods instalados de um arquivo baixado seguem a regra do pacote ao desfazer: sai do jogo o que a instalação copiou, o arquivo baixado nunca é tocado, e o plano avisa, com a oferta da cópia, quando um arquivo mudou ou o download não existe mais. Os que uma troca de perfil copiou dos downloads também saem ao desfazê-la, mas, nesses dois casos, desfazer é recusado. A do mod que o usuário manda apagar na tela **Mods**: os arquivos dele saem do jogo de vez, depois da confirmação, e se algo falhar no meio tudo volta. Se não há outra cópia igual no arquivo baixado nem na pasta do pacote, só dá para confirmar guardando uma antes, numa pasta fora do jogo, ou aceitando a perda. As DLLs que carregam o UE4SS e o CPS e os scripts que vêm com o UE4SS não se apagam pelo programa.
2. **Nunca parsear binário de uasset à mão**: tudo passa por UAssetAPI, retoc ou repak.
3. **Round-trip fiel**: carregar e salvar sem mudanças tem de produzir bytes idênticos. Há um teste automatizado para isso.
4. **O original do mod é imutável**: edição e merge sempre geram pacotes novos.
5. **Todo pacote gerado é reprodutível**: um manifesto registra os hashes de entrada, a versão do jogo e as decisões do usuário.
6. **Nada extraído do jogo é distribuído**: o cache do vanilla fica local.

---

## 5. Modelo de domínio

```text
GameInstall     { Path, BuildId (hash de pakchunk*.utoc + exe), UsmapPath }
ModPackage      { Id, Name, Folder, Kind: Zen|LegacyPak|LogicMod|Ue4ssLua|CpsPlugin|DllProxy,
                  Files[], Hash, Enabled, SourceArchive? }
AssetEntry      { GamePath "/Game/Local/Data/EffectTable", Class (DataTable|SBShowData|Texture|...),
                  ProvidedBy: ModPackage[] }
Change          { Mod, Asset, RowKey?, FieldPath ("Effects[2].Alias"),
                  Kind: Added|Removed|Modified, VanillaValue, ModValue, Suspicion? }
ChangeGroup     { título, Changes[], tags (Traje, Combate, SlowMo, Áudio, UI…), explicação }
Conflict        { Asset, RowKey, FieldPath, Changes[] de mods diferentes com valores diferentes }
Resolution      { Conflict | Change, Escolha: ModX | Vanilla | ValorCustom | Desligado }
BuildManifest   { inputs[hash], gameBuildId, resolutions[], output[hash], data }
```

### Diff de DataTable
- As linhas são casadas por `RowName`. Linha só no mod = **Added**; linha só no vanilla = **Removed** (raro e suspeito).
- A comparação é recursiva na árvore de propriedades (struct → array → primitivo).
- **Arrays**: casados por chave natural quando houver (por exemplo `Alias`); por índice nos demais casos.
- **String com JSON embutido**: é parseada e passa pelo diff estrutural de JSON. Sem isso, o diff seria "string inteira mudou" e não serviria para nada.

### Diff de assets não-tabela (`SBShowData` etc.)
- Usa o mesmo motor de árvore de propriedades, aplicado a cada export.
- Binários (mesh, textura, material) não recebem diff de conteúdo: o programa reporta "substitui o asset X". Conflito entre dois mods = o usuário escolhe um vencedor.

### Detecção de "tabela velha" (Suspicion)
- O cache guarda **snapshots do vanilla por BuildId**. Quando o jogo atualiza, ainda existe o snapshot anterior.
- Uma mudança cujo `ModValue` é igual ao valor do **vanilla antigo** e diferente do vanilla atual é marcada como **"provável reversão de versão antiga"**.
- Sem snapshot antigo, a heurística é mais fraca: sinalizar mudanças de mods cuja data é anterior ao build atual e que tocam linhas fora do "tema" do mod (o usuário confirma).

### 5.1 Merge por valor (regra central do projeto)

**Unidade de conflito = entrada de valor**, identificada pelo caminho completo até a folha:

```text
Asset / Export / RowName / FieldPath
ex.: /Game/Local/Data/CharacterDeadTable / DataTable / Dead_Monster_EffectType_Stand / DeadSkillAlias
ex.: /Game/Local/Data/EffectTable / DataTable / P_Eve_X / Effects[Alias=SkillDamage_Melee].CalculationValue
```

Arquivo igual **nunca** é conflito por si só. Linha igual também não: dois mods podem mudar colunas diferentes da mesma linha.

Como funciona:
1. Cada mod vira uma lista de `Change`s contra o **vanilla atual** (§5). A cópia inteira da tabela some; sobra só o que o mod de fato alterou.
2. O merge parte do vanilla e aplica as listas de todos os mods.
3. Caminhos que só um mod altera são aplicados direto; caminhos alterados por mais de um mod seguem a tabela abaixo.

| Mod A | Mod B | Resultado |
|---|---|---|
| muda a entrada X | muda a entrada Y (mesma linha ou não) | **merge automático** |
| muda X para `v` | muda X para `v` | **merge automático** (mudança idêntica) |
| muda X para `v1` | muda X para `v2` | **conflito** só em X; todo o resto do arquivo é mesclado |
| adiciona a linha K | adiciona a linha K com conteúdo idêntico | **merge automático** |
| adiciona a linha K | adiciona a linha K com conteúdo diferente | merge campo a campo dentro de K (base vazia); conflito só nos campos que divergem |
| remove a linha K | muda um campo de K | **conflito** (remoção × edição) |
| remove a linha K | remove a linha K | **merge automático** |
| muda um elemento de array com chave (ex.: `Alias`) | muda outro elemento do mesmo array | **merge automático** (casamento por chave) |
| muda array **sem** chave natural | muda o mesmo array | conflito no array inteiro (fallback conservador, documentado) |
| muda um caminho dentro do JSON embutido | muda outro caminho do mesmo JSON | **merge automático**: o JSON é parseado, mesclado por caminho e reserializado |
| substitui um asset binário (mesh, textura) | substitui o mesmo asset | conflito de asset inteiro (escolher vencedor) |

Regras de serialização para não corromper:
- **JSON embutido só é reserializado se aquela string mudou**; nos demais casos a string original é mantida byte a byte. Ao reserializar, manter o estilo original (separadores, espaços, ordem das chaves).
- **FNames novos** (linhas ou aliases novos) entram no NameMap antes de salvar.
- **Lista que fecha antes da hora** (`[a],[b]` ou `[a], b]`): o jogo descarta a célula inteira (teste 6 do [roteiro](../TESTES_NO_JOGO.md)). As partes viram uma lista só antes da comparação, e a célula é comparada e mesclada por elemento, como qualquer outra. O usuário vê cada uma antes de gerar o pacote e pode pedir que elas vão como estão no mod.

**Conflitos falsos causados por tabela velha.** Se o mod A foi feito numa versão antiga do jogo, o diff dele "muda" campos que só estão desatualizados. Se o mod B muda um desses campos, aparece um conflito que não é real. Tratamento:
- a mudança de A recebe a marca de suspeita (§5);
- a sugestão padrão do conflito é a mudança **não suspeita**;
- existe uma opção global "ignorar mudanças suspeitas do mod A".

**Invariante anti-corrupção** (verificada automaticamente ao fim de todo merge e de toda edição):
1. Recarregar o pak gerado e calcular `diff(resultado, vanilla)`.
2. Esse diff tem de ser **exatamente** o conjunto de mudanças aceitas: todas as mudanças dos mods que não foram desligadas, com os conflitos resolvidos como o usuário escolheu, e **nenhuma mudança a mais**.
3. `retoc verify` retorna `verified`.
4. Se qualquer item falhar, o pak é descartado e o relatório mostra o caminho divergente. Nada é instalado.

---

## 6. Camada de explicação ("o que essa mudança faz")

1. **Catálogo de tabelas e colunas** (`knowledge/tables.yaml`): significado de cada tabela e das colunas mais usadas. Exemplos: `CharacterDeadTable` = comportamento ao morrer, `SBShowTimeScaleKey` = slow motion, `CharacterLevelTable` = escalonamento. É preenchido aos poucos, sempre a partir de diffs reais.
2. **Grafo de referências**: aliases citados dentro das colunas (`{"Alias":"..."}`, `TargetFilterAlias`, `chainEffectAlias`, `Condition/Result_*`) viram arestas. A explicação segue a cadeia. Exemplo: `CharacterTable/Player` (escudo zerado) → `BlockShieldRegenWhenShieldZero_PC` → `P_Eve_BrokenNanoSuit` → `EffectAction_AttachEquipment` com `BS_102` (Traje de Pele).
3. **Regras de tag** (`knowledge/tags.yaml`): padrões de nome que viram categorias, por exemplo `*NanoSuit*|*Suit*|Costume` → **Traje**, `*TimeScale*|*NoSlowMo*` → **SlowMo**, `*Damage*|*Stamina*|*Shield*` → **Combate**.
4. **Agrupamento**: mudanças ligadas pelo grafo formam um `ChangeGroup`, e é o grupo que o usuário liga ou desliga, não o campo solto.
5. **Descartado** em 2026-12-25: enviar um grupo, com o contexto do grafo, a um LLM para gerar a descrição. O motivo está na [F9](#f9--extras-backlog).

**Dependências ao desligar**: desligar um grupo que adiciona linhas exige reverter também os campos de *outras* linhas que apontam para elas. Caso contrário, sobra uma referência quebrada. O grafo calcula esse fecho e a interface mostra: "desligar isto também reverte: …".

---

## 7. Estrutura da solução

```text
SbModKit.sln
src/
  SbModKit.Core/        domínio, regras, manifest
  SbModKit.Toolchain/   wrappers retoc/repak, loader UAssetAPI+usmap, verificação de saída
  SbModKit.Scanner/     detecção da instalação e inventário (paks, LogicMods, UE4SS, CPS, DLLs)
  SbModKit.Cache/       SQLite: snapshots vanilla por BuildId, índice de mods, diffs
  SbModKit.Diff/        diff de property tree, diff de JSON embutido, casamento de arrays
  SbModKit.Knowledge/   catálogo de tabelas, tags, grafo de referências, agrupamento
  SbModKit.Edit/        aplicar Resolutions num asset, NameMap, gerar pak de saída
  SbModKit.Merge/       merge 3-way (vanilla, modA, modB…), detecção de conflitos
  SbModKit.Install/     mover para ~mods_disabled, instalar saída, perfis, rollback
  SbModKit.Workspace/   junta as partes; é o que a linha de comando e a interface usam
  SbModKit.Cli/         comandos (ver §8)
  SbModKit.App/         interface (fase 8)
tests/
  SbModKit.Tests/       unitários + integração com fixtures reais
  fixtures/             cópias dos mods usados como teste (gitignored se grandes)
tools/                  (gitignored) retoc, repak, oo2core, usmap + versions.json com hashes
knowledge/              tables.yaml, tags.yaml
```

---

## 8. CLI (contrato das fases)

```text
sbmod scan                         # inventário + matriz de sobreposição de assets
sbmod downloads [arquivo]          # o que há nos arquivos baixados, antes de instalar
sbmod vanilla build                # extrai e indexa o vanilla do build atual no cache
sbmod diff <mod>                   # mudanças do mod vs vanilla, agrupadas e explicadas
sbmod diff <mod> --raw             # campo a campo, sem agrupamento
sbmod conflicts                    # conflitos entre os mods ativos
sbmod edit <mod> --off <grupo>     # gera <mod>_edited_P sem aquele grupo
sbmod merge <mods…> --out ZZ_Merged_P [--resolutions res.json]
sbmod install <pacote> [--disable <mods…>]   # pede confirmação, move originais
sbmod install <arquivo baixado> [--mod <mod>…|--all]   # instala os mods de um zip, 7z ou rar
sbmod rollback <manifest>          # desfaz uma instalação
sbmod toggle [--on <mods…>] [--off <mods…>]  # liga e desliga mods, com plano e avisos
sbmod profile [save|use|undo|rename|delete]  # guarda conjuntos de mods e troca de um para outro
```

---

## 9. Fases

Cada fase só termina quando os critérios de aceite passam.

### F0 — Spike da cadeia de ferramentas (risco técnico primeiro)
- Copiar as ferramentas do StellarTool para `tools/` e registrar hashes em `versions.json`.
- Extrair a `CharacterLevelTable` vanilla com `retoc to-legacy`.
- Carregar com UAssetAPI + usmap, salvar sem mudar nada e comparar os bytes.
- Mudar um valor, salvar, rodar `to-zen` e `verify`, testar no jogo.
- **Descobrir e documentar**:
  - o comando do retoc que **lista** o conteúdo de um `.utoc` sem extrair (fallback: `to-legacy` para pasta temporária ou `cue4parse`);
  - a **ordem de prioridade** entre dois paks de `~mods` que trazem o mesmo asset (montar um teste com dois mods triviais).
- **Aceite**: round-trip idêntico; pak gerado com status `verified` e carregado pelo jogo; prioridade documentada.

### F1 — Scanner / inventário
- Detectar a instalação e o BuildId; listar todos os tipos de mod da §2.3; ler `mods.txt`, `mods.json` e `enabled.txt`.
- Para cada mod Zen/legacy: listar os assets (GamePath + classe).
- Gerar a **matriz de sobreposição**: asset → mods que o fornecem.
- **Aceite**: na sua instalação, apontar que `CharacterDeadTable` é fornecida por dois mods.

### F2 — Cache do vanilla + diff de DataTable
- Extrair e indexar as tabelas que algum mod toca, sob demanda e com cache por BuildId.
- Implementar o diff de linhas e campos, incluindo JSON embutido e arrays com chave.
- **Aceite**:
  - `diff uncapped_weapon_scaling` lista só as linhas alteradas da `CharacterLevelTable`;
  - `diff Eve-All-in-One` lista as linhas novas `P_Eve_BrokenNanoSuit`/`RestoreNanoSuit*` como **Added**;
  - o diff da `EffectTable` roda em tempo aceitável (meta: menos de 30 s a frio, menos de 2 s com cache).

### F3 — Explicação e agrupamento
- Grafo de referências, tags e catálogo inicial (as tabelas da §2.4).
- **Aceite**: o grupo da quebra de traje do AiO aparece como um item único, com tag **Traje** e a cadeia `CharacterTable/Player` → `BlockShieldRegenWhenShieldZero_PC` → … → `P_Eve_BrokenNanoSuit` (equipa `BS_102`).

### F4 — Edição de um mod
- Desligar grupos e editar valores; resolver o fecho de dependências; atualizar o NameMap; gerar `<Mod>_edited_P` e verificar.
- **Aceite**: versão do AiO **sem** a troca de traje e **com** o dano de execução, testada no jogo (quebrar o escudo não troca a roupa e as execuções mantêm o dano modificado).

### F5 — Merge por valor
- Implementar exatamente as regras da §5.1 (tabela de casos + serialização + invariante).
- Resoluções interativas na CLI ou por arquivo `res.json`. O relatório separa: mesclado automaticamente / mudança idêntica / conflito real / conflito suspeito (tabela velha).
- Saída `ZZ_Merged_P` com todos os assets mesclados **+ passthrough** dos assets que só um mod fornece.
- `install`: move os mods incluídos para `~mods_disabled` (com confirmação) e grava o manifesto.
- **Testes unitários**: um caso para cada linha da tabela da §5.1, com tabelas sintéticas pequenas.
- **Aceite**:
  - `RemoveSlowMotion_P` + `DeadEnemy_NoSlowMo_P` (mesmo arquivo, `CharacterDeadTable`): o relatório mostra quantas entradas foram mescladas automaticamente e quantos conflitos reais existem. Se não houver sobreposição de entradas, a saída tem **zero conflitos**;
  - invariante anti-corrupção passa;
  - testado no jogo: os efeitos dos dois mods funcionam ao mesmo tempo.

### F6 — Assets não-tabela
- Diff e merge de `SBShowData` (shows de skill) por export e propriedade; conflitos binários com escolha de vencedor.
- **Aceite**: diff dos mods "Smooth Combat" mostra as chaves `SBShowTimeScaleKey` alteradas.

### F7 — Atualização do jogo (rebase)
- Ao detectar um BuildId novo: novo snapshot, detecção de "tabela velha" e **re-merge** a partir dos manifestos.
- **Aceite**: simular a troca de build com dois snapshots e ver as suspeitas marcadas.

### F8 — Interface
- Tela de inventário (com a matriz), tela de diff por mod (grupos com toggles), tela de conflitos, assistente de merge e instalação.
- Escolher Avalonia ou WPF aqui, com o domínio já estável.

### F9 — Extras (backlog)
- Inspecionar zips/rars/7z de `D:\Modding\Stellar Blade\Downloads` **antes** de instalar. **Feito** ([F9_DOWNLOADS.md](F9_DOWNLOADS.md)).
  - **Aceite**: listar tudo o que há na pasta, sem instalar nem alterar nada, com um motivo claro para cada arquivo que não puder ser lido.
- Instalar os mods a partir da pasta dos downloads, a pedido do usuário. **Feito** ([F9_DOWNLOADS.md](F9_DOWNLOADS.md#instalar)), conferido pelo usuário em 2026-12-26.
  - **Aceite**: o que vai para o jogo é igual, byte a byte, ao que está no download; nada é sobrescrito; desfazer deixa a pasta do jogo como era antes.
- Perfis de mods (conjuntos ativáveis). **Feito** ([F9_PERFIS.md](F9_PERFIS.md)), conferido no jogo pelo teste 10.
  - **Aceite**: salvar o conjunto atual, trocar para outro perfil e voltar, com `~mods` idêntica ao que era, byte a byte.
- Ligar e desligar mods pela tela **Mods**. **Feito** ([F9_LIGAR.md](F9_LIGAR.md)), conferido no jogo pelo teste 12.
  - **Aceite**: desligar e religar um mod pela tela deixa `~mods` igual ao que era, byte a byte. Desde a decisão 191, a confirmação só aparece se há aviso ou conflito.
- Descrições por LLM (§6, item 5). **Descartado** por decisão do usuário, em 2026-12-25: o objetivo é juntar mods, e isto seria trabalho demais para um extra desnecessário. Nada foi programado; o desenho fica em [F9_DESCRICOES.md](F9_DESCRICOES.md), só como registro.
- Leitura de configs Lua do UE4SS para o inventário. **Feito** ([F9_UE4SS.md](F9_UE4SS.md)): as configurações e as teclas de cada mod, lidas sem executar nenhum script, a comparação com o download quando só a configuração muda e as teclas em comum.
  - **Aceite**: os 6 mods com configuração, instalados ou baixados, mostram cada configuração com nome, valor e comentário do autor; o CharacterLightControl instalado aparece como o do download com 3 configurações diferentes; e as 3 teclas que os downloads disputariam com mods ligados são apontadas.
- Editar e juntar os mods de traje que eram recusados por citar arquivos de outro mod. **Feito** ([F9_TRAJES.md](F9_TRAJES.md)), conferido no jogo pelo teste 13: a extração põe ao lado do mod os vizinhos que têm o que ele cita e descobre o nome da física que ninguém tem; a conferência relê com os mesmos vizinhos e não acusa diferença só na grafia de uma pasta; o programa avisa de que mods o pacote precisa ligados. Dos 97 mods em pak instalados, só 5 continuam recusados, com o motivo. Copiar o chunk Zen cru, sem conversão, como estava antes neste plano, foi descartado: o `pack-raw` do retoc não refaz o cabeçalho do container.
  - **Aceite**: os mods aceitos podem ser editados e juntados, com cada arquivo inteiro no pacote, e no jogo um traje editado aparece como pedido.
- Medir no jogo o que o teste 1 não cobriu, para o programa dizer qual mod vale também nesses casos: caracteres especiais e acentos, pasta cujo nome é o começo do de outra, número antes do `_P`, pak sem `_P` ou sem container, `LogicMods` contra `~mods` e arquivos do `.pak` fora do container. **Feito** pelo teste 11 ([F0_FERRAMENTAS.md](F0_FERRAMENTAS.md)).

### F10 — Idiomas
- Spec: os cenários de [Escolher o idioma](../specs/SPEC.md#escolher-o-idioma). O desenho está em [F10_IDIOMAS.md](F10_IDIOMAS.md).
- Limites: em português, as frases continuam as mesmas. Só passa a sair em português o que ainda estava em inglês, como os títulos da ajuda e os menus do botão direito. O que está gravado em disco (pastas, registros, códigos dos planos) continua como está, para valer nos dois idiomas e com o que já existe.
- [x] 1. Cenários e testes. Verificação: os testes acusam cada quebra de propósito do que eles conferem
- [x] 2. Implementação. Verificação: camada 1 da RUBRIC.md
- [x] 3. Revisão e jogo. Verificação: camadas 2 e 3
- Medida: 5 tentativas e cerca de 6 horas, em 28 e 29/12/2026. O revisor reprovou os itens 2.1, 2.6 e 2.12 na 1ª e o 2.1 na 2ª, e aprovou a 3ª. Um ajuste depois dela foi reprovado em 2.1, 2.5 e 2.6, e a 5ª passou. A suíte com o jogo passou de primeira: 1258 de 1258, nenhum pulado. Nada aqui depende do jogo aberto, e por isso não há roteiro

### F11 — A interface com a cara do jogo
- **Plano aprovado pelo usuário em 2026-12-29.** Pronta em 2026-12-31.
- Spec: os cenários de [F11_VISUAL.md](F11_VISUAL.md#cenários), que passam à [SPEC.md](../specs/SPEC.md#a-interface-com-a-cara-do-jogo) junto com os testes, no começo de cada etapa. O desenho está no mesmo documento.
- Limites: só a aparência e a navegação. O merge, a edição de assets e o que se grava na pasta do jogo não mudam. Nenhum pacote NuGet novo, e nada extraído do jogo. A `main` só recebe a fase completa.
- [x] 1. Tema: um só, o escuro, com as cores, as letras e o fundo. Verificação: camadas 1 e 2, e as imagens de todas as telas
- [x] 2. Estrutura: abas no topo, contagem, perfil, teclas e barra de título. Verificação: a mesma, em 1280 e em 960 px
- [x] 3. Telas do dia a dia, com o teclado de **Scripts e plugins**. Verificação: a mesma, e nenhuma função de hoje a menos
- [x] 4. Juntar Mods: o diagrama, a roda e o nome dos golpes. Verificação: a mesma, com os três casos reais do documento
- [x] 5. Confirmações: "Segure para…" e a dica ao apagar. Verificação: a mesma, e um clique não muda nada na pasta do jogo
- [x] 6. Jogo. Verificação: camada 3, com um roteiro na janela de verdade, no Windows
- Medida: quantas tentativas, quanto tempo e o que o revisor reprovou
  - Etapa 1: 5 tentativas, em umas 4 horas e meia de 2026-12-29, com as esperas. O revisor reprovou os itens 2.1 e 2.5 quatro vezes, e o 2.17, três
  - Etapa 2: 2 tentativas, em cerca de uma hora e meia de 2026-12-29, com as esperas. O revisor reprovou os itens 2.2 e 2.5 na 1ª e aprovou a 2ª. O teste do usuário numa cópia no Windows achou dois problemas, corrigidos no mesmo dia: sair de um campo de texto e o menu da barra de título. Ele conferiu as duas correções no Windows
  - Etapa 3: 6 tentativas, da noite de 2026-12-29 à tarde do dia seguinte, com as esperas; o usuário autorizou a 6ª. O revisor reprovou, entre outros, os itens 2.1 na 2ª e na 3ª, o 2.5 da 2ª à 4ª e o 2.17 na 2ª, na 4ª e na 5ª. Aprovou a 6ª com quatro lacunas, todas nos testes, corrigidas em seguida
  - Etapa 4: 2 tentativas, na tarde de 2026-12-30. O revisor reprovou os itens 2.1, 2.6 e 2.17 na 1ª e aprovou a 2ª. O usuário testou no Windows no dia seguinte e pediu para desfazer a seleção e as decisões, o que passou de primeira
  - Etapa 5: 1 tentativa, em 2026-12-31. O revisor aprovou de primeira, com lacunas nos itens 2.5 e 2.17, corrigidas em seguida, só nos documentos e nos testes
  - Etapa 6: 1 tentativa, em 2026-12-31. A suíte com o jogo passou de primeira: 1508 de 1508, nenhum pulado. No [teste 16](../TESTES_NO_JOGO.md#16-a-janela-nova-no-windows-f11), só a abertura saiu diferente do esperado, com no máximo 1 s entre as duas cópias, estimado de cabeça

### Pendências

O que falta conferir, e só dá para fazer com o jogo:

- **VIP Guard**, do teste 3 do [roteiro](../TESTES_NO_JOGO.md): ainda morrem em câmera lenta, sem causa conhecida. Espera o save chegar de novo à luta do final.
- **Componentes Mk2**, do teste 15: só existem no Novo Jogo+.
- **`sbmod rebase`** numa atualização de verdade. Até hoje, ela foi só simulada ([F7_ATUALIZACAO.md](F7_ATUALIZACAO.md)).

### Fase nova

Modelo para a próxima fase, que entra antes das pendências. Marque cada passo quando a verificação dele passar.

```markdown
### F12 — Nome da fase
- Spec: os cenários de docs/specs/SPEC.md que a fase atende
- Limites: só o que vale nesta fase e não está no AGENTS.md
- [ ] 1. Cenários e testes. Verificação: os testes rodam e falham por falta da implementação
- [ ] 2. Implementação. Verificação: camada 1 da RUBRIC.md
- [ ] 3. Revisão e jogo. Verificação: camadas 2 e 3
- Medida: quantas tentativas, quanto tempo e o que o revisor reprovou
```

---

## 10. Fixtures de teste (todas já existem na sua máquina)

| Fixture | Testa |
|---|---|
| `uncapped_weapon_scaling_P` (CharacterLevelTable, ~6 KB) | primeiro diff, round-trip |
| `RemoveSlowMotion_P` + `DeadEnemy_NoSlowMo_P` | primeiro conflito e primeiro merge real |
| `Eve-All-in-One-Mod_P` (EffectTable + SkillResultTable, 2,5 MB) | desempenho em tabela grande, grafo, desligar grupo |
| `NierNanoSuitMusicDisabler_P` (SoundEquipmentSetTable) | tabela pequena com tema claro (Áudio) |
| `Fast-Intro_P.pak` (DefaultGame.ini legacy) + `WB_Splash_Set` | caminho repak/ini e widget |
| `Smooth Combat - No Slow Motion/*` | `SBShowData` (F6) |
| `LogicMods/*`, `ue4ss/Mods/*`, `CPS/Plugins/*` | inventário de tipos não mescláveis |

---

## 11. Riscos e mitigação

| Risco | Mitigação |
|---|---|
| Patch do jogo muda o vanilla ou o usmap | Cache por BuildId; verificar se o usmap carrega no F0 e após cada update; rebase (F7) |
| Mod antigo reverte mudanças novas | Detecção de "tabela velha" + revisão manual |
| Prioridade de carga entre paks mal entendida | Medida no F0, nunca presumida |
| Escrita silenciosa vazia (NameMap) | Toda escrita é seguida de verificação de existência + reload + `retoc verify` |
| Linhas novas que o jogo não registra | Lista de tabelas "sem linhas novas" no catálogo (começa com `ItemTable`) |
| Merge de `SBShowData` quebrar timeline | F6 marcado como experimental; testar no jogo por skill |
| Estragar a instalação do usuário | Regra 4.2: nada se perde (só saem originais já conferidos dentro de um zip, pastas que ficaram vazias e, ao desfazer, a cópia instalada do pacote ou do mod baixado, com aviso quando ela é a única daquela versão; o pacote só sai da pasta de saída se o usuário pedir), manifesto + `rollback` |
| Pak mesclado corrompido (o problema do StellarTool) | Invariante anti-corrupção da §5.1: o pak só é instalado se `diff(resultado, vanilla)` bater exatamente com as mudanças aceitas |
| Conflitos falsos por tabela velha | Marca de suspeita + sugestão padrão para a mudança não suspeita (§5.1) |

---

## 12. Decisões em aberto

Nenhuma. As quatro que estavam aqui foram decididas durante a implementação. Os números são os das decisões em [DECISOES.md](../DECISOES.md), onde está o motivo de cada uma:

1. **Stack**: C# com UAssetAPI, em .NET 10 em vez do .NET 8 (#1).
2. **Interface**: Avalonia, que roda no Windows e no Linux/Steam Deck (#5).
3. **Merge de `SBShowData`**: entrou, na F6, por objeto e propriedade (#26 a #28), e foi conferido no jogo pelo teste 4.
4. **Nome do projeto**: SBModKit, com a linha de comando `sbmod`.

---

## 13. Regras para agentes

Estão no [AGENTS.md](../../AGENTS.md), na raiz do repositório.
