# SBModKit

Inspects, edits and merges Stellar Blade (PC) mods.

Two mods that ship the same table don't work together: the game uses the table from one and ignores the other's. SBModKit compares each mod with the game, value by value, and builds a new package with what each of them changes. A file in common is not a conflict; a conflict is when two mods set the **same value** differently, and then you are the one who decides.

The program's interface, its messages and the documents in `docs/` are in Portuguese. Where this README names something on screen, it gives the Portuguese label with a translation.

## What it does

- **Inventory** of the installed mods (paks, LogicMods, UE4SS, CPS) and of the files that more than one of them ships, LogicMods included, showing which mod currently wins for each file and which mods have no effect at all.
- **Downloads:** what is inside each downloaded zip, 7z and rar: the mods, whether they are already installed, and which mods they would compete with for files. You can install the ones you choose, or compare, edit and merge a mod straight from the archive. The downloads folder is only ever read.
- **Real mod names:** mods are shown under the name of their Nexus Mods page, with the file name below it, because file names like `59WDblck_P` say little. The names come from your downloads folder and the public Nexus API, and are kept in the cache. Double-clicking a mod's name in the Mods screen lets you give it, or a package you built, a name of your own. Each mod's folder in `~mods` has that same name; the files keep theirs, because profiles, packages and the load order depend on them.
- **Explained diff:** what a mod changes, in groups that explain the effect in the game, such as "when the shield runs out, EVE's outfit changes".
- **Broken references:** points out changes that refer to shows or other files that exist neither in the game nor in the mod. When merging, `--ignore-suspect` or the **Ignorar…** ("Ignore…") checkbox leaves them out.
- **Editing:** a version of the mod without some of the groups, or with different values. Whatever depends on what you turned off is removed with it.
- **Merging** of tables and skill shows (the timelines of each attack), value by value, with the conflicts left for you to decide.
- **Repair of malformed cells:** in some mods the author closed a list too early, and the game discards the whole cell; an attack loses even the damage that cell gave it. Editing and merging write these cells repaired, and the program shows you each one before building the package.
- **Game updates:** points out what in a mod is just an outdated table, and rebuilds your packages with the same decisions.
- **Installation** with a plan, a confirmation and an undo. The mods that are replaced go to `~mods_disabled`, get `.disabled` added to their names or are packed into a zip, whichever you choose.
- **Profiles:** remember which mods are on and switch from one set to another, with an exact way back. If some of a profile's mods are no longer installed, the program offers to look for them in your downloads folder and brings back the ones it finds as part of the switch.
- **Turning mods on and off**, one or several at a time, with a warning about what that changes for the others, such as outfits that depend on them.
- **Deleting a mod** from the game, after a confirmation that says whether another copy exists.

## Rules the program follows

- It only writes to the game folder after you have seen the plan and confirmed it, and nothing is lost unless you choose to delete it. If you choose the zip, the originals are only removed after the zip has been read back and every file matches; with the other methods, no file is deleted. If a disabled mod leaves an empty folder in `~mods`, that folder is removed too, and it comes back when you undo. Undoing an installation deletes from the game what it copied there, along with any folders it created that are now empty; a downloaded archive stays where it is. The same goes for mods that a profile switch brought back from your downloads, except that undoing the switch is refused if the archive is gone or has changed. If what would be deleted doesn't exist anywhere else, the program warns you first and offers to keep a copy. Deleting the package from the output folder as well is optional. Deleting a mod on the **Mods** screen can't be undone, so the same rule applies: with no other copy, you must keep one or say you don't want it.
- `~mods_disabled` is only for disabled mods. Installation records are kept in the program's settings folder.
- The original mods are never changed; editing and merging build new packages.
- Every package is checked before it is saved: read back, compared with what was requested and verified with `retoc`. If the check fails, nothing is saved.
- Each package has a `manifest.json` with the hashes of the mods, the game version and your decisions. That is what allows the package to be rebuilt.
- It only goes online to look up mod names. It sends Nexus the page numbers found in the names of your downloads and, for downloads without a number or whose page isn't found, the file's MD5; no account, key or list of installed mods. To turn this off, put `"nexus": false` in `settings.json` or set `SBMODKIT_NEXUS=0`.
- Nothing extracted from the game goes into git; the cache stays on your machine.

## Known issues

