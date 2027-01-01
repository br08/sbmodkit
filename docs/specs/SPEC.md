# O que construir e por quê

O que o SBModKit deve fazer, do ponto de vista de quem usa. O como está no [PLANO.md](../tasks/PLANO.md) e nos documentos das partes. Se os dois se contradisserem, pare e pergunte ao usuário.

## Problema

Um mod de tabela do Stellar Blade não traz só o que muda: traz a tabela inteira, copiada da versão do jogo em que foi feito. Daí vêm três problemas:

1. **Dois mods da mesma tabela se anulam.** O jogo usa a tabela de um e ignora a do outro, sem avisar.
2. **Um mod antigo desfaz atualizações do jogo.** O que mudou depois dele volta a ser como era.
3. **Não dá para saber o que um mod faz**, nem ficar só com uma parte dele.

O caso que deu origem ao projeto é o `Eve-All-in-One-Mod_P`: ele muda o dano das execuções e também troca o traje da EVE quando o escudo zera. O usuário queria o dano sem a troca de traje.

## Objetivo

Quem joga no PC consegue fazer os mods que já tem funcionarem juntos, saber o que cada um muda e voltar atrás quando quiser. O uso é pessoal: não é uma ferramenta para distribuir pacotes.

## Fora do escopo

- Juntar malhas, texturas, materiais e sons por dentro. Quando dois mods trocam o mesmo, o usuário escolhe um.
- Editar, juntar, ligar ou desligar LogicMods, scripts do UE4SS e plugins do CPS. Eles aparecem no inventário e podem ser instalados de um download ou apagados.
- Instalar as DLLs carregadoras, que mudam como o jogo inteiro abre.
- Descrições escritas por um LLM, descartadas pelo usuário em 2026-12-25.

## Critérios de aceite

Cada cenário cita o teste que o confere. Quando há também um teste com o jogo aberto, o número é o do [roteiro](../TESTES_NO_JOGO.md).

### Juntar mods

Detalhes em [F5_MERGE.md](../tasks/F5_MERGE.md), [F6_SHOWS.md](../tasks/F6_SHOWS.md) e [F9_TRAJES.md](../tasks/F9_TRAJES.md).

**Cenário: dois mods da mesma tabela**

- Dado dois mods que mudam entradas diferentes da mesma tabela
- Quando o usuário os junta
- Então o pacote tem as mudanças dos dois, sem nenhum conflito
- Teste: `MergeTests.Dois_mods_da_CharacterDeadTable_se_juntam_sem_nenhum_conflito`; no jogo, 3 e 14

**Cenário: dois mods mudam o mesmo valor**

- Dado dois mods que dão valores diferentes à mesma entrada
- Quando o usuário os junta
- Então só essa entrada é um conflito, e ele escolhe o valor de um dos mods, o do jogo ou outro; o resto se junta sozinho
- Teste: `ChangeMergerTests.Valores_diferentes_na_mesma_entrada_sao_conflito_so_nela`

**Cenário: golpes e tabela no mesmo pacote**

- Dado dois mods que mudam a câmera lenta de golpes diferentes e um terceiro que muda uma tabela
- Quando o usuário os junta
- Então as mudanças dos três vão para um pacote só, sem nenhum conflito
- Teste: `ShowModTests.Merge_de_shows_e_tabela_num_pacote_so`; no jogo, 4

**Cenário: traje que usa arquivos de outro mod**

- Dado um mod de traje que usa arquivos de outro mod
- Quando o usuário o edita ou junta
- Então o traje vai inteiro para o pacote, e o usuário vê de que mods ele precisa ligados
- Teste: `NeighborTests.Com_o_vizinho_ao_lado_o_import_tem_nome_e_o_asset_sai_inteiro` e `PackageNeedsTests.Precisa_de_quem_traz_o_que_o_pacote_usa_e_nao_traz`; no jogo, 13

**Cenário: o pacote não saiu como pedido**

- Dado um pacote pronto que, ao ser relido, difere do que foi aceito
- Quando ele é conferido
- Então nada é gravado, e o usuário vê onde está a diferença
- Teste: `NeighborTests.O_pacote_novo_e_relido_com_os_mesmos_vizinhos` e `ChangeCheckTests.Mudanca_que_ninguem_pediu_e_apontada`

### Editar um mod

Detalhes em [F4_EDICAO.md](../tasks/F4_EDICAO.md).

**Cenário: ficar só com uma parte do mod**

- Dado o `Eve-All-in-One-Mod_P`
- Quando o usuário desliga a troca de traje
- Então o pacote novo tem o dano das execuções, sem a troca de traje nem nada que a cite, e o mod original continua como estava
- Teste: `EditTests.All_in_One_sem_a_troca_de_traje_e_com_o_dano_de_execucao`; no jogo, 2

### Entender um mod

Detalhes em [F2_DIFF.md](../tasks/F2_DIFF.md), [F3_EXPLICACAO.md](../tasks/F3_EXPLICACAO.md), [F6_SHOWS.md](../tasks/F6_SHOWS.md) e [F9_UE4SS.md](../tasks/F9_UE4SS.md).

**Cenário: só o que o mod muda**

- Dado um mod que traz uma tabela inteira
- Quando o usuário o compara com o jogo
- Então aparecem só as linhas e os valores que ele muda
- Teste: `ModDifferTests.Uncapped_lista_apenas_as_linhas_alteradas`

**Cenário: uma mudança espalhada por várias linhas**

- Dado um mod que troca o traje da EVE com várias linhas ligadas entre si
- Quando o usuário vê o que ele muda
- Então elas formam um grupo só, com título, explicado desde o escudo zerado até o nome do traje
- Teste: `GroupingTests.Troca_de_traje_do_All_in_One_e_um_grupo_so_com_a_cadeia_explicada`

**Cenário: câmera lenta dos golpes**

- Dado um mod que tira a câmera lenta de alguns golpes
- Quando o usuário o compara com o jogo
- Então cada câmera lenta que ele muda aparece num grupo próprio
- Teste: `ShowModTests.Diff_dos_mods_Smooth_Combat_mostra_as_chaves_de_camera_lenta`

**Cenário: configuração de um script**

- Dado um script do UE4SS com configurações e teclas
- Quando o usuário o abre na lista de mods
- Então ele vê cada configuração com o valor, as teclas e que outro script ligado usa a mesma tecla
- Teste: `GameScannerTests.Mods_do_ue4ss_saem_com_a_configuracao_e_as_teclas` e `ScreenTests.Script_com_configuracao_e_tecla_em_comum`

### Saber que mod vale

Detalhes em [F1_INVENTARIO.md](../tasks/F1_INVENTARIO.md) e [F0_FERRAMENTAS.md](../tasks/F0_FERRAMENTAS.md).

**Cenário: vários mods com o mesmo arquivo**

- Dado vários mods ligados que trazem o mesmo arquivo
- Quando o usuário vê a lista
- Então ela aponta o mesmo que o jogo usa
- Teste: `LoadOrderTests.Da_o_mesmo_vencedor_do_teste_1_no_jogo`; no jogo, 1 e 11

**Cenário: mod sem efeito**

