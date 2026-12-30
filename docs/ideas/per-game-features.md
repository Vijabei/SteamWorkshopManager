# Ideas: features per game

**Status:** brainstorming. Nothing here is planned or scheduled.
**Written:** 2026-12-25, after the release of 1.4.0.
**Builds on:** [#9](https://github.com/Vijabei/SteamWorkshopManager/issues/9), the settings page for per-game install folders.

## In short

- **#9 is the first step, but not enough by itself.** It gives each game a
  folder. Most ideas below also need a game *name*, a view of *one* game, or a
  *layout* per game (F2, A1 and F3 below).
- **Best first features:** C1 (does the mod fit my game version?), C4 (freeze a
  game) and A1 (work on one game at a time). High benefit, little effort.
- **Most distinctive:** B1, installing from the archive into the game, even when
  a mod is gone from Steam. It joins the two modes the app already has.
- **Do not build, but call:** sorting the load order and unpacking addons. Other
  programs do both well; the app starts the right one for the game (G1, G2).

## The foundation

| | What | Why | Effort |
| --- | --- | --- | :---: |
| **F1** | **Game profiles in the settings** (#9): add, change, remove a game and its folder | Everything else hangs on it. `GameRule` holds only `TargetDirectory` today; new fields can be added without breaking existing settings files | 2 |
| **F2** | **Game names instead of app ids** | The list, the detail pane and the library show `294100`, not "RimWorld". The store's `appdetails` answers without a key, one request per game; keep the answer, and let the user type a name if it fails | 1 |
| **F3** | **Layout per game**: folder by id, folder by title, merge a `mods` subfolder, or single file | Today one rule serves all games: whenever a mod ships a `mods` folder, it is merged into the target | 3 |

**To settle in #9:** what happens when a game's folder is changed later. The app
looks for installed mods only in the current folder, so everything would count
as not installed and the old copies would stay behind. The page should at least
say so, better offer to move them.

## How the ideas are rated

Each from 1 (low) to 5 (high). These are estimates, not measurements.

- **Benefit:** how many users it helps, and how much. Requests from users count extra.
- **Effort:** work including tests and upkeep. 1 is an evening, 5 a project of its own.
- **Innovation:** 1 is standard in mod tools, 5 is something I know from no other tool.
  Compared only briefly with RimSort and WorkshopDL, so read it as a tendency.

**Score = 2 x benefit + innovation - effort.** Effort excludes the foundation.
At equal scores the smaller effort comes first.

## Ranking

| Rank | Idea | Benefit | Effort | Innovation | Score | Needs |
| ---: | --- | :---: | :---: | :---: | :---: | --- |
| 1 | **C1** Does the mod fit my game version? | 5 | 2 | 4 | 12 | F1 |
| 2 | **B1** Install from the archive into the game | 5 | 3 | 5 | 12 | F1, F3 |
| 3 | **C4** Freeze a game | 4 | 1 | 3 | 10 | F1 |
| 4 | **A1** Work on one game at a time | 5 | 2 | 1 | 9 | F1, F2 |
| 5 | **B5** Shared game profiles from the community | 4 | 3 | 4 | 9 | F3 |
| 6 | **C3** Keep the previous version, go back to it | 4 | 3 | 4 | 9 | F1 |
| 7 | **C2** Requirements from the mod's own files | 5 | 4 | 3 | 9 | F1, F3 |
| 8 | **D1** Mod sets per game | 5 | 4 | 3 | 9 | F1, B3 |
| 9 | **C5** Report: gone from Steam | 3 | 2 | 4 | 8 | A1 |
| 10 | **D5** All mods of an author, for one game | 4 | 2 | 2 | 8 | nothing |
| 11 | **G1** Programs per game | 4 | 2 | 2 | 8 | F1 |
| 12 | **B2** Single-file mods under a usable name | 4 | 3 | 3 | 8 | F3 |
| 13 | **B4** Take over mods that are already there | 4 | 3 | 3 | 8 | F1 |
| 14 | **D2** Rebuild a mod list from a save game | 4 | 4 | 4 | 8 | F1, C2 |
| 15 | **A4** Steam account per game | 3 | 1 | 2 | 7 | F1 |
| 16 | **A3** Archive folder per game | 4 | 2 | 1 | 7 | F1, F2 |
| 17 | **D3** Hand the list to the game or its mod manager | 3 | 2 | 3 | 7 | F1, C2 |
| 18 | **A2** Suggest the mod folder, check the chosen one | 4 | 3 | 2 | 7 | F1 |
| 19 | **A5** Wait while the game is running | 3 | 2 | 2 | 6 | F1 |
| 20 | **D4** Share a game's list as a file | 3 | 2 | 2 | 6 | A1 |
| 21 | **B3** Uninstall mods cleanly | 4 | 3 | 1 | 6 | F1 |
| 22 | **C6** Find files two mods both bring | 3 | 3 | 3 | 6 | F1, F3 |
| 23 | **G2** Ready-made helpers: LOOT, gmad, RimSort | 3 | 3 | 3 | 6 | G1 |
| 24 | **E3** Upload to rented servers | 3 | 5 | 3 | 4 | F3, B3 |
| 25 | **E2** Unpack Garry's Mod addons ourselves | 2 | 3 | 1 | 2 | F3 |
| 26 | **E1** Sort the load order ourselves | 3 | 5 | 1 | 2 | C2 |

## The ideas

### A. Everyday use

- **A1 Work on one game at a time.** Pick a game at the top; list, search,
  *Load installed library* and update check then cover only that game. This also
  answers much of the roadmap's open question about reworking the library.
- **A2 Suggest the mod folder, check the chosen one.** The user picks the game's
  main folder, the app adds the known part (`Mods`, `garrysmod\addons`,
  `left4dead2\addons`). That works for GOG, Epic and manual installs too, which
  was the objection to automatic detection in #9. The same knowledge warns when
  RimWorld mods are about to go into another game's folder (on the roadmap).
- **A3 Archive folder per game.** `Archive\Garry's Mod\Weapons\...` by itself.
  In #1 GSUser43 describes exactly this structure, `Games\Garry's Mod`, built by
  hand. Per-game folders apply only in install mode today.
- **A4 Steam account per game.** Some games refuse anonymous downloads. Remember
  "always sign in" for those instead of failing first every time. **Done in `beta`
  for 1.4.1**, learned by the app and without a profile; a switch per game can follow with F1.
- **A5 Wait while the game is running.** Its files are locked then. A process
  name in the profile is enough to warn before the run, not during it.

### B. Getting mods in and out

- **B1 Install from the archive into the game.** The archive names folders by
  title; games often want the id. The id and the game are in each info file, so the
  app can lay the mod out for the game: without a download, offline, and for mods
  Steam no longer has. In #1 GSUser43 names this use: back up, reinstall Windows,
  put the mods back into the game. *Extras such as the preview image and the
  gallery must stay out of the game folder.*
- **B2 Single-file mods under a usable name.** Old Left 4 Dead 2 and Garry's Mod
  addons arrive as `<number>_legacy.bin`, which the games do not pick up as such.
  For Left 4 Dead 2, Steam's key-free answer contains a file name, sometimes the
  original `.vpk`, sometimes an image; for Garry's Mod it was empty. *Needs a test in both games: that
  renaming is enough is so far only a forum report, and Garry's Mod files may be
  compressed.*
- **B3 Uninstall mods cleanly.** *Remove selected* only clears the list; the
  files stay. Merged mods need a record of their files first, which would also
  fix files left behind by updates.
- **B4 Take over mods that are already there.** Recognise folders named by id
  that were not installed by the app, and add them to the library.
- **B5 Shared game profiles from the community.** Layouts as a small data file in
  the repository, extended by pull request. This spreads the work that grows with
  every game. *Data only, never code, and only paths inside the game folder.*

### C. Knowing whether it works

- **C1 Does the mod fit my game version?** The profile holds "RimWorld 1.6"; mods
  without that tag are marked **before** the download. The tags are already
  loaded, so it costs no extra request. *It works only for games that tag
  versions, see the measurement below. Elsewhere it must say "unknown", not "fits".*
- **C2 Requirements from the mod's own files.** RimWorld's `About.xml` lists
  required and incompatible mods; Project Zomboid has `mod.info`. Real answers,
  without Steam's page limit, but only after the download and one reader per game.
  Announced in #1 as a possibility "further down the road".
- **C3 Keep the previous version, go back to it.** An update already moves the old
  copy aside, then deletes it. Keeping one version per mod, switched on per game,
  makes a bad update reversible. *Costs disk space; not for merged mods.*
- **C4 Freeze a game.** "Do not update while I play this save." The mods are the
  app's own copies, so Steam does not update them behind the user's back.
- **C5 Report: gone from Steam.** Per game: which mods have disappeared, and is a
  copy archived? Leads directly to the archive mode.
- **C6 Find files two mods both bring.** Useful where mods are merged. A hint, not
  a verdict: a shared file is not always a conflict.

### D. Lists and saves

- **D1 Mod sets per game.** "Medieval" and "Sci-fi" for the same game, switched
  with a click. Needs B3, because switching means removing files safely.
- **D2 Rebuild a mod list from a save game.** Open a save, see which mods it
  needs, fetch the missing ones, from the archive if Steam no longer has them.
  *One reader per game. RimWorld first, since its saves should list their mods;
  not checked, nor whether RimSort already does it.*
- **D3 Hand the list to the game or its mod manager.** For example the
  `WorkshopItems=` and `Mods=` lines for a Project Zomboid server, to copy. Also the
  cheap first step towards [rented servers](server-deployment.md).
- **D4 Share a game's list as a file.** Ids, titles and versions, to load elsewhere.
- **D5 All mods of an author, for one game.** Asked for in
  [#13](https://github.com/Vijabei/SteamWorkshopManager/issues/13). Needs neither #9
  nor an API key: the author's Workshop pages list everything, 30 per page, and
  `appid` in the address limits them to one game (checked 2026-12-25, signed out,
  with the author from the issue). **Done in `beta` for 1.4.1.** *Such a list can include mods
  other accounts published, probably joint work.*

### G. Helper programs per game

Raised by Vijabei on 2026-12-25: other mod managers leave sorting and unpacking to
separate programs, with LOOT far ahead for load orders. So can this app.

- **G1 Programs per game.** The profile lists programs with a name, a path and
  arguments, with placeholders such as `{gameFolder}`. They appear as buttons for
  that game, and one can run after each installation if the user wants that. Works
  with any program, without the app knowing it.
- **G2 Ready-made helpers.** For known programs the app fills in the entry itself:
  it looks for the program and, if it is missing, leads to its official download.
  Fetching it from there, as the app does with SteamCMD, could follow later.

| Program | For | What it can be told from outside |
| --- | --- | --- |
| [LOOT](https://github.com/loot/loot) | Bethesda games | `--game`, `--game-path` and `--auto-sort`: sorts, applies the order and quits. A very good fit |
| `gmad.exe` | Garry's Mod | `extract -file ... -out ...`. A user in the Steam forum finds it in the game's `bin` folder, so probably no download |
| [RimSort](https://github.com/RimSort/RimSort) | RimWorld | Has a command line, but its entry point names only `build-db`: open it, the user sorts there |

**The catch with LOOT:** this app gets its mods from the Steam Workshop, and of the
games LOOT supports, the Steam store names a Workshop only for **Skyrim (2011)** and
**Enderal**. Skyrim Special Edition, Fallout 3, New Vegas and 4, Oblivion, Morrowind
and Starfield have none (checked 2026-12-25). So LOOT is worth a ready-made entry for
those two; for the others G1 is enough. *Skyrim needs a layout of its own first (F3):
LOOT sorts plugins in the game's `Data` folder, not in folders named by id.*

**Rules:** start only programs the user has entered or confirmed. Shared profiles (B5)
must never bring a program with them. All three are separate programs that are called,
not built in; LOOT and RimSort are GPL-3.0, so bundling them would need a closer look.

### E. Rather not, or much later

- **E1 Sort the load order ourselves.** LOOT and RimSort do this with rules their
  communities maintain. Call them (G1, G2) or hand the list over (D3).
- **E2 Unpack Garry's Mod addons ourselves.** `gmad` does it; call it (G2).
- **E3 Upload to rented servers.** Written up in
  [server-deployment.md](server-deployment.md). F3 would do its hardest part.

## Suggested order

1. **Foundation:** F1 (#9) and F2, together with **A1**. The first version where
   games are really separate.
2. **Quick wins:** **C1**, **C4** and **G1**. Small, visible, and only possible with
   profiles. G2 follows with the layouts, `gmad` first.
3. **Layouts:** F3 with **B1**, then B2 and A3. Archive and install grow together.
4. **Safety:** B3 and C3. Both are needed before anything switches mods around.
5. **Depth, for one game first:** C2 for RimWorld, then D1 and D2 if there is demand.

B5 fits any time after step 3, once two or three layouts have proved the format.

## Second opinion (release session, 2026-12-25)

Written by the session that tested 1.4.0 on Windows, from what those tests
showed. Agreed with Vijabei to keep it beside the ranking, not to replace it.

**Agreed:** F1 + F2 + A1 first - A1 also answers the library question (the
library held 331 mods from eight games and throwaway folders after the RC
tests; *Load installed library* would pour them all into one folder). B1 is
the most distinctive idea. E1 and E2: call other programs, do not rebuild them.

**Rated differently:**

- **D5 (#13)** was really a gap, not an idea: the button showed on author pages
  and found nothing (seen with beta.12 on 2026-12-23). Done in `beta` for
  1.4.1; author pages are not under Steam's page limit, which only covers the
  pages of single mods (measured 2026-12-21).
- **C4 Freeze a game:** benefit 3 rather than 4, effort 2 rather than 1. The
  app never updates on its own, only when *Install Mods* is pressed; freezing
  only guards against updating the whole list by mistake, and needs a setting,
  a mark in the list, the update check and the run to respect it.
- **C1 Game version:** a hint, never a block. Authors often leave old version
  tags; a mod tagged 1.5 often runs on 1.6. "May not fit" is honest, "does not
  fit" is not.
- **C2 Requirements from the mod's files:** RimWorld's About.xml names
  dependencies by `packageId`, not by Workshop id (sometimes with a Workshop
  link), so a mapping is needed. And the files exist only after the download,
  while the check today runs before it, to offer what is missing. Still worth
  it, because it avoids Steam's page limit.
- **A4 Account per game** needs no profile: the RC4 log showed three anonymous
  failures per mod of one game, about 15 s each time, before the account was
  used. The app can remember that a game needs the account. Effort 1, possible
  before F1.
- **G1 Programs per game:** pass path and placeholders as separate arguments,
  never as one assembled command line - a path with spaces or quotes must not
  change what runs.

**Missing from the rating:**

- **Testing on Windows belongs in the effort.** Nearly every fault in the 1.4
  tests showed only on Windows; each new layout needs a real test in the game.
  B1, B2, F3 and G2: effort +1.
- **Risk to the user's files**, as a column of its own: B3, C3 and D1 delete or
  move files in game folders. The suggested order already puts safety first;
  a column makes it visible.
- **Extra Workshop page requests**, as a criterion: C1, D5 and C2 need none;
  anything that reads mod pages meets Steam's limit on large lists.
- **The translation catalog before the profiles.** Profiles bring many new
  texts; each one written inline first has to move later.
- **Profile per game or per installation** decides the settings format, so it
  comes before F1. Suggestion: each profile gets its own key, with the app id
  as a field - two RimWorld installations then need no rework.

**Order suggested from here:** 1.4.1 with the icon, D5 (#13) and A4 as an
automatic memory; then the translation catalog; then F1 + F2 + A1 with
profile keys; then C1 as a hint, G1, and F3 with B1.

## Measured: do Workshop tags carry game versions?

2026-12-25, up to 25 trending items per game, key-free details request. A small
sample of currently popular items; older ones may be tagged less well.

| Game | Items with a version tag |
| --- | --- |
| RimWorld | 25 of 25 (`1.7`, `1.6`, `1.5`) |
| Project Zomboid | 24 of 25 (`Build 42`) |
| Cities: Skylines | 1 of 25 |
| Garry's Mod, Left 4 Dead 2, Space Engineers | 0 of 24 each |
| Stellaris, Hearts of Iron IV | 0 of 25 each |

## Open questions

- Which games do the users actually play? That decides which layouts and readers
  come first. RimWorld and Garry's Mod are known from the issues and tests.
- Does a profile belong to the game or to an installation? Two RimWorld copies
  with different versions would need two profiles; today the key is the app id.

## Sources

- [RimSort](https://github.com/RimSort/RimSort) and its [user guide](https://github.com/RimSort/RimSort/wiki/User-Guide): sorting, missing dependencies, incompatibilities
- [LOOT: command line parameters](https://loot.readthedocs.io/en/latest/app/usage/initialisation.html)
- [gmad: usage](https://github.com/Facepunch/gmad) and [where a user found it](https://steamcommunity.com/app/4000/discussions/1/2570941596760687776)
- [WorkshopDL](https://github.com/imwaitingnow/WorkshopDL): feature list of the older, no longer maintained repository
- [RimWorld Wiki: About.xml](https://rimworldwiki.com/wiki/About.xml)
- [Steam forum: `_legacy.bin` in Left 4 Dead 2](https://steamcommunity.com/app/550/discussions/3/7340374598287174069)
- [`gma` library: some Workshop files are LZMA compressed](https://lib.rs/crates/gma)
- [Project Zomboid server settings](https://low.ms/knowledgebase/project-zomboid-install-mods-build-42)
