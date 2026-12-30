# Workshop Manager

![License](https://img.shields.io/badge/License-Apache%202.0-blue.svg)
![.NET](https://img.shields.io/badge/.NET-8.0-512BD4)
[![GitHub stars](https://img.shields.io/github/stars/Vijabei/SteamWorkshopManager?style=social)](https://github.com/Vijabei/SteamWorkshopManager/stargazers)

A Windows application designed to simplify the installation and management of Steam Workshop mods. It resolves Workshop collections locally via the official Steam Web API, downloads mods with SteamCMD and installs them into your game — no external website or script files required.

![Screenshot of Workshop Manager](docs/screenshot.webp)

## Features

- 🔄 Automatic updates — the app checks GitHub for new versions and updates itself with one click, on a stable or beta channel
- 🌐 Built-in Steam Workshop browser (WebView2) — browse collections and mods, import them with one click
- 📦 Local collection processing via the official Steam Web API (linked collections supported - you choose which to include, no scraping)
- 👤 Import your subscribed items from your Steam profile (all pages, using your own browser session)
- 🧑‍🎨 Add all mods of an author at once, for every game or just one
- ⬇️ One-click SteamCMD download and setup
- 🔑 Downloads with your own Steam account, if you want, for mods that cannot be downloaded anonymously
- 🔁 Batched downloads with automatic retries — reliable even for large collections
- 🔍 Mod list with titles, sizes, update dates, and installed/update-available status
- 🖼️ Detail pane per mod — preview image, tags and the full Workshop description, rendered from Steam's BBCode instead of showing raw markup
- 🔗 Required mods and required DLC are checked automatically - when mods are added and before installing. Mods whose requirements are missing from the list are shown side by side with what they need, and the missing mods can be added with one click. Every requirement links straight into the built-in browser. Only requirements the author linked under "Required items" on the Workshop page can be found; one named only in the description can be added from the built-in browser
- 📚 Mod library — title, description, tags and preview of every mod you ever installed are kept locally, so the details survive a mod being removed from the Workshop
- 📤 Export the library as Markdown files (one per mod, with YAML front matter) for your own notes or a server wiki
- 🎨 Dark and light theme, switchable at any time
- ⚙️ Settings dialog for SteamCMD, install folder, batch size, retries and update channel
- 🗂️ A separate **archive mode** for keeping mods outside of games, with its own folder and list: folders named after the mod, files dated by the Workshop, the preview image, the gallery images (optional) and a link to the Workshop page saved into each mod folder, the info file kept inside the mod folder, and one folder per collection - holding the collection's own description and images - with a `[name]` subfolder for each linked collection
- ⏭️ Skips already installed mods (optional) and detects available updates
- ♻️ Updates replace a mod's folder as a whole, so files the author removed do not linger
- 📊 Real-time progress tracking and cancellable operations
- 🧹 Optional cleanup of raw workshop files after installation (all games in the run)
- 📝 Comprehensive logging system
- 📄 Legacy SteamCMD script files (e.g. from softknight.de) can still be imported

## Prerequisites

- Windows 64-bit operating system
- [.NET 8.0 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)
- [Microsoft WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) (preinstalled on Windows 10/11; only needed for the built-in browser)
- Sufficient disk space for mod downloads

SteamCMD is **not** required upfront — the app can download and set it up for you with **Download it for me** in the settings.

## Getting Started

1. Download the latest release from the [releases page](https://github.com/Vijabei/SteamWorkshopManager/releases)
2. Extract the files to your desired location and run `WorkshopManager.exe`
3. Open **Settings...** (bottom bar), click **Download it for me** to fetch SteamCMD — or point to an existing `steamcmd.exe` — and choose your mod install folder
4. Add mods in one of three ways:
   - Browse the Workshop on the **Workshop Browser** tab and click **Add this collection / mod to list**
   - Paste one or more collection/mod URLs or ids into the **Add mods** field - one per line, or separated by spaces or commas
   - Paste the address of an author's Workshop items (`https://steamcommunity.com/id/NAME/myworkshopfiles/`) to add all their mods; filter the page to one game on Steam first to get only that game's
   - Import a legacy SteamCMD script file via **Load script...**
5. Click **Install Mods**

### "Windows protected your PC"

Workshop Manager is not code-signed yet, so on its first start Windows SmartScreen may show **"Windows protected your PC"** with *Unknown publisher*. Click **More info**, then **Run anyway**. Windows remembers the choice for that file.

The warning says only that the file carries no publisher signature - not that anything is wrong with it. Every release is built by GitHub Actions on a clean machine from the tagged commit of this repository (see [Releases](#releases)), and the source is open, so you can read it or build the app yourself (see [Building from Source](#building-from-source)). Signing is planned once the project qualifies for it.

### Install mode and archive mode

The switch at the top of the window chooses what the app does with the mods:

- **Install for games** puts mods into the game's mod folder, laid out the way the game expects (folders named by Workshop id).
- **Archive** keeps mods for preservation in a separate archive folder, with everything Steam knows about them. Its options live under **Settings → Archive mode** and are all on by default, except the gallery images.

Each mode has its own folder and its own mod list, and the window turns blue in archive mode, so the two are not confused. Archived mods are named by title: to play one, copy its folder into the game and rename it to the id in its `mod_<id>.info` file.

Saving the **gallery images** downloads every image on each mod's Workshop page - many extra requests for a large collection. Steam may block you for a while when there are too many; the app then notes which images are missing, still installs the mods, and fetches only the missing images when you press *Archive Mods* again later. An update of a mod keeps its gallery, including images the author has since removed from the page.

Each mod's `mod_<id>.info` records what Steam knows about it: title, dates, size, the exact version (`Content Manifest`), the publishing account and everyone named under *Created by*, tags, the Workshop, store and collection pages, the required mods and DLC with links to their pages, every gallery image with its original address, and the full description.

## Notes on Steam usage

- Collections are resolved through the official, public Steam Web API — no login and no API key. The Workshop page itself is read once per mod, for its requirements; the same request yields the gallery and the authors, so archiving needs no second one. Steam answers only about 20 such pages in a row and then refuses for a while; the app then waits and continues, which makes large collections slow to check. The limit covers only the mods' own pages, so browsing the Workshop in the built-in browser goes on. For more than 20 mods the app asks whether to check all at once, in steps with a pause, or before installing.
- Downloads use SteamCMD with anonymous login. Some mods cannot be downloaded that way, for instance those of games you have to own. For these you can enter your Steam account under **Settings → Downloading** and click **Sign in...**; by default the account is used only for the mods that failed anonymously, and the app remembers games that need it, so their mods use it from the start. Without an account, such mods are reported as failed in the mod list.
- Downloads run in small batches with automatic retries to stay well within Steam's limits.
- The app never sees or stores your Steam password. You type it, and the Steam Guard code if asked, in SteamCMD's own window, and SteamCMD keeps the sign-in. The app stores only the account name, and shows it as `<account>` in the log.

## Building from Source

1. Clone the repository:
```bash
git clone https://github.com/Vijabei/SteamWorkshopManager.git
```

2. Open the solution in Visual Studio 2022 or later

3. Build the solution:
```bash
dotnet build
```

## Releases

Releases are built by GitHub Actions, not on a developer machine.

1. Set `<Version>` in `WorkshopManager.csproj` (e.g. `1.3.0`, or `1.3.0-beta.1`
   for a pre-release) and commit it.
2. Tag the commit with the same version prefixed by `v` and push the tag:
   `git tag v1.3.0 && git push origin v1.3.0`.
3. The workflow builds on a clean runner, checks that tag, project file and
   the version stamped into the executable all agree, and prepares the
   release as a **draft**. A version suffix such as `-beta.1` marks it as a
   pre-release automatically.
4. Review the notes on GitHub and publish. Publishing is what makes installed
   copies offer the update, so it is deliberately a separate step.

If the tag and the project version disagree, the run fails before building.

Without pushing a tag, from the **Actions** tab: *Build and release* → *Run workflow*.

- With no option ticked it only builds - a test build to download from the run.
- With **release** it tags the chosen branch's commit with the version from the project file and prepares the draft, just like pushing the tag. It refuses a version whose tag exists already.
- With **publish** as well, a pre-release is published right away. That needs its notes in `docs/release-notes/v<version>.md`. A stable release always stays a draft.

Release notes are taken from `docs/release-notes/v<version>.md` whenever that file exists; otherwise GitHub generates them.

## Contributing

Contributions are welcome! Please feel free to submit a Pull Request.

1. Fork the project
2. Create your feature branch (`git checkout -b feature/AmazingFeature`)
3. Commit your changes (`git commit -m 'Add some AmazingFeature'`)
4. Push to the branch (`git push origin feature/AmazingFeature`)
5. Open a Pull Request

## License

Licensed under the [Apache License, Version 2.0](LICENSE).

You are free to use, modify and redistribute this software, including
commercially. In return the license asks that you keep the copyright and
license notices, state which files you changed, and accept that the software
comes with no warranty. It also grants you the relevant patent rights.

**Not included:** the application icon, the knight's helmet
(`assets/icon/`, `Resources/app.ico`). All rights to it are reserved; forks
and other works based on Workshop Manager need an icon of their own. See
[NOTICE](NOTICE).

Versions up to and including 1.1.0 were published under CC BY-NC 4.0. Anyone
who received a copy under that license keeps those rights; everything from
here on is Apache 2.0.

## Acknowledgments

- [SteamCMD](https://developer.valvesoftware.com/wiki/SteamCMD) by Valve Corporation
- Script generator and tools hosted at [softknight.de](https://softknight.de)

## Support

If you encounter any issues, please create an issue in the [GitHub issue tracker](https://github.com/Vijabei/SteamWorkshopManager/issues).

**Like Workshop Manager?** A ⭐ on GitHub helps more than it seems. Free code signing for open-source projects is granted only to projects that are visibly in use, and stars are one of the signs that count. A signed app is the way to get rid of the "Windows protected your PC" warning on first start.
