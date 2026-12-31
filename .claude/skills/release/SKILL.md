---
name: release
description: Prepara e publica uma versão do SBModKit no GitHub, com número, notas em inglês, zip conferido, tag e release, e uma parada para o OK do usuário antes de qualquer coisa ir para a main. No fim, atualiza a cópia que ele usa no Windows. Use quando pedirem para preparar, fechar, lançar ou publicar uma versão ou um release. Não é para atualizar só essa cópia, sem uma versão nova, que é o scripts/publicar.py.
---

# Release

O release sai da `main` do GitHub e só termina quando o zip baixado de lá é igual ao que foi conferido aqui.

**Nada vai para a `main` nem para o GitHub antes do OK do passo 3.** Um release publicado já pode ter sido baixado: trocar o zip, mover a tag ou apagar qualquer um deles também só com o OK do usuário.

## Antes

1. Trabalhe na pasta principal do repositório, sem nada por commitar. Numa worktree faltam os binários de `tools/`.
2. Se o usuário não disse o número, nem aceitou o que foi sugerido depois do último merge, proponha: com novidades, sobe o Y; só com correções, o Z.
3. Nos comandos abaixo, `$V` é a versão nova (`X.Y.Z`), `$A` a última publicada, `$N` o arquivo `scratch/NOTAS_X_Y_Z.md` e `$T` uma pasta vazia no scratchpad da sessão. O shell não os guarda de uma chamada para outra: defina-os em cada uma.
4. Commit, merge, tag e push vão com `git`; o resto, com `command git`. No shell do usuário, `git` é uma função que traz o nome, o e-mail e a credencial dele, mas devolve 0 mesmo quando falha: depois dela, veja o resultado em vez de encadear com `&&`.

## 1. Branch da versão

```bash
command git fetch --tags origin
command git rev-parse main origin/main
command git ls-remote origin "refs/tags/v$V"
```

As duas `main` têm de ser iguais, e a tag não pode existir. Se a daqui está atrás, avance com `git merge --ff-only origin/main`. Se ela tem commits que o GitHub não tem, mostre-os e pergunte: podem ser de outra sessão.

```bash
command git switch -c "chore/versao-$V" main
sed -i "s#<Version>.*</Version>#<Version>$V</Version>#" Directory.Build.props
command git diff
command git grep -nF "$A" -- ':!external'
```

O diff deve ter só essa linha. Se o número antigo aparece em outro lugar, veja se ele também muda. Depois, compile com `dotnet build`, rode a seção **Sem o jogo** da skill `suite` e faça o commit `chore: versão X.Y.Z`.

## 2. Notas

Em inglês, em `$N`, para quem joga e baixa o programa. O modelo é o release anterior, e a lista do que mudou sai dos commits:

```bash
gh release view "v$A" --json body --jq .body
command git log --no-merges --format='%h %s' "v$A..main" -- src knowledge translations scripts tools external Directory.Packages.props
command git diff "v$A" main -- tools/versions.json
```

- **Seções:** `New`, `Changed`, `Fixed` e `Installing`, sem as que ficarem vazias. O que passar a ir para a internet tem seção própria.
- **Fica de fora** o que o usuário do programa não percebe, os documentos internos, os problemas do jogo ou de outros mods e o defeito que nasceu e foi corrigido depois da versão anterior.
- **Rótulo de tela** vai em inglês, como a janela mostra a quem nunca escolheu o idioma. Confira em `src/SbModKit.App` se ele ainda é esse.
- **`Installing`** diz o nome do zip novo, os quatro arquivos que vêm do StellarTool e o que quem atualiza mantém. Se o `versions.json` mudou, os da versão anterior não servem mais: diga isso.

## 3. Ensaio e OK

Gere o zip com o comando do passo 5, em `$T/ensaio`, com o commit da branch. Um problema nele tem de aparecer antes do merge.

Mostre ao usuário as notas, o resultado dos testes, o que mudou na lista do zip e se a suíte completa já passou com este código; se não souber, diga que não sabe. Termine com uma pergunta só, que cite as três ações: enviar a branch ao GitHub com um PR, juntá-la na `main` por ele e criar lá a tag e o release com essas notas.

O OK vale para essas notas e esse código. Se depois dele o arquivo das notas mudar ou a `main` do GitHub andar, mostre a diferença e pergunte de novo.

## 4. PR e testes do GitHub

```bash
command git fetch origin
command git rev-parse main origin/main
```

Se as duas `main` ainda são iguais, abra o PR da versão, com as notas no corpo:

```bash
command git log --oneline "origin/main..chore/versao-$V"
git push -u origin "chore/versao-$V"
gh pr create --base main --head "chore/versao-$V" --title "chore: versão $V" --body-file "$N"
```

O log deve mostrar só o commit da versão. Se for assim, chame os testes, que não rodam sozinhos, e espere em segundo plano. Levam de 8 a 14 minutos:

```bash
H=$(command git rev-parse "chore/versao-$V")
gh workflow run testes.yml --ref "chore/versao-$V" -f titulo="chore: versão $V"
for i in $(seq 75); do
  sleep 20
  R=$(gh run list --commit "$H" --event workflow_dispatch --limit 1 --json status,conclusion,url --jq '.[] | "\(.status) \(.conclusion) \(.url)"' 2>/dev/null)
  case "$R" in completed*) break;; esac
done
echo "$R"; case "$R" in "completed success "*) ;; *) false;; esac
```

