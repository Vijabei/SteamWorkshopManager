# softknight.de: what to update for Workshop Manager 1.4.0

For the agent that maintains softknight.de (repository `Vijabei/steamcmd-generator`). Written 24 December 2026 from the page as it was that day. The facts below are taken from the release notes, [`docs/release-notes/v1.4.0.md`](../release-notes/v1.4.0.md); when in doubt, they win.

## Timing

- **1.4.0 is published by Vijabei on 25 December 2026.** Until then it is a draft: the links below return 404, and the site keeps its "arrives on December 25" announcement.
- Make the changes below once the release is public: https://github.com/Vijabei/SteamWorkshopManager/releases/tag/v1.4.0

## Facts to use

- **Version:** 1.4.0 (stable). Release page: https://github.com/Vijabei/SteamWorkshopManager/releases/tag/v1.4.0, download `WorkshopManager-v1.4.0-win-x64.zip`. Latest release, always: https://github.com/Vijabei/SteamWorkshopManager/releases/latest
- **Requires** 64-bit Windows and the [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0).
- **Updating:** people on 1.1, 1.2 or 1.3 are offered the update by the app on its next start.
- **Licence:** Apache 2.0, free and open source (unchanged).
- **Screenshot:** a current one is in the repository as `docs/screenshot.webp` (dark theme, install mode). On the main branch from 25 December: https://raw.githubusercontent.com/Vijabei/SteamWorkshopManager/main/docs/screenshot.webp
- **Roadmap:** https://github.com/Vijabei/SteamWorkshopManager/blob/main/docs/ROADMAP.md (on main from 25 December)

## Changes on the home page

1. **Christmas banner.** It lists three of the four main points. **Missing: downloads with your own Steam account.** Suggested bullet:
   > Mods that cannot be downloaded anonymously - for games you have to own - now download with your own Steam account. You sign in once in SteamCMD's own window; the app never sees or stores your password.

   From 25 December the banner can say that 1.4 is out, e.g. "Workshop Manager 1.4 is here", with a link to the release.
2. **Section "Workshop Manager 1.3".** Rename to **"Workshop Manager 1.4"** and bring the feature list up to date. The current points stay true; change and add:
   - "optional archiving mode" → **two modes: "Install for games" (mods laid out the way the game expects) and "Archive" (an archive folder of its own: folders named by title, Workshop dates, preview image, link to the Workshop page, info file, a folder per collection, optionally the gallery images)**
   - **required mods and DLC are checked automatically; missing mods are offered and added with one click**
   - **choose which linked collections to include**
   - **downloads with your own Steam account where anonymous downloads fail - the password stays with SteamCMD**
   - **help beside every setting, sortable columns, text size from 90 to 150 %, dark and light theme**
3. **"Latest" line** ("Latest: Workshop Manager 1.3 - optional archiving mode ..."). Suggested:
   > Latest: Workshop Manager 1.4 - an archive mode of its own, automatic requirement checks and downloads with your own Steam account.

## Other pages to check

Not read for this note - please look for 1.3 wording there:

- **Download Tools** (`pages/download-tools.php#workshop-manager`): version number, download link (prefer `releases/latest`), requirements.
- **Guide** (`pages/guide.php#mod-manager-details`): the archiving options moved in 1.4 from one "Archiving" group to a tab of their own, *Settings → Archive mode*; the Steam account is under *Settings → Downloading*. Mods are added, checked and installed from the tab *Mods & Install* (*Mods & Archive* in archive mode).
- **FAQ:** a question about mods that fail with "may require a Steam login" can now point to *Settings → Downloading → Steam account*.

## SmartScreen note (new, any time)

The app is not code-signed yet (an application for free signing was declined
for now: the project is not yet well enough known). On first start Windows may
show "Windows protected your PC" - *Unknown publisher*. The download page and
the FAQ should say, plainly: click **More info**, then **Run anyway**; the
warning only means the file has no publisher signature; the release is built by
GitHub Actions from the public source. The README now has the same section,
"Windows protected your PC". Do not call the app "signed" or "verified".

## Star request (new, any time)

The README now asks, under "Support", for a star on GitHub and says why. The
site may do the same, once and quietly - for instance near the "Get Workshop
Manager" button or in the footer, with a link to
https://github.com/Vijabei/SteamWorkshopManager. Suggested text:

> Like Workshop Manager? A star on GitHub helps more than it seems: free code
> signing for open-source projects is granted only to projects that are
> visibly in use, and stars are one of the signs that count. A signed app is
> the way to get rid of the "Windows protected your PC" warning on first start.

Keep it to one place, no pop-up, no repeated prompts. Do not promise that the
warning disappears at a certain date.

## Please do not announce

These are on the roadmap, not in 1.4.0: an optional Steam Web API key, collecting all mods of an author, a settings page for per-game install folders, a reworked "Load installed library", translations of the app.

## Wording to keep exact

- Password: "the app never sees or stores your password" - true. Do not write "secure login" or similar beyond that.
- Requirement checks: Steam limits how fast its Workshop pages may be read; the app paces itself and can check large lists in steps. Do not promise "instant" checks for large collections.
