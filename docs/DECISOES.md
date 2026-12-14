# Decisões e divergências em relação ao plano

Registro do que foi decidido durante a implementação e do que mudou em relação ao [PLANO.md](PLANO.md).

| # | Fase | Decisão | Motivo |
|---|---|---|---|
| 1 | F0 | **.NET 10** em vez de .NET 8 | O UAssetAPI só compila para `net10.0` desde maio de 2026, e o suporte ao .NET 8 terminou em novembro de 2026. A versão fixada do UAssetAPI também corrige a cópia profunda de arrays, da qual o merge depende. |
| 2 | F0 | Um projeto a mais, `SbModKit.Workspace` | A CLI e a interface usam a mesma orquestração. Sem ele, o código seria duplicado entre as duas. |
| 3 | F0 | Um comando a mais, `sbmod lab` | Gera os paks dos testes que dependem do jogo. Não instala nada. |
| 4 | F0 | Os testes no jogo não bloqueiam as fases | Decisão do usuário. As fases seguem com testes automatizados, e os paks e o [roteiro](TESTES-NO-JOGO.md) ficam prontos para conferência. |
| 5 | F8 | Interface em **Avalonia** | Decisão do usuário: roda no Windows e no Linux/Steam Deck. |
| 6 | F1 | A idade do jogo vem da **data de compilação** gravada no executável | A data do arquivo em disco muda a cada cópia ou download. O executável instalado é um arquivo de 2026-05-08, mas foi compilado em 2025-09-12. A §2.5 do plano usava a data do arquivo. |
| 7 | F1 | A idade de um mod vem do **arquivo baixado**, não da pasta `~mods` | Em `~mods` a data é a da instalação. O nome que o Nexus dá ao download traz a data de publicação; sem ele, vale a data do conteúdo do zip. |
| 8 | F1 | O hash de um mod Zen é calculado a partir do `.utoc` | O `.utoc` já guarda o hash de cada chunk. Ler os `.ucas` inteiros a cada varredura custaria centenas de MB. |
| 9 | F2 | Array de valores simples é **um valor só**, salvo os listados em `knowledge/arrays.yaml` | A §5 pede para casar arrays por chave natural. Nos arrays sem chave, as tabelas do jogo usam colunas paralelas, em que a posição tem significado. Comparar por elemento só é seguro onde a ordem não importa; essas 124 colunas estão listadas uma a uma. |
| 10 | F2 | Objetos com a mesma chave no mesmo array são numerados (`[Alias=X#2]`) | O jogo tem células com o mesmo `Alias` duas vezes. Os elementos idênticos são casados primeiro, e os restantes, pela ordem. |
| 11 | F2 | O diff compara por dentro só DataTables | Os demais assets contam como arquivo inteiro até a F6. |
| 12 | F3 | A cadeia da troca de traje do All-in-One **não é a que o plano descreve** | O critério de aceite fala em `ShieldBreak → … → EquipDefaultNanoSuit`, mas `TR_Player_EquipDefaultNanoSuit` é um efeito da sala de treino do jogo, em que o mod não mexe. A cadeia real é: `CharacterTable/Player` (escudo zerado) → `BlockShieldRegenWhenShieldZero_PC` → `P_Eve_BrokenNanoSuit` → `EffectAction_AttachEquipment` com `BS_102`. É ela que o teste de aceite confere. |
| 13 | F3 | O grafo de citações cobre **todas** as tabelas, e não só as do mod | O gatilho da troca de traje está na `CharacterTable`, em que o mod não mexe. O grafo é montado uma vez por build e fica no cache. |
| 14 | F3 | Os nomes em português saem dos textos traduzidos da instalação do usuário | `BS_102` não diz nada a quem joga; "Traje de Pele", sim. O arquivo `.locres` tem leitor próprio porque nem o UAssetAPI, nem o retoc, nem o repak o leem. A regra que proíbe ler binários à mão trata de assets (`.uasset`, `.uexp`, `.ucas`), e estes textos só enfeitam a explicação. |
| 15 | F3 | Um arquivo de conhecimento a mais, `knowledge/groups.yaml` | Dá título em português aos grupos e junta mudanças soltas com o mesmo propósito. Sem ele, o CombatOverhaul tinha 46 grupos; com ele, tem 13. |
| 16 | F4 | Uma tabela editada é sempre **a do jogo com as mudanças aceitas**, nunca a do mod com partes desfeitas | É o mesmo caminho do merge (§5.1, "o merge parte do vanilla"). Assim, o que o mod tem de antigo não vai de carona, e há um só código para conferir. |
| 17 | F4 | Os comandos aceitam o caminho de um mod que não está instalado | Estava no backlog (F9) para inspecionar zips antes de instalar. Foi antecipado, só para zip, porque dá para editar um mod sem passar por `~mods` e os testes não dependem do que está instalado. |
| 18 | F4 | Mudanças numa lista com chave repetida são ligadas e desligadas juntas | O número que distingue os repetidos sai da comparação da lista inteira. Com só parte delas, o resultado pode ser descrito de outro jeito, e a conferência final o recusaria. |
| 19 | F4 | Um asset que importa arquivos de outro mod não é copiado | O retoc só dá nome a imports de pacotes que ele vê. Empacotar de novo sem isso grava um import quebrado. É melhor recusar do que gerar um traje que falha no jogo. |
| 20 | F4 | Um asset copiado é conferido pelo conteúdo, e não pelos bytes do `.uasset` | O retoc refaz o cabeçalho e pode acrescentar nomes e imports no fim. O `.uexp` e os dados de textura e malha têm de ser idênticos, e tudo do cabeçalho original tem de continuar no mesmo índice. |