- Dado um mod que perde para outros em todos os arquivos que traz
- Quando o usuário vê a lista
- Então ela diz que ele não tem efeito e que mods valem no lugar dele
- Teste: `LoadOrderTests.Conta_os_arquivos_em_que_vale_outro_mod`

### Atualizações do jogo

Detalhes em [F7_ATUALIZACAO.md](../tasks/F7_ATUALIZACAO.md). Os dois cenários dependem da cópia das tabelas da versão antiga, guardada na máquina do usuário. Sem ela, só as linhas que faltam no mod são reconhecidas.

**Cenário: mod feito para uma versão antiga**

- Dado um mod com valores de uma versão antiga do jogo
- Quando ele é comparado com a versão atual
- Então o que só desfaz a atualização é marcado como suspeito, com a data da versão antiga
- Teste: `StaleMarkerTests.Com_o_snapshot_antigo_o_que_so_desfaz_a_atualizacao_e_marcado`

**Cenário: pacote gerado antes de uma atualização**

- Dado um pacote gerado antes de o jogo ser atualizado
- Quando o usuário o refaz
- Então ele mantém o que os mods mudam e não desfaz a atualização
- Teste: `RebaseTests.Merge_feito_na_versao_antiga_e_refeito_sem_desfazer_a_atualizacao`

### Mexer na pasta do jogo e voltar atrás

Detalhes em [F5_MERGE.md](../tasks/F5_MERGE.md), [F8_INTERFACE.md](../tasks/F8_INTERFACE.md), [F9_DOWNLOADS.md](../tasks/F9_DOWNLOADS.md), [F9_PERFIS.md](../tasks/F9_PERFIS.md) e [F9_LIGAR.md](../tasks/F9_LIGAR.md).

**Cenário: sem confirmação**

