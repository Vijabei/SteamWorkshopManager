# Roadmap after 1.4.0

What is planned for Workshop Manager after 1.4.0, and in which order. Written on 24 December 2026, the day before 1.4.0 comes out.

**How the order is decided:** faults come first, then what users reported, then new features. Nothing here has a date. If something is missing or matters more to you, open an issue.

Status marks: **planned** - agreed, waiting its turn · **to decide** - wanted, but how it should work is still open · **idea** - worth a look, nothing agreed.

## 1. Right after the release

- **Watch 1.4.0 in use.** Reports in new issues come before everything below.
- **Daily check of the Workshop pages.** A check that reads a few live Workshop pages every day and fails - with a notice to the maintainer - when Steam changes their layout, so it is noticed before users run into it. It is built and starts once the release is on the main branch. *planned*

## 2. Next: making the library honest

- **Rework *Load installed library*.** Today it loads every mod the app has ever installed - every game, every folder, the archive included - and installs them into the current folder. It also keeps mods whose folder has since been deleted, and does not know which collection a mod came from. It should load what belongs to the current folder and mode, and show what is gone. *to decide*
- **Install mode warns about the wrong folder.** Archive mode already asks before writing into a game folder; install mode should warn before writing into Steam's own Workshop folder or another game's folder. *planned*
- **Keep the lists across a restart?** Today the mod lists start empty, on purpose, so an old list is never installed by mistake. Keeping them would save collecting a long list again. *to decide*

## 3. Using the list

- **The selection limits a run.** *Check requirements* works on the marked mods, *Install/Archive Mods* always on the whole list. Marked mods should be enough for both, and the button should say so ("Archive 6 selected"). *to decide*
- **Progress per mod during the download.** SteamCMD reports each finished mod; today that only reaches the log, not the list. *done in `beta` for 1.4.1*
- **Per-game install folders in the settings** (#9). The app can already install each game into its own folder, but the folders can only be set by editing the settings file. *planned*

## 4. Collections

- **Linked collections, reviewed as a whole.** What the dialog offers, how deep it follows links, how overlapping collections are counted, and where a mod listed in several collections is filed. *to decide*
- **Preview images in the linked-collections dialog** (#8), so collections can be told apart at a glance. *planned, with the review above*

## 5. Faster and more complete with the Steam Web API

- **An optional Steam Web API key of your own.** With a key the app can ask Steam for requirements, gallery and authors of up to many mods per request, without the waits Steam forces on page reading. Without a key everything works as today. The app will come with a step-by-step guide to creating a key; in archive mode it will be recommended. Honest caveat: required **DLC** is not in the API's answer, so it still comes from the mod's page or is left out. The key stays on your computer and is never shared. *planned*
- **All mods of an author.** Collecting every Workshop item of one author - asked for in #1. The Web API offers this cleanly once a key is set; reading the author's Workshop pages works without one (#13). *done in `beta` for 1.4.1, without a key*

## 6. Smaller things

- **Translations.** Everything people read in the app - including the help texts beside the settings - moves into a translation catalog, with German as the first translation and a check in the build. *planned*
- **"Created By" for every mod.** A mod whose requirements came from the library gets no author lines in its info file yet. *planned*
- **Original file names for Garry's Mod addons.** Old addons arrive from SteamCMD as `<number>_legacy.bin`; the Workshop knows the original `.gma` name. *idea*
- **Mods with the same title** (#1). With folders named by title, a second mod of the same name gets `Title [id]`. To be confirmed with a real example. *to check*

## Ideas without a plan

- **Mods onto rented game servers** - copying the installed mods to a hosted server over FTP/SFTP. See [ideas/server-deployment.md](ideas/server-deployment.md). *idea*
- **Features per game** - what becomes possible once each game has its own settings (#9), collected and rated. See [ideas/per-game-features.md](ideas/per-game-features.md). *idea*

---

The detailed working notes - what was tested, what was found and why decisions were taken - are in [TODO.md](TODO.md).
