# Regras para agentes (e para quem contribui)

O plano completo está em [docs/tasks/PLANO.md](docs/tasks/PLANO.md). Estas regras valem sempre:

- Siga PLANO.md. Trabalhe fase a fase; não avance sem os critérios de aceite da fase atual.
- Merge é por VALOR (caminho Asset/Export/RowName/FieldPath), nunca por arquivo. Arquivo ou linha em comum não é conflito. Siga a tabela da §5.1.
- Todo merge/edição termina com a invariante anti-corrupção da §5.1; se falhar, não grave nem instale nada.
- Nunca escreva, mova ou apague nada em `D:\Games\Stellar Blade` sem confirmação explícita do usuário no chat, salvo nas pastas de `.claude/pastas-seguras.txt`: essas ele já autorizou. Nelas, faça sem perguntar o que a tarefa exige, sem apagar mods (§4.2 do plano), e diga o que mudou. A lista é dele: só cresce quando ele autoriza a pergunta do hook ou a edita.
- `~mods_disabled` é exclusivamente para mods desativados. Nada mais vai para lá: nem cópias de pacotes desinstalados, nem a versão anterior de um pacote reinstalado (reinstalar não é desativar), nem cópias de segurança, nem registros. Regra imutável do usuário.
- Nunca parseie bytes de .uasset/.uexp/.ucas manualmente; use UAssetAPI, retoc ou repak.
- Toda escrita de asset: adicionar FNames novos ao NameMap, salvar, verificar que o arquivo existe, recarregar, rodar `retoc verify` no pak final.
- Round-trip sem mudanças deve ser byte a byte idêntico (teste obrigatório).
- Não serialize EffectTable inteira para JSON; trabalhe por linha sobre o modelo de objetos.
- Ferramentas em tools/ com versões fixadas em tools/versions.json; não atualize sem pedir.
- Arquivos extraídos do jogo nunca vão para o git.

## Fluxo de trabalho no git

- Uma branch por fase: `feat/f<N>-<assunto>`.
- Um commit por mudança relevante, em [Conventional Commits](https://www.conventionalcommits.org/pt-br/).
- Ao concluir a fase, merge na `main` (`--no-ff`) antes de começar a próxima.