Só `completed success` serve para o merge.

- **Vazio ou ainda em andamento:** repita só a espera, sem chamar os testes de novo; pode ter sido a rede.
- **`failure`:** nada foi juntado nem publicado. Se nenhum job começou, a cota de minutos acabou: conte ao usuário e pergunte se ele quer esperar ou seguir sem esses testes. Se um teste falhou, feche o PR, corrija numa branch nova, a partir da `main`, e refaça a da versão depois do merge dela. O OK é pedido de novo.
- **`cancelled`:** alguém cancelou a rodada. Descubra por quê antes de repeti-la com `gh run rerun <número no fim da url>`.

## 5. Merge e zip final

Se a `main` do GitHub andou durante os testes, pare: vale o que diz o passo 3. Se não, junte pelo PR e traga a `main` para cá:

```bash
P=$(gh pr view "chore/versao-$V" --json number --jq .number)
gh pr merge "$P" --squash --subject "chore: versão $V (#$P)" --body ""
command git fetch origin
command git log --oneline main..origin/main
command git diff --stat "chore/versao-$V" origin/main
command git switch main
command git merge --ff-only origin/main
```

O log deve mostrar um commit só, e o `diff`, nada: é o que garante que a `main` ficou igual ao que os testes viram. Se não for assim, pare e conte ao usuário.

Gere o zip:

```bash
C=$(command git rev-parse HEAD); D="$T/final/SBModKit-$V-win-x64"
[ -z "$(command git status --porcelain)" ] \
  && python3 scripts/publicar.py --destino "$D" \
  && python3 .claude/skills/release/zipar.py "$D" "$C" "out/SBModKit-$A-win-x64.zip"
```

- Se ele para sem dizer nada, há algo por commitar, que entraria no programa sem estar no commit. Um arquivo novo em `src/` já basta.
- Se falta o zip da versão anterior em `out/`, baixe-o: `gh release download "v$A" -D out`.
- Cada arquivo a mais ou a menos na lista precisa de uma explicação, como um pacote novo em `Directory.Packages.props`. Sem ela, pare.
- Guarde o SHA-256 e não gere o zip de novo: ele leva as datas dos arquivos, e o SHA-256 seria outro.

## 6. Tag e release

O título é `SBModKit X.Y`, ou `SBModKit X.Y.Z` quando o Z não é 0, para não repetir o da versão anterior.

```bash
git tag -a "v$V" -m "SBModKit X.Y" "$C"
git push origin "refs/tags/v$V"
[ "$(command git ls-remote origin "refs/tags/v$V^{}" | cut -f1)" = "$C" ] \
  && gh release create "v$V" "$T/final/SBModKit-$V-win-x64.zip" --verify-tag --title "SBModKit X.Y" --notes-file "$N"
```

O release só é criado se a tag anotada já está no GitHub, no commit da versão. Se ele falhar no meio, veja com `gh release list` se ficou um rascunho antes de repetir; a tag já está certa.

## 7. Conferência

```bash
gh release download "v$V" -D "$T/baixado"
sha256sum "$T/final/SBModKit-$V-win-x64.zip" "$T/baixado/SBModKit-$V-win-x64.zip"
gh release view "v$V" --json body --jq .body | tr -d '\r' | diff -B "$N" -
gh api "repos/{owner}/{repo}/contents/README.md?ref=v$V" -H "Accept: application/vnd.github.raw" | cmp - <(command git show "$C:README.md")
gh release list --limit 3
```

Os dois SHA-256 têm de ser o do passo 5, o `diff` e o `cmp` não mostram nada, e a versão nova aparece como `Latest`. Se algo não bater, conte ao usuário antes de mexer, e deixe o passo 8 para depois.

## 8. A cópia no Windows

É a que o usuário abre no dia a dia, e ele já autorizou atualizá-la depois de cada release. Com a pasta principal ainda no commit da versão:

```bash
W="/mnt/d/Modding/Stellar Blade/Tools/SBModKit-win-x64"
[ "$(command git rev-parse HEAD)" = "$C" ] && [ -z "$(command git status --porcelain)" ] \
  && python3 scripts/publicar.py --destino "$W" \
  && grep -aqF "$V+$C" "$W/SbModKit.dll" && echo "atualizada para $V"
```

Só `atualizada para` serve. A versão de antes fica ao lado, com `.anterior` no nome, no lugar da que estava lá.

- **O programa está aberto:** o script para sem mudar nada. Peça ao usuário para fechá-lo e repita; não o feche por ele. O release já está pronto e não depende disto.
- **"Só existia na anterior":** diga a ele o que é. Pode ser algo dele, que a próxima atualização apagaria.
- **Outra pasta em `Tools`**, como uma cópia de teste, não muda.

## No fim

1. Copie o zip para `out/`: a próxima versão é comparada com ele. Apague `$T` e a branch da versão, aqui com `command git branch -D` e no GitHub com `git push origin --delete "chore/versao-$V"`. O `-d` a recusa, porque, depois do squash, os commits dela não estão na `main`.
2. Dê o link do release e diga se os testes passaram no Linux e no Windows e se o zip baixado confere.
3. Diga se a cópia do Windows já está na versão nova ou o que falta para atualizá-la.