- Dado o plano do que vai mudar, na janela ou na linha de comando, menos o de [ligar ou desligar um mod na hora](#mexer-na-pasta-do-jogo-e-voltar-atrás)
- Quando o usuário não o confirma
- Então nada muda
- Teste: `InstallScreenTests.Agora_nao_fecha_sem_tocar_em_nada` e `ConfirmationTests.Sem_terminal_e_sem_codigo_nada_e_confirmado`

**Cenário: jogo aberto**

- Dado o jogo aberto
- Quando o usuário confirma uma mudança
- Então nada muda, e um aviso pede para fechar o jogo e confirmar de novo
- Teste: `InstallScreenTests.Com_o_jogo_aberto_avisa_e_nao_instala_nem_desfaz` e `ConfirmationTests.Com_o_jogo_aberto_pergunta_de_novo_e_olha_outra_vez`

**Cenário: desfazer uma instalação**

- Dado um pacote ou um download instalado
- Quando o usuário desfaz a instalação
- Então a pasta do jogo volta a ser o que era, arquivo por arquivo
- Teste: `InstallerTests.Instalar_tira_a_pasta_que_o_mod_deixou_vazia_e_desfazer_a_devolve` e `DownloadInstallTests.Instalar_e_desfazer_deixa_o_jogo_como_era`

**Cenário: falha ou queda no meio**

- Dado uma mudança que falha ou é interrompida no meio
- Quando ela é desfeita, na hora em caso de falha e pelo usuário em caso de queda
- Então tudo volta ao lugar
- Teste: `DownloadInstallTests.Uma_falha_no_meio_devolve_tudo_ao_lugar` e `SwitchTests.Em_qualquer_instalacao_a_volta_a_falha_e_a_interrupcao_deixam_tudo_como_era`

**Cenário: a única cópia**

- Dado uma versão de um pacote que só existe na pasta do jogo
- Quando o usuário vai substituí-la ou desfazer a instalação dela
- Então ele é avisado antes de confirmar e pode guardar uma cópia
- Teste: `InstallerTests.Reinstalar_avisa_quando_a_versao_anterior_e_a_unica_e_desfazer_diz_que_ela_nao_volta`, `InstallerTests.Reinstalar_pode_mandar_a_versao_anterior_para_uma_pasta_e_desfazer_a_traz_de_volta` e `InstallScreenTests.Desfazer_avisa_quando_a_versao_instalada_nao_existe_em_outro_lugar_e_pode_guardar_uma_copia`

**Cenário: trocar de conjunto de mods**

- Dado um perfil com os mods ligados agora
- Quando o usuário troca para outro perfil e volta
- Então a pasta dos mods fica idêntica à de antes, byte a byte
- Teste: `SwitchTests.Salvar_trocar_e_voltar_deixa_mods_identica_byte_a_byte`; no jogo, 10

**Cenário: perfil com mods que faltam**

- Dado um perfil com um mod que não está mais no jogo, mas está nos downloads
- Quando o usuário troca para esse perfil e aceita que ele seja procurado
- Então o mod entra no lugar que o perfil guardou, e desfazer a troca o tira do jogo sem tocar no arquivo baixado
- Teste: `ProfilesScreenTests.Faltando_mods_a_janela_pergunta_se_procura_nos_downloads_e_troca_com_os_achados` e `SwitchDownloadTests.O_mod_achado_entra_no_lugar_que_o_perfil_guardou_e_desfazer_o_tira_do_jogo`

**Cenário: desligar e ligar um mod**

- Dado um mod ligado em `~mods`
- Quando o usuário o desliga e liga de novo
- Então a pasta dos mods fica idêntica à de antes, byte a byte
- Teste: `ToggleTests.Desligar_e_religar_deixa_mods_identica_byte_a_byte`; no jogo, 12

**Cenário: ligar e desligar na hora**

- Dado um mod sem conflito com outro que o jogo carrega e sem nada a avisar, na janela
- Quando o usuário muda a chave dele
- Então ele é ligado ou desligado sem confirmação, um recado diz o que mudou, e a mudança pode ser desfeita como as outras
- Teste: `ToggleScreenTests.Sem_aviso_nem_conflito_a_chave_muda_o_mod_na_hora`

**Cenário: a tela livre depois da mudança na hora**

- Dado um mod ligado ou desligado na hora
- Quando a pasta já foi lida de novo, e a contagem do topo ainda não
- Então a tela já aceita outra mudança, e o topo se acerta em seguida. O andamento só aparece se a mudança passar de meio segundo, e até lá nada na tela recebe cliques
- Teste: `ToggleScreenTests.O_topo_e_lido_depois_da_mudanca_sem_segurar_a_tela` e `ToggleScreenTests.O_andamento_so_aparece_se_a_mudanca_demora`

**Cenário: ligar ou desligar com aviso ou conflito**

- Dado um mod de que outros dependem, que precisa de um desligado, que não pôde ser lido ou que traz, com outro conteúdo, um arquivo de outro que o jogo carrega
- Quando o usuário muda a chave dele
- Então nada muda até ele ver o plano e segurar o botão
- Teste: `ToggleScreenTests.Os_avisos_aparecem_antes_de_confirmar_e_desfazer_fica_na_tela_de_perfis`, `ToggleScreenTests.Arquivos_em_comum_desliga_o_mod_que_vale`, `ToggleScreenTests.Ligar_contra_um_mod_que_o_jogo_ainda_carrega_pede_confirmacao`, `ToggleAdvisorTests.Desligar_tem_conflito_so_com_outro_carregado_de_conteudo_diferente`, `ToggleAdvisorTests.Duas_versoes_no_mesmo_lugar_das_duas_pastas_tem_conflito` e `ToggleAdvisorTests.Desligar_um_mod_que_nao_pode_ser_lido_avisa`

**Cenário: a mudança na hora que não dá certo**

- Dado o jogo aberto, ou uma falha no meio
- Quando o usuário muda a chave de um mod que não pede confirmação
- Então tudo fica como estava, a chave volta, e um recado no alto diz por quê
- Teste: `ToggleScreenTests.Sem_confirmacao_o_jogo_aberto_tambem_impede_a_mudanca` e `ToggleScreenTests.Sem_confirmacao_uma_falha_no_meio_devolve_tudo_e_a_chave`

**Cenário: desfazer uma junção**

- Dado um pacote ligado, feito de mods que estão desligados
- Quando o usuário desfaz a junção
- Então o pacote é desligado, e os mods voltam a valer, cada um no lugar em que estava
- Teste: `UnmergeTests.Os_mods_originais_voltam_e_o_pacote_fica_desligado`

**Cenário: apagar um mod**

- Dado um mod de que não há outra cópia
- Quando o usuário manda apagá-lo
- Então só dá para confirmar depois de guardar uma cópia ou de aceitar a perda, e só saem os arquivos desse mod
- Teste: `DeleteScreenTests.Sem_outra_copia_so_apaga_depois_de_aceitar_a_perda`, `DeleteScreenTests.Guardar_uma_copia_antes_de_apagar` e `DeleteTests.Planejar_nao_toca_em_nada_e_apagar_tira_so_o_mod_e_a_pasta_dele`

### Iniciar o jogo

Detalhes em [F8_INTERFACE.md](../tasks/F8_INTERFACE.md#em-volta-das-telas).

**Cenário: iniciar o jogo pela janela**

- Dado qualquer tela, com o Stellar Blade fechado
- Quando o usuário clica em **Iniciar o jogo**, no rodapé
- Então o `SB.exe` da pasta do jogo abre, nada muda nela, e até o jogo aparecer o botão não abre um segundo
- Teste: `StartGameScreenTests.O_botao_abre_o_jogo_em_qualquer_tela_sem_mudar_nada_nele` e `GameProcessTests.Abre_um_arquivo_na_pasta_dele`

**Cenário: o jogo já aberto**

- Dado o Stellar Blade aberto
- Quando o usuário clica em **Iniciar o jogo**
- Então nenhum outro abre, e um recado diz que ele já está aberto
- Teste: `StartGameScreenTests.Com_o_jogo_aberto_nao_abre_outro`

**Cenário: iniciar por outro arquivo**

- Dado um `.bat` do usuário, que faz algo antes de abrir o jogo
- Quando ele o escolhe no botão da pasta, ao lado
- Então é esse arquivo que **Iniciar o jogo** abre, também das próximas vezes em que a janela abrir. Escolher o `SB.exe` do jogo volta ao padrão
- Teste: `StartGameScreenTests.Da_para_escolher_outro_arquivo_e_voltar_ao_do_jogo`, `StartGameScreenTests.A_escolha_guardada_vale_ao_abrir_a_janela` e `SharedRecordTests.O_que_inicia_o_jogo_e_guardado_sem_mexer_no_resto`

**Cenário: o jogo não abre**

- Dado um arquivo que não existe mais, ou que o Windows não deixa abrir
- Quando o usuário clica em **Iniciar o jogo**
- Então a janela diz qual é o arquivo e por que ele não abriu
- Teste: `StartGameScreenTests.Se_nao_abre_a_janela_diz_por_que_e_o_botao_volta`, `GameProcessTests.Um_arquivo_que_nao_existe_diz_qual_e` e `GameProcessTests.Um_arquivo_que_o_sistema_nao_abre_diz_qual_e_e_por_que`

**Cenário: o jogo não aparece**

- Dado um arquivo que abre, mas não inicia o jogo
- Quando passam 30 segundos
- Então o botão volta a valer, e o recado de que o jogo está abrindo some
- Teste: `StartGameScreenTests.Se_o_jogo_nunca_aparece_o_botao_volta_a_valer`

### Olhar os downloads

Detalhes em [F9_DOWNLOADS.md](../tasks/F9_DOWNLOADS.md).

**Cenário: ver antes de instalar**

- Dado uma pasta com mods em zip, 7z e rar
- Quando o usuário abre a lista de downloads
- Então ele vê os mods de cada arquivo, e nada é instalado nem alterado
- Teste: `DownloadScannerTests.Le_os_mods_de_cada_formato_sem_mexer_na_pasta`; no jogo, 9

**Cenário: download estragado**

- Dado um arquivo incompleto no meio de outros bons
- Quando o usuário abre a lista de downloads
- Então o arquivo aparece com o motivo, e os outros são lidos normalmente
- Teste: `DownloadScannerTests.O_que_nao_da_para_ler_diz_o_motivo_e_nao_atrapalha_os_outros`

### Escolher o idioma

Detalhes em [F10_IDIOMAS.md](../tasks/F10_IDIOMAS.md). O programa fala inglês e português do Brasil, e outros idiomas entram depois. Ficam de fora descobrir o idioma do sistema, traduzir a documentação e traduzir o que não é do programa: o que vem dos mods, como nomes de arquivo e comentários dos autores, e os erros do .NET, do Windows e das ferramentas.

**Cenário: primeira vez**

- Dado que nenhum idioma foi escolhido
- Quando o usuário abre a janela ou usa o `sbmod`
- Então tudo aparece em inglês, sem nenhum texto em português
- Teste: `LanguageScreenTests.Sem_escolha_as_telas_aparecem_em_ingles` e `LanguageCommandTests.Sem_escolha_o_sbmod_fala_ingles`

**Cenário: trocar de idioma na janela**

- Dado um mod aberto, com grupos desligados e um valor trocado, ou uma junção em revisão
- Quando o usuário escolhe outro idioma
- Então todas as telas passam a ele na hora, com o que estava aberto e escolhido, e o recado dado ao abrir a janela também, se ainda está no alto. A escolha vale para a próxima vez e para o `sbmod`
- Teste: `LanguageScreenTests.Trocar_de_idioma_muda_todas_as_telas_na_hora`, `LanguageScreenTests.Trocar_de_idioma_mantem_a_edicao_em_andamento`, `LanguageScreenTests.Trocar_de_idioma_mantem_a_juncao_em_revisao`, `LanguageScreenTests.O_recado_da_abertura_passa_ao_idioma_escolhido` e `LanguageSettingTests.A_escolha_fica_guardada_e_vale_para_a_janela_e_para_o_sbmod`

**Cenário: escolha que não dá para guardar**

- Dado um `settings.json` que não dá para ler, ou a variável `SBMODKIT_LANGUAGE` com outro idioma
- Quando o usuário escolhe um idioma na janela, tenha o jogo sido encontrado ou não
- Então a janela passa a ele até fechar, e diz que a escolha não vale para a próxima vez, por quê e o que fazer. Se ela não pôde ser guardada, isso continua no recado mesmo que a releitura das telas seja cancelada ou dê erro
- Teste: `LanguageScreenTests.Se_a_escolha_nao_pode_ser_guardada_ela_vale_ate_fechar_e_o_motivo_e_dito`, `LanguageScreenTests.O_motivo_de_a_escolha_nao_ser_guardada_continua_se_a_releitura_para_no_meio`, `LanguageScreenTests.O_que_ha_de_errado_com_as_traducoes_e_dito_ao_abrir`, `LanguageScreenTests.Sem_o_jogo_o_motivo_de_a_escolha_nao_ser_guardada_tambem_e_dito` e `LanguageScreenTests.Sem_o_jogo_o_que_ha_de_errado_com_as_traducoes_tambem_e_dito`

**Cenário: trocar de idioma na linha de comando**

- Dado o `sbmod` em inglês
- Quando o usuário roda `sbmod language pt-BR`
- Então os comandos seguintes e a ajuda deles aparecem em português
- Teste: `LanguageCommandTests.Escolher_o_idioma_vale_para_os_comandos_seguintes`

**Cenário: textos e nomes do jogo**

- Dado um mod que muda um golpe, um inimigo ou um item com nome no jogo
- Quando o usuário o abre em cada idioma
- Então o nome aparece como o jogo o escreve naquele idioma
- Teste: `GameTextLanguageTests.Os_nomes_do_jogo_seguem_o_idioma_escolhido`

**Cenário: idioma novo**

- Dado um arquivo novo em `translations/`, com os textos em outro idioma
- Quando o programa abre
- Então esse idioma aparece na lista, sem mudança no código, e o texto que faltar nele, ou estiver vazio, aparece em inglês. A palavra que confirma uma mudança no jogo nunca fica vazia
- Teste: `LanguagesTests.Um_arquivo_novo_vira_um_idioma_e_o_que_falta_nele_sai_em_ingles`, `LanguagesTests.O_que_esta_vazio_conta_como_falta_e_sai_em_ingles` e `LanguageCommandTests.Com_o_sim_vazio_na_traducao_o_Enter_continua_a_desistir`

**Cenário: tradução estragada**

- Dado um arquivo de tradução que não dá para ler, que sumiu ou que tem um número ou uma cor errados num texto
- Quando o programa abre
- Então ele abre, o que não dá para usar aparece em inglês, e o que há de errado é dito no idioma em uso
- Teste: `LanguagesTests.Um_arquivo_estragado_nao_impede_de_abrir_e_o_motivo_e_dito`, `LanguagesTests.Um_texto_com_o_numero_errado_sai_em_ingles_e_o_motivo_e_dito`, `LanguagesTests.Um_texto_com_a_cor_errada_sai_em_ingles_e_o_motivo_e_dito`, `LanguageSettingTests.Um_idioma_que_nao_ha_mais_vira_ingles_e_o_motivo_e_dito_ate_escolher_outro` e `LanguageScreenTests.O_que_ha_de_errado_com_as_traducoes_e_dito_ao_abrir`

**Cenário: texto esquecido ou que não cabe**

- Dado um texto novo no programa, ou uma tradução nova
- Quando falta a tradução em um dos idiomas, quando uma frase é escrita fora das funções de tradução, ou quando o texto sai cortado numa tela, no tamanho em que a janela abre
- Então um teste falha e diz qual é o texto e onde ele está
- Teste: `TranslationTests.Todo_texto_tem_traducao_em_todos_os_idiomas`, `TranslationTests.Nenhuma_frase_do_codigo_fica_fora_da_traducao` e `LanguageScreenTests.Nenhum_texto_sai_cortado`

## Feature nova

Uma ideia começa em `scratch/`. Quando o usuário decide construí-la, ela ganha aqui, antes do código, o problema que resolve, o que fica de fora e os cenários. Os passos vão para o plano, no modelo de [fase nova](../tasks/PLANO.md#fase-nova).

Escreva cada cenário junto com o teste dele, que no começo falha. O `DocumentationTests` reprova um cenário que não cita um teste existente.

### A interface com a cara do jogo

Aprovada pelo usuário em 2026-12-29 e em andamento. As regras, as etapas e os cenários estão em [F11_VISUAL.md](../tasks/F11_VISUAL.md). Os cenários vieram para cá com os testes deles, etapa por etapa.

**Problema.** A janela funciona, mas parece um programa de escritório ao lado do jogo. E decidir os conflitos de uma junção é percorrer uma lista de endereços técnicos, sem ver quantos faltam em cada tabela nem de que golpe cada um trata.

**O que se quer.** A janela com o visual do menu do Stellar Blade, um tema só, o escuro, e os conflitos numa roda como a das Habilidades. Antes de mudar a pasta do jogo, segura-se o botão, em vez de clicar.

**Fica de fora:**

- Mudar o que a janela faz: as regras do merge, os planos, as confirmações e os registros continuam iguais. O `sbmod` não muda.
- O tema claro e a escolha de cores.
- Imagens, letras ou sons extraídos do jogo.
- Uso com controle.
- Uma lista de conflitos ao lado da roda.

**Cenário: um tema só**

- Dado o Windows no tema claro
- Quando a janela abre
- Então todas as telas aparecem no tema escuro
- Teste: `ThemeTests.O_tema_e_sempre_o_escuro`

**Cenário: dá para ler tudo**

- Dado cada par de texto e fundo da interface
- Quando o contraste é medido
- Então nenhum fica abaixo de 4,5 para 1, nem de 3 para 1 em ícones e contornos
- Teste: `ThemeTests.Todo_texto_tem_contraste_com_o_fundo`, `ThemeTests.Todo_texto_tem_contraste_em_qualquer_posicao_da_rolagem`, `ThemeTests.Todo_texto_selecionado_tem_contraste`, `ThemeTests.Cada_peca_tem_contraste_em_cada_estado`, `ThemeTests.O_que_abre_por_cima_tambem_tem_contraste`, `ThemeTests.Toda_barra_tem_contraste` e `ThemeTests.O_contorno_do_teclado_aparece_e_nao_cobre_nada`

**Cenário: letras embutidas**

- Dado um computador sem as letras instaladas
- Quando a janela abre em português
- Então ela usa as que vêm no executável, com todos os acentos: Rajdhani no texto, Michroma no nome da janela e na versão do jogo e Saira Extra Condensed SemiBold nos números. Número é uma contagem ou uma data que aparece sozinha (quantos mods estão ligados, no topo; quantas mudanças um grupo tem; quantos downloads há em cada filtro; quantos arquivos um conjunto tem em comum; os números de um pacote, com a versão do jogo; quantos mods um perfil tem; e, na troca para ele, quantos estão ligados e quantos ficariam) e o valor de uma mudança que é um número: na árvore de um mod, também na das células consertadas, e nas opções de um conflito, em **Juntar Mods**. Uma contagem no meio de uma frase e o que se digita num campo continuam na letra do texto. A licença de cada uma está na pasta publicada
- Teste: `ThemeTests.Cada_texto_sai_na_letra_do_lugar_dele` e `ThemeTests.As_letras_vem_na_janela_com_a_licenca`

**Cenário: passar de aba pelo teclado**

- Dado a tela **Mods** aberta, com um mod escolhido
- Quando o usuário aperta E e depois Q
- Então a janela vai a **Downloads** e volta, com o mesmo mod escolhido. Depois da última aba vem a primeira
- Teste: `NavigationScreenTests.Q_e_E_passam_de_aba`

**Cenário: digitar não troca de aba**

- Dado um campo de texto em uso, uma lista aberta, uma confirmação aberta, algo em andamento ou o jogo não encontrado
- Quando o usuário aperta Q, E, F2 ou F5
- Então a letra vai para o campo, e nada mais acontece. Numa confirmação, Esc é o **Agora não**
- Teste: `NavigationScreenTests.As_teclas_nao_valem_onde_atrapalham`

**Cenário: sair de um campo de texto**

- Dado um campo de texto em uso, como a busca
- Quando o usuário clica em outro lugar da janela, mesmo vazio, ou na barra de título com o botão direito, ou aperta Esc
- Então o cursor sai do campo, e Q e E voltam a trocar de aba. Um clique dentro do campo ou no menu dele, como em **Colar**, não o tira dali. Na revisão de uma junção, só o Esc seguinte volta à escolha dos mods
- Teste: `NavigationScreenTests.Sai_se_do_campo_com_um_clique_fora_dele_ou_com_Esc`

**Cenário: as teclas da tela aberta**

- Dado cada tela, e a revisão de uma junção
- Quando o usuário aperta uma tecla que o rodapé mostra, ou clica nela
- Então as duas fazem o mesmo: F5 lê de novo, F2 abre o nome do que está aberto, em **Mods**, em **Pacotes** e em **Perfis**, e Esc volta à escolha dos mods
- Teste: `NavigationScreenTests.O_rodape_mostra_as_teclas_da_tela_e_cada_uma_e_um_botao`

**Cenário: quantos mods estão ligados**

- Dado 88 mods em pak ligados de 144, no conjunto de um perfil
- Quando um deles é desligado
- Então o topo passa a 87 de 144 e a "conjunto não guardado". Com o mod de volta, volta a dizer o perfil; se falta um mod dele, "com diferenças"
- Teste: `NavigationScreenTests.O_topo_diz_quantos_estao_ligados_e_o_perfil` e `NavigationScreenTests.Guardar_o_conjunto_antes_de_trocar_muda_o_perfil_do_topo`

**Cenário: o topo não diz um número velho**

- Dado a contagem no topo
- Quando o usuário aperta F5, e a leitura falha ou é cancelada
- Então a contagem some, e volta com a próxima leitura que der certo
- Teste: `NavigationScreenTests.Uma_leitura_que_nao_termina_tira_a_contagem_do_topo`

**Cenário: o topo não atrasa a troca de aba**

- Dado que ler os perfis leva de um a dois segundos
- Quando o usuário passa pelas abas, sem que nada tenha mudado
- Então o topo não os lê de novo. Depois de uma mudança ou de F5, ele os lê uma vez
- Teste: `NavigationScreenTests.O_topo_le_os_perfis_uma_vez_por_mudanca`

**Cenário: algo pede atenção noutra tela**

- Dado um pacote feito para uma versão anterior do jogo, ou uma instalação que parou no meio
- Quando a janela abre em **Mods**
- Então a aba da tela em que se resolve isso tem um ponto laranja, e a dica e o nome dela para o leitor de tela dizem o que é
- Teste: `NavigationScreenTests.Um_ponto_marca_a_aba_que_pede_atencao` e `AppearanceTests.O_topo_tem_a_tela_aberta_em_branco_e_a_atencao_em_laranja`

**Cenário: um pacote já refeito**

- Dado um pacote instalado, de uma versão anterior do jogo, e outra cópia dele, mais nova, na pasta dos pacotes
- Quando a janela abre
- Então, se a mais nova é da versão atual, nem o recado da abertura nem o ponto da aba **Pacotes** contam o pacote, e a tela oferece **Instalar…**. Se ela também é antiga, os dois o contam uma vez só, e a tela oferece **Refazer**
- Teste: `PackagesScreenTests.Um_pacote_ja_refeito_nao_pede_atencao`

**Cenário: janela pequena**

- Dado a janela com 1280 × 820 ou com 960 × 600, em inglês ou em português
- Quando cada tela é aberta
- Então as seis abas aparecem inteiras, e nenhum texto sai cortado. Faltando largura, some o perfil e depois a barrinha
- Teste: `LanguageScreenTests.Nenhum_texto_sai_cortado` e `NavigationScreenTests.Em_janela_estreita_o_perfil_sai_antes_da_barrinha_e_as_abas_ficam`

**Cenário: abrir outro mod**

- Dado um mod aberto e rolado até o fim
- Quando o usuário aperta F2, ou escolhe outro mod
- Então o campo do nome aparece à vista, e o outro mod abre do começo
- Teste: `NavigationScreenTests.Outro_mod_abre_no_comeco_e_F2_mostra_o_campo_do_nome`

**Cenário: a barra de título**

- Dado a janela com uma confirmação aberta
- Quando o usuário usa a barra de título
- Então minimizar, maximizar, restaurar e fechar funcionam, e o Windows reconhece onde se arrasta. Com arquivos sendo movidos, fechar não fecha
- Teste: `NavigationScreenTests.A_barra_de_titulo_e_da_janela_e_fica_por_cima_de_tudo`

**Cenário: o menu da barra de título**

- Dado a janela aberta
- Quando o usuário clica uma vez com o botão direito na barra de título
- Então o Windows abre o menu da janela, com **Mover** e **Fechar**
- Teste: `NavigationScreenTests.O_botao_direito_na_barra_de_titulo_nao_prende_o_mouse`, que confere o que faltava para o menu abrir. O menu em si só se vê no Windows

**Cenário: o que um grupo faz, ao lado da lista**

- Dado um mod aberto numa janela larga
- Quando o usuário clica num grupo de mudanças
- Então o que ele faz aparece ao lado da lista, um grupo por vez, e a linha dele fica marcada. Numa janela estreita, ele abre dentro da própria lista, e vários podem ficar abertos
- Teste: `NavigationScreenTests.O_grupo_escolhido_abre_ao_lado_e_na_janela_estreita_dentro_da_lista` e `AppearanceTests.So_o_grupo_mostrado_ao_lado_e_um_cartao_azul_com_uma_seta`, que lê a marca

**Cenário: abrir outro grupo**

- Dado um grupo de mudanças ao lado da lista, rolado até o fim
- Quando o usuário clica em outro
- Então o outro abre do começo. Clicado de novo, o mesmo grupo fica onde está
- Teste: `NavigationScreenTests.Outro_grupo_abre_no_comeco`

**Cenário: abrir outro item da lista**

- Dado um download, um conjunto de **Arquivos em Comum**, um pacote ou um perfil aberto ao lado da lista, rolado até o fim
- Quando o usuário escolhe outro na lista
- Então o outro abre do começo
- Teste: `NavigationScreenTests.Outro_item_da_lista_abre_no_comeco`

**Cenário: as teclas de um script no desenho**

- Dado um script ligado com três teclas, uma delas também usada por outro mod ligado
- Quando o usuário o escolhe
- Então o teclado marca as três, com a disputada em laranja, e a lista embaixo diz de quem é cada uma
- Teste: `KeyboardScreenTests.O_teclado_mostra_as_teclas_e_a_disputada`

**Cenário: a tecla ao lado da configuração**

- Dado um script com um `.ini` em que duas seções têm uma tecla com o mesmo nome
- Quando o usuário o escolhe
- Então cada uma tem ao lado a tecla dela, desenhada com os modificadores, e uma configuração que não é uma tecla não tem nada
- Teste: `KeyboardScreenTests.Cada_configuracao_que_e_uma_tecla_a_tem_ao_lado`

**Cenário: tecla que não está no desenho**

- Dado um script que usa um botão do mouse
- Quando o usuário o escolhe
- Então a lista mostra o botão, e a tela diz que ele não está no desenho
- Teste: `KeyboardScreenTests.Tecla_fora_do_desenho_aparece_na_lista`

**Cenário: script sem teclas**

- Dado um script sem nenhuma tecla
- Quando o usuário o escolhe
- Então o teclado não aparece
- Teste: `KeyboardScreenTests.Sem_teclas_nao_ha_teclado`

**Cenário: script que só escolhe as teclas ao rodar**

- Dado um script em que não dá para ler quais são as teclas, porque ele as escolhe ao rodar
- Quando o usuário o escolhe
- Então aparece só a lista, que diz isso, sem o desenho e sem uma contagem
- Teste: `KeyboardScreenTests.Teclas_que_o_script_escolhe_ao_rodar_aparecem_so_na_lista`

**Cenário: quem vale hoje, no desenho**

- Dado três mods que trazem os mesmos dois arquivos
- Quando o usuário escolhe o conjunto em **Arquivos em Comum**
- Então o que vale hoje aparece no alto, ligado aos dois arquivos, e os outros aparecem como "não vale". Ao lado, a tela diz qual passa a valer se ele for desligado
- Teste: `SharedScreenTests.O_desenho_mostra_quem_vale` e `AppearanceTests.O_desenho_separa_quem_vale_dos_arquivos_e_de_quem_nao_vale`, que lê as cores e as linhas

**Cenário: não dá para saber quem vale**

- Dado dois mods com o mesmo arquivo e nomes que nenhum teste no jogo comparou
- Quando o usuário escolhe o conjunto
- Então nenhum fica no alto, e os dois aparecem como "não dá para saber"
- Teste: `SharedScreenTests.Sem_saber_quem_vale_o_desenho_nao_escolhe_um`

**Cenário: mais do que cabe no desenho**

- Dado nove mods que trazem os mesmos oito arquivos
- Quando o usuário escolhe o conjunto
- Então o desenho mostra seis de cada, diz "e mais 3 mods" e "e mais 2 arquivos", e nada fica em cima de nada
- Teste: `SharedScreenTests.O_que_nao_cabe_no_desenho_vira_uma_contagem`

**Cenário: os conjuntos em partes**

- Dado conjuntos que dá para juntar, outros só com mods de uma página do Nexus e outros com mods de páginas diferentes
- Quando a tela abre
- Então a lista tem uma parte para os que dá para juntar, uma para cada página, com o nome dela, e uma para os outros, nessa ordem, com o primeiro conjunto já aberto. Lida de novo, ela continua no mesmo
- Teste: `SharedScreenTests.A_lista_junta_os_conjuntos_da_mesma_pagina`

**Cenário: os filtros dos downloads**

- Dado downloads em situações diferentes
- Quando o usuário abre **Downloads** numa janela larga
- Então cada filtro aparece ao lado da lista, com quantos downloads ele deixa, e um clique o escolhe. Numa janela estreita, eles ficam numa lista que abre
- Teste: `DownloadsScreenTests.Cada_filtro_diz_quantos_downloads_deixa` e `AppearanceTests.Cada_outra_escolha_tem_uma_marca_branca`, que lê a marca do escolhido

**Cenário: o que já está instalado num download**

- Dado um download com cinco mods, um deles já instalado
- Quando o usuário o escolhe
- Então o que já está no jogo tem uma marca no lugar da caixa de marcar, e o título da lista diz "1 de 5 instalado". Num download com um mod só, não há caixa nem marca
- Teste: `DownloadsScreenTests.O_mod_que_ja_esta_instalado_tem_uma_marca_no_lugar_da_caixa`

**Cenário: o tipo de cada mod na lista**

- Dado mods de tabelas, de aparência e scripts, um deles desligado, um renomeado e um que é uma junção
- Quando o usuário olha a lista de **Mods**
- Então o desenho de cada um é o do tipo dele, e a linha embaixo do nome diz se está desligado e o nome do arquivo ou, sem ele, o tipo. A junção tem a etiqueta dela
- Teste: `ModsScreenTests.Cada_linha_da_lista_diz_o_tipo_do_mod_e_a_situacao`, `AppearanceTests.Um_mod_desligado_tem_o_hexagono_avermelhado_e_o_nome_apagado` e `AppearanceTests.Cada_etiqueta_da_lista_tem_a_cor_do_que_diz`, que leem as cores

**Cenário: o pacote escolhido**

- Dado um pacote instalado no lugar de dois mods, um que continua desligado e outro que foi apagado depois
- Quando o usuário abre **Pacotes**
- Então o pacote que mudou por último aparece ao lado da lista, com quantas mudanças ele traz, quantas suspeitas foram ignoradas, a versão do jogo e como está cada mod de que é feito. Lida de novo, a tela continua no mesmo pacote
- Teste: `PackagesScreenTests.O_pacote_escolhido_diz_de_que_e_feito_e_o_que_desfazer_faria`

**Cenário: o que desfazer uma instalação faria**

- Dado um pacote instalado
- Quando o usuário o escolhe
- Então a tela diz o que sai do jogo e o que volta a ele, pelas regras do plano de desfazer, sem prometer a volta de um mod que já não existe. De um pacote desligado, diz que é preciso ligá-lo antes. O plano exato continua sendo o da confirmação
- Teste: `PackagesScreenTests.O_que_desfazer_faria_depende_de_como_o_pacote_esta`, que confere a tela e a confirmação, e `PackagesScreenTests.O_pacote_so_sai_na_tela_se_o_plano_o_tira`, que compara a tela com o plano

**Cenário: um mod que saiu e já não está onde a instalação o deixou**

- Dado um pacote que tirou um mod, movido, renomeado no lugar ou compactado em zip
- Quando esse mod, ou o zip dele, é apagado, trocado, posto de volta à mão ou levado para outra pasta, ou quando outro arquivo ocupa o lugar dele
- Então a tela só diz "volta ao jogo" se o plano o traria de volta. Senão, diz se ele já está no jogo, se continua desligado ou se não está mais lá. Com o lugar ocupado, diz por que não dá para desfazer, com a frase do próprio plano
- Teste: `PackagesScreenTests.O_mod_que_saiu_so_volta_na_tela_se_o_plano_o_traz_de_volta`

**Cenário: um pacote que desfazer não tira do jogo**

- Dado um pacote reinstalado, com ou sem uma cópia da versão anterior, ou levado para outra pasta à mão, ou um download com um dos mods levado para outra pasta
- Quando o usuário o escolhe em **Pacotes**
- Então a tela diz "sai do jogo" só do que o plano apagaria, e "volta à versão anterior" só se há uma cópia dela. Se nada está onde a instalação deixou, diz que não há o que desfazer
- Teste: `PackagesScreenTests.O_pacote_so_sai_na_tela_se_o_plano_o_tira` e `PackagesScreenTests.Um_mod_do_download_levado_para_outra_pasta_nao_sai_ao_desfazer`

**Cenário: instalar de novo depois de desfazer**

- Dado um pacote instalado, com outra versão dele na pasta dos pacotes ou feito para outra versão do jogo
- Quando o usuário o escolhe
- Então a tela não diz que dá para instalá-lo de novo. Ela só diz isso se a pasta tem a mesma versão, e se ela serve para o jogo de agora
- Teste: `PackagesScreenTests.O_pacote_so_pode_ser_instalado_de_novo_se_a_pasta_ainda_tem_essa_versao`

**Cenário: os números de um pacote**

- Dado um pacote que muda só tabelas, só shows de skill ou os dois, ou que copia arquivos inteiros de um mod ou de vários
- Quando o usuário o escolhe
- Então a tela diz quantas são tabelas e quantos são shows, sem chamar um show de tabela, e só fala em vários mods se os arquivos vieram de mais de um
- Teste: `PackagesScreenTests.Os_numeros_do_pacote_distinguem_os_shows_das_tabelas` e `PackagesScreenTests.Os_arquivos_copiados_so_sao_de_varios_mods_se_vieram_de_mais_de_um`

**Cenário: desfazer um download com vários mods**

- Dado um download instalado com dois mods, e um deles apagado ou desligado depois
- Quando o usuário o escolhe em **Pacotes**
- Então cada mod é visto à parte. O apagado aparece como "não está mais no jogo", e só o outro sai ao desfazer. Com um desligado, nenhum aparece como o que sai, porque o plano recusaria, e a tela diz qual é preciso ligar antes
- Teste: `PackagesScreenTests.Desfazer_um_download_de_varios_mods_olha_um_por_um`

**Cenário: o nome de um pacote, na própria tela**

- Dado um pacote escolhido em **Pacotes**
- Quando o usuário aperta F2 e escreve outro nome
- Então ele passa a aparecer com esse nome, e o do arquivo não muda. Um download não tem essa tecla
- Teste: `PackagesScreenTests.F2_muda_o_nome_do_pacote_escolhido_e_um_download_nao_tem_essa_tecla`

**Cenário: o perfil escolhido**

- Dado o perfil Trajes, guardado com 11 mods, e outro conjunto ligado agora, de 3
- Quando o usuário o escolhe em **Perfis**
- Então a tela mostra "3 → 11", os mods que entram, os que saem, os que mudam de lugar e os que foram atualizados, até sete de cada e a conta do resto, e diz se o conjunto de agora está guardado. Lida de novo, ela continua no mesmo perfil
- Teste: `ProfilesScreenTests.O_perfil_escolhido_diz_o_que_a_troca_faria` e `ProfilesScreenTests.Cada_parte_do_que_a_troca_faria_mostra_ate_sete_mods`

**Cenário: dois cliques num perfil**

- Dado um perfil da lista que não está em uso
- Quando o usuário clica duas vezes nele
- Então abre a mesma confirmação do botão **Trocar…**, ou a pergunta sobre os mods que faltam. No que está em uso e completo, nada acontece
- Teste: `ProfilesScreenTests.Dois_cliques_num_perfil_abrem_a_troca_para_ele` e `ProfilesScreenTests.No_perfil_em_uso_da_para_procurar_depois_o_que_ficou_faltando`

**Cenário: o nome de um perfil pelo teclado**

- Dado um perfil escolhido
- Quando o usuário aperta F2, escreve outro nome e aperta Enter
- Então o perfil muda de nome e continua escolhido. Com Esc, nada muda
- Teste: `ProfilesScreenTests.F2_muda_o_nome_do_perfil_escolhido`

**Cenário: nome comprido**

- Dado um mod, um download, um pacote ou um perfil com um nome que não cabe numa linha
- Quando o usuário o abre, em 1280 ou em 960 px de largura
- Então o nome quebra em linhas, dentro da janela, sem passar por cima da chave, dos botões ou da lista. Em **Mods** e em **Pacotes**, o lápis fica logo ao lado dele. Em **Downloads**, ele tem a largura toda, porque os botões ficam no rodapé
- Teste: `ToggleScreenTests.Os_botoes_do_mod_cabem_na_janela_mais_estreita`, `DownloadsScreenTests.Um_nome_comprido_quebra_em_linhas_no_cabecalho`, `PackagesScreenTests.Um_nome_comprido_nao_passa_por_cima_do_botao` e `ProfilesScreenTests.Um_nome_comprido_nao_passa_por_cima_dos_botoes`

**Cenário: o diagrama antes de comparar**

- Dado três mods marcados em **Juntar Mods**, dois deles na mesma tabela
- Quando o usuário olha o desenho ao lado da lista
- Então ele mostra cada mod ligado às tabelas em que mexe e destaca a que os dois disputam, sem extrair nem gravar nada
- Teste: `DiagramScreenTests.O_diagrama_mostra_os_mods_e_as_tabelas`

**Cenário: mods demais para o diagrama**

- Dado nove mods marcados
- Quando o diagrama é desenhado
- Então ele mostra seis e diz "e mais 3"
- Teste: `DiagramScreenTests.O_que_nao_cabe_vira_uma_contagem`

**Cenário: desfazer a seleção dos mods**

- Dado dois mods marcados em **Juntar Mods**, um deles fora do que a busca acha
- Quando o usuário clica em **Desfazer seleção**
- Então os dois são desmarcados, continuam na lista, o desenho some, e **Comparar** fica bloqueado. Sem nenhum mod marcado, o botão não aparece
- Teste: `DiagramScreenTests.Desfazer_a_selecao_desmarca_todos`

**Cenário: decidir na roda**

- Dado uma junção com 8 conflitos em 2 tabelas
- Quando o usuário decide todos, só com o mouse ou só com o teclado
- Então cada hexágono muda de desenho e de tamanho ao ser decidido, a contagem chega a 8 de 8, e **Gerar pacote** é liberado
- Teste: `WheelScreenTests.Decidir_todos_libera_o_pacote` e `WheelScreenTests.Os_botoes_ao_lado_trocam_de_roda`; com mods de verdade, `RealScreenTests.Os_casos_reais_se_decidem_na_roda`

**Cenário: ir ao que falta**

- Dado um conflito sem decisão em outra roda
- Quando o usuário aperta N
- Então a janela passa a essa roda, com ele escolhido
- Teste: `WheelScreenTests.N_vai_ao_proximo_sem_decisao`

**Cenário: tabela com muitos conflitos**

- Dado uma tabela com 30 conflitos
- Quando a roda é montada
- Então eles se dividem em três rodas de até 12, nenhum fica de fora nem repetido, e os hexágonos não se sobrepõem
- Teste: `WheelLayoutTests.Muitos_conflitos_viram_varias_rodas`

**Cenário: arquivos inteiros e nenhum conflito**

- Dado uma junção em que só há arquivos inteiros em disputa, e outra sem nenhum conflito
- Quando cada uma é comparada
- Então a primeira tem a roda "Arquivos inteiros", e a segunda diz "Nenhum conflito", com o pacote liberado
- Teste: `WheelScreenTests.Arquivos_inteiros_e_nenhum_conflito`

**Cenário: as decisões ficam**

- Dado três conflitos decididos, um deles com um valor digitado
- Quando o usuário troca de roda, de tela e de idioma, e depois refaz a comparação
- Então os três continuam decididos, com os mesmos valores
- Teste: `WheelScreenTests.As_decisoes_ficam`

**Cenário: limpar uma decisão**

- Dado todos os conflitos decididos
- Quando o usuário aperta 0, ou clica em **Limpar decisão**, num deles
- Então só ele volta a ficar sem decisão, com o hexágono de antes e sem o valor que tenha sido digitado, e **Gerar pacote** é bloqueado. Num conflito sem nenhuma opção marcada, o botão não aparece, e a tecla não faz nada
- Teste: `WheelScreenTests.Limpar_uma_decisao_so_mexe_nela`

**Cenário: limpar as decisões**

- Dado conflitos decididos em mais de uma roda
- Quando o usuário clica em **Limpar decisões**
- Então todos voltam a ficar sem decisão, o conflito aberto continua aberto, e comparar de novo os mesmos mods não traz as decisões de volta
- Teste: `WheelScreenTests.Limpar_as_decisoes_deixa_todos_por_decidir`

**Cenário: outra junção que não chega a ser comparada**

- Dado uma revisão aberta, com uma decisão tomada
- Quando o usuário manda juntar outros mods, e a comparação falha ou é cancelada
- Então a revisão de antes continua inteira, com a decisão, e o pacote só é liberado com todos os conflitos dela decididos
- Teste: `WheelScreenTests.Uma_comparacao_que_nao_termina_deixa_a_revisao_como_estava`

**Cenário: a roda no leitor de tela**

- Dado uma roda com conflitos
- Quando o leitor de tela passa por um hexágono
- Então ele recebe o nome do conflito e se já foi decidido, também depois de uma decisão
- Teste: `WheelScreenTests.O_leitor_de_tela_diz_o_nome_e_a_situacao_de_cada_conflito`

**Cenário: o nome do golpe**

- Dado um conflito numa linha que `moves.yaml` conhece, e outro numa que não conhece
- Quando a roda os mostra
- Então o primeiro leva o nome do golpe no idioma da janela, o segundo leva o nome da linha, e os dois mostram o endereço técnico
- Teste: `WheelScreenTests.O_conflito_aberto_diz_o_golpe_do_que_se_trata_e_o_endereco` e `MoveNamesTests.O_conflito_leva_o_nome_do_golpe`; com o jogo, `MoveNamesTests.Cada_nome_esta_nos_textos_do_jogo`

**Cenário: digitar outro valor pelo teclado**

- Dado um conflito de um valor simples
- Quando o usuário aperta o número de **Outro valor**
- Então o cursor vai para o campo, e os números seguintes são digitados nele, sem escolher outra opção
- Teste: `WheelScreenTests.O_numero_de_outro_valor_leva_o_cursor_ao_campo`

**Cenário: decidir o que falta de uma vez**

- Dado três conflitos, um deles com um lado sugerido
- Quando o usuário aceita as sugestões e depois manda usar um dos mods nos que faltam
- Então o que já estava decidido fica como estava, e os outros levam a versão do mod
- Teste: `WheelScreenTests.Os_botoes_decidem_o_que_falta_de_uma_vez`

**Cenário: a roda numa janela pequena**

- Dado a janela com 960 × 600
- Quando os conflitos são abertos
- Então a roda encolhe até 340 px, sem sair da janela, a próxima some da borda, e o botão que leva a ela continua
- Teste: `WheelScreenTests.Numa_janela_pequena_a_roda_encolhe_e_a_proxima_some`

**Cenário: segurar até o fim**

- Dado uma confirmação de instalação
- Quando o usuário segura o botão por 1 segundo, com o mouse ou com Enter
- Então a instalação acontece uma vez só, mesmo que ele continue segurando
- Teste: `HoldButtonTests.Segurar_ate_o_fim_confirma_uma_vez`

**Cenário: soltar antes**

- Dado o anel pela metade
- Quando o usuário solta, sai de cima do botão, troca de janela, passa o teclado a outro lugar ou muda uma opção do plano
- Então nada é gravado, e o anel volta ao começo
- Teste: `HoldButtonTests.Soltar_antes_nao_faz_nada`

**Cenário: jogo aberto antes de segurar**

- Dado uma confirmação que muda a pasta do jogo
- Quando o Stellar Blade está aberto, ou é aberto com ela na tela
- Então ela diz para fechá-lo antes de confirmar, sem o usuário segurar nada, e o aviso some sozinho quando ele fecha
- Teste: `HoldButtonTests.O_aviso_do_jogo_aberto_aparece_e_some_sozinho` e `HoldButtonTests.Com_o_jogo_aberto_nada_muda`

**Cenário: jogo aberto ao confirmar**

- Dado o Stellar Blade aberto
- Quando o anel se completa
- Então nada muda na pasta do jogo, e a janela diz para fechá-lo e confirmar de novo
- Teste: `HoldButtonTests.Com_o_jogo_aberto_nada_muda`

**Cenário: um clique não basta**

- Dado cada confirmação que muda a pasta do jogo
- Quando o usuário só clica no botão
- Então nada é gravado
- Teste: `HoldButtonTests.Um_clique_nao_confirma_nada`

**Cenário: leitor de tela**

- Dado um leitor de tela, que não tem como segurar
- Quando ele aciona o botão
- Então a confirmação acontece
- Teste: `HoldButtonTests.O_leitor_de_tela_confirma_direto`

**Cenário: era só para desligar**

- Dado a janela de apagar um mod ligado
- Quando o usuário usa a chave **Ligado** da dica
- Então ela fecha sem apagar nada, e o mod é desligado, com a confirmação só se há aviso ou conflito
- Teste: `DeleteScreenTests.A_dica_leva_a_desligar`

**Cenário: o que não tem volta**

- Dado as confirmações da janela
- Quando cada uma abre
- Então só o botão de apagar é vermelho, e, enquanto falta escolher o que fazer com a única cópia, ele tem um cadeado no lugar do anel
- Teste: `HoldButtonTests.So_o_botao_de_apagar_e_vermelho_e_o_bloqueado_tem_um_cadeado`
