# SBModKit

Inspects, edits and merges Stellar Blade (PC) mods.

Two mods that ship the same table don't work together: the game uses the table from one and ignores the other's. SBModKit compares each mod with the game, value by value, and builds a new package with what each of them changes. A file in common is not a conflict; a conflict is when two mods set the **same value** differently, and then you are the one who decides.

SBModKit speaks English and Brazilian Portuguese, and you can [switch at any time](#language).

## What it does

### See what you have

- **Installed mods:** paks, LogicMods, UE4SS scripts and CPS plugins. For files that more than one mod ships, it shows which mod wins, that is, whose version the game uses. It also points out mods with no effect at all.
- **What a mod changes:** only the values that differ from the game, in groups that explain the effect, such as "when the shield runs out, EVE's outfit changes".
- **Suspicious changes:** values that are there only because the mod was made for an older version of the game, and references to files that exist neither in the game nor in the mod. You can leave them out.
- **Downloads:** which mods are inside each zip, 7z and rar, whether they are already installed, and which mods that are on ship the same files. You can compare, edit or merge a mod straight from the archive. The downloads folder is only ever read.
- **Script settings and keys:** what the author of a UE4SS script lets you adjust, and the keys it shares with other scripts that are on.
- **Real names:** a mod from your downloads appears under the name of its Nexus Mods page, because file names like `59WDblck_P` say little. You can also name a mod yourself. The folder of a mod you install or rename gets that name; the files keep theirs, because the load order depends on them.

### Make mods work together

- **Merge** tables and skill shows (the timelines of each attack) into one package. Whatever doesn't conflict is combined on its own. For each conflict, you choose one mod's value or the game's, or type another.
- **Edit** a mod: leave out groups of changes or set other values. Whatever depends on what you left out goes with it.
- **Keep outfits working:** many use files from another mod, such as a shared skin. Most of them can be edited and merged too, and you are told which mods must stay on.
- **Repair malformed cells:** in some mods the author closed a list too early, and the game discards the whole cell, so an attack loses even the damage that cell gave it. Editing and merging write these cells repaired, and you see each one first.
- **Rebuild your packages** after a game update, with the same decisions, which are kept in each package's `manifest.json`.

### Change what is installed

- **Install** a package you built, or mods from a download. The mods that a package replaces go to `~mods_disabled`, get `.disabled` added to their names or are packed into a zip, whichever you choose.
- **Turn mods on and off**, with a warning about what that changes for the others, such as outfits that would lose a file they need.
- **Switch between profiles**, which are saved sets of mods. If some of a profile's mods are no longer in the game, SBModKit offers to look for them in your downloads.
- **Undo a merge:** the package is turned off, and the mods it was made from are turned back on.
- **Delete a mod** from the game for good.

### Start the game

- **Start the game** from the bottom of any screen. It opens the game's `SB.exe`; the folder button next to it chooses another file, such as a `.bat` of yours.

## What it doesn't do

- **Combine two versions of a mesh, texture, material or sound.** When two mods replace the same one, you choose which to keep.
- **Edit, merge, or turn on and off LogicMods, UE4SS scripts and CPS plugins.** It lists them, installs them from a download and deletes them.
- **Install the DLLs that load UE4SS and CPS.** They change how the whole game starts, so follow their authors' instructions.

## How it protects your mods

- **Nothing in the game folder changes before you confirm.** You see the plan first, down to each file, and hold a button for a second to confirm. The one exception is the switch of a mod that shares nothing with the others and has no warning: it takes effect right away. If the game is open, nothing changes until you close it and try again.
- **You can go back.** Undoing an installation removes what it copied and brings back the mods it turned off. Switching profiles, turning mods on or off and renaming can be undone too, as long as it was the last change. Deleting a mod has no undo.
- **You are warned before the only copy is lost.** If what is about to be deleted doesn't exist anywhere else, you can keep a copy first.
- **The original mods are never changed.** Editing and merging build new packages.
- **Every package is checked before it is saved:** read back, compared with what was requested and verified with `retoc`. If the check fails, nothing is saved.
- **Mods that are turned off are kept whole.** They are moved, renamed or packed into a zip, and the zip is read back and compared before the originals are removed.
- **`~mods_disabled` holds only disabled mods.** Settings, profiles and installation records are in `%APPDATA%\SbModKit`.
- **It goes online only to look up mod names.** It sends Nexus Mods the page numbers found in the names of your downloads and, for downloads without a number or whose page isn't found, the file's MD5. There is no account or key, and the list of installed mods is never sent. To turn this off, put `"nexus": false` in `settings.json` or set `SBMODKIT_NEXUS=0`.

## Installing

SBModKit runs on Windows. It needs four files from StellarTool 0.6.10, which are not in the download.

1. Download the zip from the [latest release](https://github.com/br08/sbmodkit/releases/latest) and extract it to a folder **outside the game folder**.
2. Copy `retoc.exe`, `repak.exe`, `oo2core_9_win64.dll` and `StellarBlade.usmap` from StellarTool's `tools` folder to the `tools` folder inside the extracted one. Other versions are refused; if a file is missing or different, SBModKit says which.
3. Run `SbModKit.exe`. There is nothing else to install. If it doesn't find the game, it asks for the folder. The first start takes a few minutes, because it reads the game's packages, and so does the first one after a game update.

## The screens

| Screen | What it is for |
|---|---|
| **Mods** | Seeing the installed mods and what each one changes. Leaving out groups of changes, or setting other values, and building a package from the result. Turning a mod on or off, renaming it, deleting it or undoing a merge. |
| **Downloads** | Seeing what is inside your downloaded archives and installing mods from them. |
| **Common Files** | Seeing which mods ship the same files, which one wins and what merging them would do. |
| **Merge Mods** | Choosing the mods, deciding the conflicts and building the package. |
| **Packages** | Seeing the packages you built and the downloads you installed, undoing an installation, and rebuilding a package after a game update. |
| **Profiles** | Saving the set of mods that is on, switching to another one and undoing the last change. |

The tabs at the top switch between them, and so do the **Q** and **E** keys. The bottom of the window shows the other keys of the open screen, such as **F5** to read everything again. While you type in a field, the keys go into it: click outside it or press **Esc** first. To their right, the top also says how many pak mods are on and which profile that is.

## Language

SBModKit starts in English. To switch to Brazilian Portuguese, use the list next to the globe, at the bottom of the window. The window changes at once and keeps what you have open. On the command line, `sbmod language pt-BR` does the same. Both use the same choice, and `SBMODKIT_LANGUAGE` overrides it.

The names of items, enemies and skills are the game's own, in the language you choose.

**To add a language,** copy `translations/pt-BR.json` to a file named after the code of the new one, such as `es.json`, and translate the text on the right of each line. Set `gameTexts` to the language's folder in the game, such as `es`, `de` or `ja`. The language is on the list the next time SBModKit starts, and whatever you haven't translated yet appears in English.

## Command line

`sbmod` does what the window does, except deleting mods, and can also build a package without installing it. It isn't in the release zip: it runs from the source code, on Windows or WSL.

```text
dotnet run --project src/SbModKit.Cli -- <command>
```

| Command | What it does |
|---|---|
| `scan` | Lists the installed mods, the files that more than one ships, which mod wins and which ones have no effect. For UE4SS scripts, also their settings and keys. |
| `downloads [archive]` | Shows what is inside each downloaded archive, or in one of them, mod by mod. |
| `diff <mod>` | Shows what a mod changes, in explained groups. |
| `conflicts [mods…]` | Shows what the mods compete for, which one wins and what a merge would combine on its own. |
| `edit <mod> --off <group> --set <entry=value>` | Builds a version of the mod without some groups of changes or with other values. With neither option, it only repairs the malformed cells. |
| `merge <mods…>` | Builds one package from several mods, `00_Merged_P` unless `--out` gives another name. It asks about each conflict, unless `--prefer <mod>` or a file in `--resolutions` decides it. `--ignore-suspect <mod>` leaves out a mod's suspicious changes. |
| `rebase [package]` | Lists the packages that need to be rebuilt after a game update, or rebuilds one. |
| `install <package or archive>` | Installs a package you built, or mods from a download: `--mod <name>` picks which ones, and `--all` takes every one that isn't installed yet. `--disable <mod>` also turns off another mod. |
| `rollback [package]` | Lists the installations made, or undoes the most recent one of a package or download. |
| `toggle --off <mod> --on <mod>` | Turns mods off and on, one or several at a time. |
| `unmerge <package>` | Turns a merged package off and the mods it was made from back on. |
| `profile` | Lists the profiles and what switching to each would do. `save`, `use`, `rename` and `delete` take a profile's name. `undo` reverts the last switch, `toggle`, `unmerge`, `folders` or folder-changing `rename`. |
| `rename <mod> "<name>"` | Gives a mod or package the name you choose, and its folder too. `--reset` goes back to the Nexus or file name. |
| `folders` | Gives the folder of each mod the name of the mod. |
| `language [code]` | Lists the languages, or switches to one, for the window too. |
| `vanilla build` | Extracts the game's tables to the cache. |
| `lab` | Builds the paks used in development to test how the game loads mods. |

- A mod is given by its name, part of it or a path. `diff`, `conflicts`, `edit`, `merge` and `install` also take a mod inside an archive, such as `Cores.zip/Azul_P`.
- Commands that change the game folder show the plan and wait for you to type `yes`. Without a terminal, as in a script, they print a code instead; run the same command again with `--confirm <code>`.
- `edit`, `merge` and `rebase` save the package to `./out`, or to the folder chosen in the window, and don't install it.
- Settings, profiles and installation records are the same ones the window uses, also from WSL.
- `sbmod <command> --help` shows the options. The game folder is detected automatically; `--game`, `SBMODKIT_GAME` or `settings.json` can set it.

## Building from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download). To run what you build, put the four files from [Installing](#installing) in `tools/`; their versions and hashes are in [tools/versions.json](tools/versions.json).

```text
git submodule update --init
dotnet build
dotnet run --project src/SbModKit.App
```

`python3 scripts/publicar.py` builds the Windows folder in `out/SBModKit-win-x64`, with the tools already in it.

```text
dotnet test --filter "Categoria!=Integração"
dotnet test
```

The first of these runs the tests that don't need the game, the same ones GitHub runs on Linux and Windows. The second runs all of them. The integration tests use the installed game and the tools, only read the game folder, and are skipped when they need a mod you don't have.