- **Slow motion when VIP Guards die.** In test 3 of the [test script](docs/TESTES_NO_JOGO.md), with RemoveSlowMotion and DeadEnemy merged into one package, the female warriors EVE fights after the credits of the ending in which she joins with Adam still died in slow motion when killed with the sword while standing, even though the package gives that death the same show without slow motion that it gives the other enemies. The cause is still unknown; the test will be repeated when the save reaches that fight again.

## Requirements

- Windows, or Linux/WSL with access to the game folder.
- [.NET 10 SDK](https://dotnet.microsoft.com/download) to build it.
- The tools in `tools/`, in the versions and with the hashes listed in [tools/versions.json](tools/versions.json): `retoc.exe` 0.1.5, `repak.exe` 0.2.3, `oo2core_9_win64.dll` and `StellarBlade.usmap`. All of them come in the `tools` folder of StellarTool 0.6.10. The binaries are not in git.

## Building and testing

```text
git submodule update --init
dotnet build
dotnet test --filter "Categoria!=Integração"
dotnet test
```

The third command runs the tests that don't need the game, the same ones GitHub runs on Linux and Windows on every push that isn't documentation only. The last one runs them all; the integration tests use the installed game and the tools, with their own cache in `cache/testes`, and only read the game folder.

## Command line

```text
dotnet run --project src/SbModKit.Cli -- <command>
```

| Command | What it does |
|---|---|
| `scan` | Inventory of the mods, of the files that more than one ships and of which mod currently wins; points out mods with no effect at all. For UE4SS scripts, shows their settings and keys, and points out keys used by more than one. |
| `downloads [file]` | What is inside the downloaded archives, with the reason for each one that couldn't be read; or the mods in one of them, with the assets of each. For a script, says whether only its settings differ from the installed one and which keys it would share with a mod that is on. |
| `rename <mod> "<name>"` | Sets the name the program shows for an installed mod or a package you built. If its folder in `~mods` has to change too, shows the plan and only renames once confirmed. The files keep their names. `--reset` goes back to the Nexus or file name. |
| `folders` | Shows the plan and, once confirmed, gives each mod's folder in `~mods` and `~mods_disabled` the name of the mod. Warns you when the new folder order changes which mod wins. To undo, use `profile undo`. |
| `diff <mod>` | What a mod changes, in explained groups. Here and in the commands below, the mod can be the path of a zip, 7z, rar or `.utoc` that isn't installed; for an archive with several mods, `Cores.zip/Azul_P` picks one. |
| `conflicts [mods…]` | What the mods compete for, which one currently wins and what a merge would combine on its own. Includes LogicMods, which are only compared by content. |
| `edit <mod> --off <group> --set <entry=value>` | Builds a version of the mod without some of the groups or with different values. With neither option, builds the mod with only its malformed cells repaired. |
| `merge <mods…>` | Merges the mods into one package, `00_Merged_P` unless `--out` gives another name; conflicts are decided in a `res.json` or with `--prefer`; `--ignore-suspect <mod>` leaves out a mod's suspicious changes. Here and in `edit`, `--keep-broken-json` copies malformed cells as they are. |
| `rebase [package]` | Lists the packages that need to be rebuilt, or rebuilds one for the current game version. |
| `install <package or archive>` | Shows the plan and, once confirmed, installs a package you built, or mods from a downloaded zip, 7z or rar. For an archive with several mods, `--mod <name>` picks which ones and `--all` takes every one that isn't installed yet. `--disable <mod>` also turns off an installed mod. `--disable-method move\|rename\|zip` sets how the replaced mods are disabled (default: `move`). |
| `rollback [package]` | Lists the installations made, or undoes the most recent one of a package or downloaded archive; also accepts the path of the installation record. |
| `toggle --off <mod> --on <mod>` | Shows the plan and, once confirmed, turns mods in `~mods` off and on. Warns you which other mods use the one being turned off and which mod wins afterwards. To undo, use `profile undo`. |
| `unmerge <package>` | Lists the mods a merged package was made from, shows the plan and, once confirmed, turns the package off and those mods back on. Deletes nothing, and says which of the originals are no longer installed. To undo, use `profile undo`. |
| `profile` | Lists the profiles and what switching to each would do. `save <name>` stores the mods that are on now, `use <name>` shows the plan and, once confirmed, switches (`--search-downloads` looks in the downloads folder for mods that are missing from the game; without it, you are asked), and `undo` reverts the last switch, `toggle`, `unmerge`, `folders` or folder-changing `rename`; `rename` and `delete` only affect the profile. |
| `vanilla build` | Extracts the game's tables to the cache. |
| `lab prioridade` | Builds the paks for the priority test. |
| `lab ordem` | Builds the paks and the script for the test of which mod wins in the cases the priority test didn't cover. |
| `lab copias` | Builds the pak for the test of which copy the game reads, the one in the `.ucas` or the one in the `.pak`. |
| `lab dependencia` | Builds a mod that makes the Mods screen show the **Isso também desfaz** ("This also undoes") box. Not meant to be installed. |

`sbmod <command> --help` shows the options. The game folder is detected automatically; `--game`, `SBMODKIT_GAME` or `settings.json` can set it.

## Interface

```text
dotnet run --project src/SbModKit.App
```

Screens for mods, downloads, files in common, merging, packages and profiles, with the same confirmation before installing. See [docs/tasks/F8_INTERFACE.md](docs/tasks/F8_INTERFACE.md).

## Documentation

All of these are in Portuguese.

| Document | Subject |
|---|---|
| [SPEC.md](docs/specs/SPEC.md) | What it should do and why, with the acceptance scenarios and the test behind each one |
| [PLANO.md](docs/tasks/PLANO.md) | The plan: goal, background, architecture and phases |
| [RUBRIC.md](docs/RUBRIC.md) | The acceptance criteria for a change, as yes-or-no questions |
| [DECISOES.md](docs/DECISOES.md) | What was decided during implementation and what changed from the plan |
| [FALHAS.md](docs/FALHAS.md) | What was tried and failed, and why |
| [F0_FERRAMENTAS.md](docs/tasks/F0_FERRAMENTAS.md) | Tools, round-trip and the priority test |
| [F1_INVENTARIO.md](docs/tasks/F1_INVENTARIO.md) | Inventory and overlap matrix |
| [F2_DIFF.md](docs/tasks/F2_DIFF.md) | Value-by-value diff |
| [F3_EXPLICACAO.md](docs/tasks/F3_EXPLICACAO.md) | Groups and explanations |
| [F4_EDICAO.md](docs/tasks/F4_EDICAO.md) | Editing a mod |
| [F5_MERGE.md](docs/tasks/F5_MERGE.md) | Merging and conflicts |
| [F6_SHOWS.md](docs/tasks/F6_SHOWS.md) | Skill shows |
| [F7_ATUALIZACAO.md](docs/tasks/F7_ATUALIZACAO.md) | What to do when the game is updated |
| [F8_INTERFACE.md](docs/tasks/F8_INTERFACE.md) | The interface |
| [F9_DOWNLOADS.md](docs/tasks/F9_DOWNLOADS.md) | The downloaded archives: what is inside them, and how to install from them |
| [F9_PERFIS.md](docs/tasks/F9_PERFIS.md) | Mod profiles: how to use them and the rules for switching |
| [F9_LIGAR.md](docs/tasks/F9_LIGAR.md) | Turning mods on and off: how to do it, the warnings and the rules |
| [TESTES_NO_JOGO.md](docs/TESTES_NO_JOGO.md) | What can only be checked with the game running |

## Structure

| Project | Role |
|---|---|
| `SbModKit.Core` | Domain model: value paths, changes, manifest |
| `SbModKit.Toolchain` | `retoc`, `repak` and UAssetAPI; no asset bytes are parsed by hand |
| `SbModKit.Scanner` | Inventory of the installation and of the downloaded archives |
| `SbModKit.Cache` | Local SQLite cache |
| `SbModKit.Diff` | Value-by-value comparison |
| `SbModKit.Knowledge` | Groups, explanations and references between tables, from [knowledge/](knowledge) |
| `SbModKit.Edit` | Applies the changes and checks the packages |
| `SbModKit.Merge` | Merging and conflicts |
| `SbModKit.Install` | Installation, profiles and undo |
| `SbModKit.Workspace` | Ties everything together; it is what the CLI and the interface use |
| `SbModKit.Cli`, `SbModKit.App` | Command line and interface |

UAssetAPI lives in `external/UAssetAPI`, as a submodule pinned to a fixed version.
