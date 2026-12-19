# F1: inventário

`sbmod scan` lista tudo o que está instalado e mostra quais assets são fornecidos por mais de um mod. Só lê; não escreve nada na pasta do jogo.

```text
sbmod scan            resumo, sobreposições e avisos
sbmod scan --all      todos os mods, um a um
sbmod scan --json     inventário completo, para scripts
```

A primeira varredura de 122 mods em container leva cerca de 15 s, porque também indexa os 200 mil assets do jogo. As seguintes só leem os mods novos e levam de 1 a 2 s.

## De onde vem cada informação

| Informação | Fonte |
|---|---|
| Conteúdo de um mod Zen | `retoc list`, uma chamada por pasta |
| Conteúdo de um pak legacy | `repak list` |
| Qual asset do jogo é substituído | ID do pacote, comparado com o índice do vanilla |
| Classe do asset | estimada pelo caminho e pelo nome, e marcada como "pelo nome"; a classe exata só vem ao abrir o asset |
| Data de cada mod | o arquivo baixado que o trouxe (zip, 7z ou rar), achado na pasta de downloads pelo conteúdo ou pelo nome |
| Mod do UE4SS ligado ou não | `enabled.txt` dentro do mod; depois `mods.txt`; depois `mods.json` |
| Versão do jogo (BuildId) | hash dos `pakchunk*.utoc` e do executável; não muda quando mods são instalados |

## Detalhes que enganam

- **O caminho dentro do container é só um rótulo.** Muitos mods foram empacotados com o nome do projeto do autor (`SkinExperiment/Content/…`) e mesmo assim substituem `/Game/…`. O jogo usa o ID do pacote, e o programa também.
- **O `.pak` de um trio nem sempre é um stub.** Alguns mods repetem os mesmos assets em formato legacy dentro do `.pak`. O programa lê o `.pak` quando ele passa de 1 KB e descarta as repetições.
- **Um trio quebrado derruba a pasta inteira.** Se falta o `.ucas` de um mod, o `retoc` recusa todos os containers da pasta. Nesse caso os outros mods são lidos um a um.
- **Arquivos compactados nas pastas de mods não entram no inventário.** O jogo não lê o que está dentro, e é comum desativar um mod compactando-o. Por isso eles não geram aviso nem aparecem como mods. Para ver um deles, abra o zip, 7z ou rar na interface (**Abrir arquivo…**) ou passe o caminho dele ao `sbmod diff`. Os da pasta de downloads têm um comando próprio ([F9](F9-DOWNLOADS.md)).
- **`.disabled` no nome desliga o mod em qualquer pasta.** Um mod em `~mods` ou `LogicMods` com `.disabled` no nome dos arquivos aparece desligado ("com .disabled no nome"). Se ao lado dele houver o mesmo mod ligado, são dois mods: o ligado e a cópia desativada.

## Avisos que a varredura dá

- trio incompleto, que o jogo não carrega;
- container que o `retoc` não conseguiu abrir, com o motivo;
- mod em `~mods_disabled` sem `.disabled` no nome, que o jogo provavelmente ainda carrega;
- o mesmo mod instalado mais de uma vez;
- `mods.txt` e `mods.json` do UE4SS em desacordo.
