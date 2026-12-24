# Open work

Last reviewed 2026-12-21, at the release of 1.3.1-beta.7. Beta work lives
on the `beta` branch (created at 1.3.1-beta.6); the plan is that beta.7 or
beta.8 becomes 1.4.0, and that a roadmap is written after 1.4.0.

## Code signing (SignPath Foundation)

The application form has been walked through; what remains is submitting it
and what follows approval.

- **Project name to give: `SoftKnight Workshop Manager`.** The form asks for a
  name a search engine can identify. Searching "Workshop Manager" does not find
  this project - it returns an unrelated `SecMeyo/WorkshopManager` and a row of
  similarly named tools. With "SoftKnight" in front, softknight.de is the first
  three results.
- **Attribution goes up only after a certificate is issued**, not before. The
  wording is fixed: *"Free code signing provided by SignPath.io, certificate by
  SignPath Foundation"*, on the homepage and the download page, under a heading
  "Code signing policy".
- **Then**: add a signing step to `.github/workflows/release.yml`, between
  packaging and the release. Every signing needs manual approval, which fits the
  draft-release model already in place.
- Disclose if asked: the app's own source is Apache 2.0 and Newtonsoft.Json is
  MIT, but Microsoft's WebView2 SDK ships under Microsoft's own terms rather
  than an OSI licence. True of essentially every Windows app that embeds a
  browser.
- Expectation to keep: signing does **not** remove the SmartScreen warning
  immediately. Since 2024 not even an EV certificate does. It replaces "unknown
  publisher" with a name and starts the reputation building.

## Ideas, not scheduled

- **Deploying to hosted game servers** - written up in
  [ideas/server-deployment.md](ideas/server-deployment.md). The short version:
  FTP/SFTP covers nearly every host with one implementation, provider APIs only
  buy stopping the server and editing config, and the work that actually scales
  is the per-game mod layout.
- **More in the info file, not done yet** (checked 2026-12-03 for #1):
  - *Statistics* - subscribers, favourites, views - come free with the
    details request, but are only meaningful with the date they were read,
    and GSUser43 asked for the download date to stay out of the file. A
    decision, not a technical question.
  - *Change notes* - a page of their own per mod, so one more request each.
    Valuable for an archive; worth it only as an option.
  - *The game's name* - needs the store API, one request per game, not per mod.
- **Translation catalog.** The cross-repo rule asks for every text a person
  reads to go through a catalog, German as the first translation, checked in
  CI. The Workshop Manager has none yet; all texts are inline English.
- **Extract the BBCode parser** as a standalone library. Evaluated earlier, not
  decided. It is self-contained (`BBCode/`), one tree with three emitters.
- **Ko-fi or similar.** Raised once, never pursued.
- **More green.** The accent colour is used sparingly; carry it further. Belongs
  in a session of its own.

## Decide before 1.4.0

- **Default pause between steps.** beta.10 uses 15 mods and 10 minutes;
  5 minutes was a guess. A check of "PZ 42" (105 mods) in steps on
  Vijabei's connection decides: if the log shows "Steam is limiting
  requests" within the steps, the pause goes up before 1.4.0.

- **How far the automatic requirement check goes on large lists.** Steam
  answers about 20 Workshop pages, then refuses for minutes, longer each time
  it is pushed (measured 2026-12-21, see Verified). Since beta.8 the app waits
  and continues, so a collection of 300 mods is checked completely, but at
  the measured pace of about 20 pages per quarter of an hour that takes
  around four hours, during which the built-in browser is refused
  too (same address). Options: keep it; check only the first ~15 on add and
  the rest before installing; or read requirements from the new browse pages
  (next point).
- **Decided 2026-12-23 for the API key (roadmap after 1.4.0):** the user
  chooses. Without a key everything works as now - pages, with the pauses
  Steam forces. With their own key there is no waiting and the data is
  complete. The app ships a step-by-step guide to creating a key. In
  archive mode the key is "strongly recommended" (wording to settle).
  Caveat to state honestly: required DLC is not in the API's answer, so
  with a key it still comes from the mod's page (limited) or is left out.
- **Roadmap after 1.4.0: an optional Steam Web API key.** The official way
  for automated queries, with limits of its own: with a key,
  `IPublishedFileService/GetDetails` answers required items (and very likely
  the gallery) for many mods per request, so large collections are checked
  in minutes. Each user would create their own key
  (steamcommunity.com/dev/apikey - the docs ask for a Steam account and a
  domain name; whether limited accounts are refused is not stated there)
  and keep it in the local settings. Required DLC is not in that
  answer. Not tried: no key on the build machine. Decided 2026-12-21: not
  for 1.4.0, the candidate for after.
  Read 2026-12-23 in the Steamworks reference of `IPublishedFileService`
  (partner.steamgames.com/doc/webapi/ipublishedfileservice): `QueryFiles`
  takes a normal key (no publisher key named) and offers `return_children`
  (required items), `return_previews` (gallery) and `child_publishedfileid`
  ("find all items that reference the given item" - the reverse
  requirement), but no list of ids; at most 1000 results. `GetDetails`, which
  takes ids, is not on that page. Nothing there for required DLC. The other
  methods (Delete, UpdateTags, bans ...) need a publisher key and are of no
  use here.
  Checked 2026-12-23 against Steam itself (`ISteamWebAPIUtil/GetSupportedAPIList`
  without a key): the only key-free Workshop methods are
  `ISteamRemoteStorage/GetPublishedFileDetails` and `GetCollectionDetails`
  (what the app uses - no requirements, no gallery) and
  `IPublishedFileService/GetUserVoteSummary`. `IPublishedFileService/GetDetails`
  without a key answers 401. Terms (steamcommunity.com/dev/apiterms, 2010):
  100,000 calls per day per key; the key is "personal to you", to be kept
  confidential and "not to share it with any third party". So the app must
  never ship a key of its own - each user brings theirs, as an option.
  OAuth tokens need a client id from Valve and are not self-serve.
  Official docs read 2026-12-23: `IPublishedFileService/GetDetails` is not
  documented on partner.steamgames.com (neither on the interface page nor
  in the index); its parameters would come from `GetSupportedAPIList` called
  with a key. The `ISteamRemoteStorage` page documents the two key-free
  methods by their requests only (no response fields, no item limit). The
  Steamworks client SDK (`ISteamUGC`) has what we want - `SetReturnChildren`,
  `SetReturnAdditionalPreviews`, `GetAppDependencies` (required DLC, "soft
  dependencies that are shown on the web") - but it runs inside a Steam app
  through `SteamUGC()`, not in a third-party tool. No Steam connector, plugin
  or MCP server in the Claude directories (checked the same day).
  Probe: `tools/webapi-probe/Check-GetDetails.ps1` (PowerShell, runs on
  Windows as it is). With the user's own key - from STEAM_WEBAPI_KEY or asked
  for hidden, sent only in the `x-webapi-key` header - it lists the
  parameters of GetDetails and QueryFiles from `GetSupportedAPIList`, calls
  GetDetails for VEF, P226, Oshkosh and Milira Race with every optional part,
  prints children, previews and all field names, checks them against the
  Workshop pages and saves the answers (no key in them) in `output/`. Run here
  only with a dummy key: the list came back key-free only and GetDetails
  answered 401, as expected; the key appeared in no output.
  **Run by Vijabei with his own key, 2026-12-23** (answers in the session,
  not in the repo):
  - `GetDetails` answered all four mods in one request. `children` matched
    the Required items of every page: VEF -> Harmony 2009463077, Oshkosh ->
    that DAMN Library 3171167894, Milira Race -> 839005762 and 2988801276
    (the page lists the same two). Children carry ids only, no names.
  - `previews` matched the galleries: P226's four images with the same URLs
    the page parser finds, plus each image's original file name and size -
    better than the page, where the CDN sends no name for two of the four.
    Oshkosh: 21 images and one `preview_type` 2 with an `external_reference`
    (not an image). VEF has no gallery and no `previews` field.
  - No field for required DLC. Milira Race needs Royalty and Biotech (its
    page lists them); the answer says nothing about it.
  - Steam's method list for the key: GetDetails parameters as used;
    `QueryFiles` can filter by required DLC (`appids_required_for_use`) but
    does not return it; `GetUserFiles` lists a user's files by SteamID with
    `return_children` / `return_previews` - the clean way to GSUser43's "all
    mods of an author". No dependency method.
  - Not seen: how many ids one GetDetails call takes, and the daily limit in
    practice. Authors under "Created by" (several people) are page-only; the
    API names the publishing account.
- **The new browse pages carry what the item pages carry, for 30 mods at
  once.** Since May 2026 they embed each listed mod's data as JSON: title,
  `children` (the required items) with `num_children`, previews, statistics.
  For the 20 popular RimWorld mods read on 2026-12-21, `num_children` matched
  the required items on each item page. A way to need far fewer requests -
  for the roadmap, not for 1.4.
- **The daily Workshop page check runs only from main.** GitHub starts
  scheduled workflows from the default branch only, so
  `.github/workflows/workshop-canary.yml` begins with the merge of 1.4.0.

## Tested on Vijabei's computer through Remote Control (2026-12-23, beta.10; fixes released in beta.11 the same day)

The session was attached to `B:\Workshop ModManager`; Vijabei clicked, the
session measured on disk.

- P226 (884461846) archived with the gallery: 4 images, sizes equal to the
  Web API's; mod folder, info file and link dated 2017-03-16 05:21:30 UTC.
  Images 03/04 dated 2017-03-16 05:28; images 01/02 dated 2025-04-24 10:44 -
  the date Steam's image server sends for those two, the same two it sends
  no file name for. Decided: note the source in the info file - a
  "Gallery Dates" line since beta.11 (on `beta`).
- Image 03 deleted (gallery folder date put back, as after a refusal by
  Steam), archived again: only image 03 came back, identical hash and dates,
  every other file untouched, log "1 image(s) saved now".
- Found: the info file came back 9 bytes shorter - rewriting it turned the
  description's "\r\n" into "\n". Fixed on `beta` (only the header is
  rewritten), harness-tested; comes with beta.11.
- Update test of P226 ("Time Updated" lowered by one): failed. With "Clean up
  workshop files" on, the earlier run had deleted
  `B:\steamcmd\steamapps\workshop\content\4000` but left
  `appworkshop_4000.acf` listing 884461846; SteamCMD answered "Success.
  Downloaded item ... (9279329 bytes)" at once without downloading, the
  app found no files and reported "Failed". This is the risk the
  "Not yet tested" list carried since 1.3. Fixed on `beta`: the cleanup
  removes the record with the content, and before a download a record that
  lists mods without files is removed. Harness: a fake SteamCMD that lies
  while the record exists - first run and a second run after cleanup both
  install.
- Update test, run again after removing `appworkshop_4000.acf` by hand:
  installed without error; all four images and the extra file
  `99 - test.jpg` kept (no image downloaded again), no `.previous` or
  `.installing` left, mod folder and info file on 2017-03-16 05:21:30 UTC,
  "Time Updated" back to 1489641690, gallery record intact. Found: the extra
  file's creation date was set to its modification date (the app restored
  one date into both fields). Fixed on `beta`: both dates are kept. Only
  Windows can show creation dates - to check with beta.11.
- **beta.11, same afternoon:** an update of P226 with "Clean up workshop
  files" on and the stale `appworkshop_4000.acf` from beta.10 still there:
  noticed and removed, P226 really downloaded (6 s), "1 installed, 0
  failed", the `.acf` gone after the cleanup; `99 - test.jpg` kept its
  creation date; info file with "Gallery Dates". Refusal simulated (image 02
  removed, marked missing with an unreachable address): the end message
  offered "Try again now?", "Yes" retried only that image and said "Still
  incomplete"; with the real address back, the next run fetched image 02,
  identical to the kept copy, all dates kept. A genuine 429 could not be
  provoked on purpose.
- **Info file, beta.11:** VEF archived on its own - all new lines, eight
  "Created By" with profile links, Harmony with link, "Written By ...
  beta.11", no installation date, dated by the Workshop. Old form simulated
  ("Requirements Checked: no", Harmony line removed), archived again: VEF
  skipped, requirements recorded, description byte for byte the same (all
  123 CRLF kept), both file dates unchanged - the beta.11 fix holds.
- **"Load installed library" still showed "Mangled ..."** with beta.11, and
  *Check requirements* did not change it: names were refreshed only during
  a check, and library mods count as checked. Fixed on `beta` for beta.12:
  loading the library and *Check requirements* refresh the names (one Web
  API request) and save them to the library; the next run rewrites info
  files whose requirement lines differ. Harness: stale name replaced,
  description and date kept, no rewrite once the names match.
  Confirmed with beta.12 on Windows the same day: loading the library
  logged "Brought the names of required mods up to date for 17 mod(s)";
  `library.json` went from 17 "Mangled" lines to none and was saved at once.
- **Install mode, beta.12:** P226 installed into an emptied test folder:
  "Installation Date" present, info file beside the folder `884461846`, no
  gallery lines, file dated at the installation. The date followed the
  Windows language ("23.12.2026 16:19:14") unlike the other dates in the
  file; Vijabei decided on one form. On `beta` for beta.13:
  "2026-12-23 16:19:14", local time; harness checks it under de-DE and en-US.
- **Browser module, beta.12:** subscription list of 183 mods over several
  pages - Steam said 183, the app collected 183, so the 30-per-page
  assumption holds; the open question from beta.7 is settled. Author list
  (Mikethemic) gave "No workshop items were found" as expected (known gap),
  "Open in workshop browser" and following a link in a description worked.
  Seen in the log: "11 of 183 mod(s) declare some" with 170 left for later -
  misleading; on `beta` for beta.13 it counts only checked mods (built, not
  run: the line is written by the window, which needs Windows).
- **Subscriptions per page:** Vijabei noticed Steam offers 10/20/30 per
  page (`numperpage` in the address). The collector counted pages for 30 but
  fetched with the size on screen: 70 of 183 at 10, 140 at 20 (reproduced
  with the old script in Node against a fake 183-item list). Fixed on `beta`
  for beta.13: every page fetched with 30; the same Node test finds 183 at
  10, 20, 30, no size given, and starting from page 3 or 7.
  Confirmed with beta.13 on Windows: the subscription list collected with
  "Per page: 10" gave 183 mods (13 from the library + 170 left for later).
- **New Workshop design, beta.12:** so far only the per-game overview
  (`steamcommunity.com/app/<appid>/workshop/`) and the quick view use it;
  "Home", item pages and collection pages are still the old design. Adding a
  mod and a collection, the quick view (button stays inactive) and
  back/forward behaved as expected. The canary watches item pages; when
  Steam moves those to the new design, it is the first to notice.
- **Install mode, beta.13:** P226 with "Time Updated" lowered by one and a
  stray file in its folder: the update check reported it without adding it
  again; the install removed the stray file, restored "Time Updated", left
  no `.previous`/`.installing`, and wrote "Installation Date: 2026-12-23
  18:07:55" (new form confirmed). The new summary line appeared as "0 of 1
  checked mod(s) declare some".
  After a restart the list was empty (lists are not stored, by design);
  P226 added again showed "Installed" at once, found through the info file
  beside its folder. Open for the roadmap: keep the lists across a restart?
  (Not stored on purpose so far, so no old list gets installed by mistake.)
  "Load script..." with a softknight.de script of 149 lines (Project
  Zomboid, no duplicates): 149 mods listed, titles loaded; the summary read
  "11 of 17 checked mod(s) declare some, 132 not checked yet" - the beta.13
  log line confirmed on Windows.
  Update while the mod file is held open (as a running game would, opened
  read-only with read sharing): the download worked, moving the folder
  failed with "Access ... is denied"; the installed version stayed byte for
  byte, no `.installing`/`.previous` left, "Time Updated" unchanged, so the
  update is still offered. Found: the row said "Failed", but the end message
  and the log counted it as installed. Fixed on `beta` for beta.14: a mod
  that fails after its download counts as failed (harness: fails with the
  old code, passes with the new).
- **Linked collections that link each other, beta.13:** Vijabei added
  "Misstall's Collection" (3333057815; links "Aliaile Race Collection" and
  "My Race Mods", which link back) and kept only Aliaile: all 21 mods came.
  Cause: the tree was read depth first, so "My Race Mods" ended up under
  Aliaile and the window offered only Aliaile. Fixed on `beta` for beta.14:
  a collection claims all its direct links before reading any of them.
  Read with the app's code, old vs new: Bare Essentials (3146453018) offered
  1 (choosing it: 272 mods) vs 2 (Graphics only: 147); MW Base (3202750749)
  1 vs 3. For Misstall's the 21 stay right even now - Aliaile's 6 mods are
  all in "My Race Mods", whose other 3 are in Misstall's own list; my pick
  of that test collection was poor.
- **After 1.4.0 (Vijabei):** put the linked-collection behaviour as a whole
  to the test - what the window offers, how deep, overlaps between
  collections, and where shared mods are filed.
- **After 1.4.0 (Vijabei): selection in the mod list.** He marked the
  Aliaile mods and pressed "Archive Mods"; all mods in the list were
  archived. "Install/Archive Mods" always take the whole list, while
  "Check requirements" takes the marked mods if any are marked. Decide
  whether a selection should limit installing/archiving too, and how the
  button shows it (e.g. "Archive 6 selected").
- **"Cancelled by user" without a click, beta.13:** archiving Misstall's
  collection stopped 38 s after "Installing mod 3250588215 (Misstall's
  Armory)" started its gallery, with "Installation was cancelled by user" -
  no confirmation question, which a click on Cancel during a run asks first.
  Cause: HttpClient reports its 30 s timeout as TaskCanceledException, and
  every catch in the app rethrows OperationCanceledException as a cancel.
  Fixed on `beta` for beta.14: all HTTP calls go through HttpCalls.Run, which
  turns a timeout (token not cancelled) into a TimeoutException. Harness
  with a server that accepts and never answers: old code threw
  TaskCanceledException after 30 s, new code logs "did not answer in time",
  keeps the image as missing and finishes.
- **Collection folders, beta.13 (Misstall's + Solar's):** both collections
  side by side; each with `collection_<id>.info`, preview, background and
  link, text files on the Workshop date, pictures on their upload date;
  "[Aliaile Race Collection]" as a subfolder with its own details and its 6
  mods; requirements (Harmony, HAR, VEF, Facial Animation) filed into the
  collection folder of the mod that needs them; "21 installed, 11 skipped,
  0 failed". Found: (1) "Misstall's Armory" twice - the run stopped by the
  timeout after the files were in place, before the info file; the next run
  took the folder for a foreign one and archived "Misstall's Armory
  [3250588215]" beside it. Fixed on `beta` for beta.14: a stopped mod whose
  files are in place gets its info file before the run stops (harness:
  old code makes "[884461846]" beside, new code recognises it and fetches
  the 4 images). (2) Collection text files dated only after the pictures,
  so during a 7-minute Steam wait they showed today's date (seen at 19:22,
  right at 19:29); now dated first (harness: stopped during the pictures,
  old code leaves today's date, new code the Workshop date).
- **Locked file, beta.14 (archive, P226):** "Archived: 0, Failed: 1", row
  red, log "0 installed, 0 skipped, 1 failed"; the mod file byte for byte
  the same, gallery of 4 kept, folder on the Workshop date, no leftovers,
  update still offered - the beta.14 count fix holds on Windows. The message
  still said "Failed items may require a Steam login", which does not fit a
  locked file. On `beta` for beta.15: the message tells download failures
  from mods that could not be put in place (new count FailedAfterDownload;
  harness checks the count, the wording is built but needs Windows).
- **Bare Essentials Pack, beta.14:** the window offered both linked
  collections (131 and 210 mods) - the beta.14 fix holds on Windows. Seen in
  the screenshot: "Graphics  UI Upgrade Pack" - WinForms hid the "&" as a
  mnemonic. On `beta` for beta.15: UseMnemonic = false on every label and
  checkbox that can show Steam text or addresses (dialogs, detail pane,
  messages, status lines, settings). Built; needs a look on Windows.
- **Cancel during a download, beta.14:** RimWorld list of 272 mods, "Not
  now" for the check, Cancel with confirmation while SteamCMD downloaded:
  "Installation was cancelled by user" 51 s after the start, SteamCMD
  stopped (no process left), nothing half-installed in the archive (the
  cancel came during the download); 3 raw downloads stay in SteamCMD's
  folder, as before. All rows back on "Pending" (Vijabei) - the cancel fix
  from beta.11 holds on Windows; the open pre-1.4 item is done. Found: the 5 mods gone from Steam
  (all confirmed "not found" by the API) were logged as "has no game id" and
  counted under the Steam-login hint. On `beta` for beta.15: logged as "no
  longer on the Workshop", row stays "Removed from Steam", own count in the
  end message (harness).
- **"New in beta.8 to 10", beta.14 (Vijabei):** Ctrl+A with and without a
  filter, Cancel during a check (immediate, no question, no "installation
  was cancelled" before an install), no link preview left, caution colour in
  both themes, "Checking many mods" with 15 and 10 minutes, "Remember my
  choice" and its setting, Oshkosh without "Mangled", the Downloading page
  in two sections without the browser switch, settings window clean at
  every text size (no scrolling at 1440p) - all passed. "In steps" is being
  run now; Steam's limit was reached during it.
- **After 1.4.0 (Vijabei): in-app help.** A small info button (i in a
  circle) beside settings such as "Mods per step" and "Pause", explaining
  the details in a pop-up or on hover. Vijabei asked for it before 1.4.0:
  on `beta` for beta.15 - HelpIcon (drawn "i" in a circle, tooltip on hover,
  message on click/Enter/Space, accessible name "Help: ..."), texts for all
  18 settings in SettingsHelp.cs, ready to move into the translation
  catalog as a whole. Name column grows with the text size; window 740 wide.
  Harness: every icon has a text and none is unused; tooltips wrap at 70
  characters without losing a word. Needs a look on Windows (all text sizes,
  both themes).
- **More of the list, confirmed by Vijabei (beta.14):** mode switch locked
  during a run, end message comes to the front, progress bar fills, status
  text not cut, every settings tab names its mode, text sizes fit everywhere
  (1440p), Ctrl+Tab switches tabs. Dark theme: right of the "Requires"
  header a white strip - the 4 px the stretched last column leaves free,
  wider while a column is being dragged; the header is a native window and
  repainted it in system colours. On `beta` for beta.15: HeaderFiller
  subclasses the header window and paints the free part after every
  WM_PAINT. Checked on Rechenkraft with a small test window built from the
  same class (temp folder, not the app): without it the strip is white,
  with it dark, also after a column is narrowed.
- **Stepped check, beta.14 (replaces the "PZ 42" item):** 98 mods, steps of
  15, 10 minutes apart. Start 20:38:55, last page 21:42:00 - 7 steps and 6
  pauses, which is the whole time, so Steam did not refuse once (waits were
  not logged yet; the duration shows none). 97 looked up, 7 from the
  library, 2 not read. Decision for 1.4.0: keep 15 / 10 as the default
  (pending Vijabei's word).
  The 2 not read (3429790870 "Tomb's Player Body Overhaul", 3831390901
  "Readable HottieZ ...") were logged as "not in the layout this version
  reads". Cause: Steam's mature-content warning in place of the page for
  anyone not signed in. Five in a row would have stopped the check as a
  layout change. On `beta` for beta.15: recognised as ContentWarningException
  (own log message, not counted towards the stop); waits for Steam are now
  logged. Vijabei decided: 15 / 10 stays the default for 1.4.0, and such
  pages are read anyway. The "View Item" button only sets the cookie
  wants_mature_content_item_<id>=1; the page client now sends it for the
  page it asks for (added before, expired after each request, so the
  container does not fill up). Live from the container with the app's code:
  3429790870 (1 requirement, 9 images), 3831390901 (4 images), P226 and VEF
  as before; full live harness passed.
- **Issues, 2026-12-23 (Vijabei's word):** #3, #6, #7, #10, #11 and #12
  commented (confirmed on Windows, ships with 1.4.0), closed as completed
  and locked as resolved. Still open: #5 (narrow window and minimise not
  checked yet), #4 (feedback thread until 1.4.0), #8 and #9 (roadmap).
- **Help icons, beta.15 (Vijabei):** work and look right; a little too big.
  On `beta` for beta.16 / 1.4.0 RC1: 0.8 instead of 1.05 of the text line,
  the "i" a little larger within the circle so it stays legible. Built;
  needs a look on Windows.
- **Next build is 1.4.0 RC1 (Vijabei, 2026-12-23),** not beta.16: notes in
  docs/release-notes/v1.4.0-rc.1.md. The workflow publishes 1.4.0-rc.1 as a
  pre-release; SemanticVersion puts it above 1.3.1-beta.15. Header strip in
  the dark theme and the "&" in titles ("Graphics & UI Upgrade Pack")
  confirmed with beta.15. #5 confirmed (wrap in a narrow window, minimise
  and restore) and closed. Before RC1: Cancel during a pause.
- **Dark scroll bars (Vijabei, before RC1):** Theme.ThemeScrollBars sets
  the window theme "DarkMode_Explorer" (null in light mode) on the list, the
  multi-line text boxes and the description, then redraws the frame. Tested
  on Rechenkraft with a test window (temp folder, deleted after): list and
  text box dark with the theme alone; the rich text box stayed light until
  the frame was redrawn; "DarkMode_CFD" did not darken the text box.
- **Cancel during a pause** confirmed with beta.15 - the last check before
  RC1.
- **Sortable columns (Vijabei, for RC1):** ModSort orders the list shown by
  the clicked column (sizes/dates by value, ids by number, text ignoring
  case, ties in the order of adding); a second click reverses; the header
  draws a small accent-coloured triangle (column Tag). Install order is the
  list's own order, untouched. Columns are made at least as wide as their
  name plus arrow (measured at start, any text size). Harness: 8 sort
  checks. Test window on Rechenkraft (deleted after): arrow drawn; "Game",
  "Mod ID" and "Updated" were cut short until the measured minimum width.
- **1.4.0 RC1 published 2026-12-23;** sorting confirmed by Vijabei. The
  test list now opens with a compact "1.4.0 RC1 - offene Punkte": dark
  scroll bars, smaller help icons, light theme look, Log tab past 32,767
  characters (Vijabei: important), drop-down lists, Windows scaling,
  Largest on 1080p, gallery warning, optional "mods" subfolder; after the
  release close #4 and write the roadmap.
  Dark scroll bars, the smaller help icons and the light theme confirmed
  with RC1; "Largest on 1080p" dropped (no such screen; fine at 1440p).
  Drop-down lists in both themes and the gallery warning confirmed;
  Windows scaling 125/150/200 % dropped (Vijabei: whoever sees a problem
  opens an issue). Left before 1.4.0: the Log tab past 32,767 characters;
  optional: a mod with its own "mods" subfolder.
- **Log test, RC1:** subscription list (294 mods, several games) installed
  into a throwaway folder: 282 installed, 12 failed (4 gone from the
  Workshop, logged as such; 8 not downloadable anonymously, among them 6 of
  game 4348910); a second run skipped all 282. Session log 184,860
  characters, 1,813 lines; the Log tab showed the same last line
  ("Library now holds 329 mods ...") - passed. Vijabei deletes the
  throwaway folder himself; its 282 library entries stay (library design,
  roadmap).
- **1.4.0 RC2 published 2026-12-24** with the record fix. To check: a few
  mods never downloaded before - no "SteamCMD's record ..." warning.
- **SteamCMD login (Vijabei, 2026-12-24) - for RC3.** Today every download
  uses "login anonymous"; mods of games that need ownership fail (8 in the
  log test, 6 of game 4348910). Decided: in RC3; by default the account is
  used only as a second try for mods that fail anonymously, switchable to
  "always" in the settings. Open: how to sign in. Valve's wiki (text pasted
  by Vijabei): Steam Guard is needed "only the first time you log in (as
  well as when you delete the files where SteamCMD stores the login
  information)"; "A user can only be logged in once at any time (counting
  both graphical client as well as SteamCMD logins)"; its script example
  puts "login <username> <password>" in plain text, and it recommends a
  separate account. Plan: the app never sees or stores the password - the
  user signs in once in a visible SteamCMD window, scripts then use
  "login <username>" with @NoPromptForPassword 1. Tried by Vijabei on
  2026-12-24: after one sign-in in SteamCMD, "+@NoPromptForPassword 1
  +login <name> +quit" answered "Logged in OK" without a password, and the
  Steam client and the web stayed signed in.
  Built on `beta` for RC3: SteamAccount (name check: letters, digits,
  underscore; login line; sign-in failure and success lines; masking the
  name as <account> in the log; password-free CheckAsync; OpenSignInWindow
  "+login <name> +quit" in a visible window). Settings: "Steam account",
  "Sign in...", state line, "Use the account" (Only for mods that fail
  without it / For every download), help icons; window 820 high. Runs:
  default = anonymous with retries, then one signed-in run for the rest;
  "always" = signed in from the start; a failed sign-in is warned once,
  the rest of the run goes anonymous, the end message asks to sign in
  again. Harness with two fake SteamCMDs: 16 checks passed.
  RC3 published 2026-12-24; signing in from the settings confirmed by
  Vijabei on Windows.
  First real run with RC3 (mod 3839831740 of game 4348910): failed - the
  settings held no account name, because the window had been closed
  without "Save" after "Sign in..."; and "SteamCMD's record ..." was
  logged again on each retry: SteamCMD notes a failed download under
  "WorkshopItemDetails" (seen in its appworkshop_4348910.acf), and the RC2
  check searched the whole file. Fixed on `beta` for RC4: a working sign-in
  is saved at once; only "WorkshopItemsInstalled" counts (harness with a
  copy of that record).
  Then, still with RC3 and the name saved: anonymous three times, "Trying 1
  mod(s) again with the Steam account", signed in, installed - the account
  download works on Windows. Name masked; but SteamCMD also logs the Steam
  ID ("[U:1:...]") - masked as well for RC4. Vijabei: the column lines in
  the empty part of the list (from DarkMode_Explorer, RC1) do not fit the
  clean look. Test window on Rechenkraft (deleted after): no theme / CFD =
  no lines but light scroll bar; Explorer / ItemsView = dark bar with
  lines; Explorer plus painting the area below the last row = dark bar, no
  lines, also for an empty list. Built into Theme (EmptyAreaFiller) for RC4.
  RC4 published 2026-12-24. Log check on Windows: mod 3831464547 (game
  4348910) failed anonymously three times ("No Connection"), then "Logging
  in using cached credentials", "Logged in OK", installed; no "SteamCMD's
  record" warning, account name and Steam ID only masked. Saving without
  "Save" and the empty list area confirmed by Vijabei - RC4 passed.
- **1.4.0 prepared 2026-12-24:** version 1.4.0, notes in
  docs/release-notes/v1.4.0.md (everything since 1.3.0, thanks to GSUser43
  and kianasimp). The workflow tags the commit and creates a draft;
  Vijabei publishes it on GitHub. After that: merge `beta` into `main`
  (starts the daily canary), close #4, write the roadmap.
- **"Cancelling..." stayed after a cancelled run (found in Vijabei's README
  screenshot, RC4, cancel at 11:18:46):** CancelInstallation called
  Cancel() and only then set the status; Cancel() can run the whole
  wind-down at once on the UI thread - "Ready" included - so "Cancelling..."
  overwrote it. Also, "Yes" after the run had ended cancelled nothing but
  set the status. Fixed on `beta` (after the 1.4.0 draft): status first, and
  nothing once the run is over. Test program on Rechenkraft (deleted
  after): old order leaves "Cancelling...", new order "Ready".
  Vijabei deleted the first 1.4.0 draft and its tag (this session may not
  edit releases or delete tags); 1.4.0 rebuilt from `beta` with the fix.
  README screenshot replaced by Vijabei's new one (docs/screenshot.webp),
  install path pixelated, empty status line.
- **2026-12-24, before the release on the 25th (Vijabei):** publishing the
  1.4.0 draft and merging `beta` into `main` wait until the 25th
  (softknight.de announces 1.4 for that day). #4 commented and closed
  (not locked). Roadmap written: docs/ROADMAP.md - library rework, wrong-
  folder warning, lists across restarts, selection limits a run, progress
  per mod, per-game folders (#9), linked collections review with previews
  (#8), optional Web API key and all mods of an author, translations,
  Created By for every mod, GMod .gma names, same-named mods, server
  deployment as an idea.
- **Download log (Vijabei, 2026-12-24).** GitHub counts downloads per
  release (1,597 in all on 24 December, 1,211 of them 1.3.0) but keeps no
  history. .github/workflows/download-stats.yml runs every Monday 06:17 UTC
  (and by hand), runs .github/scripts/download_stats.py and commits
  downloads.csv (one row per release and run) and a README overview with
  the growth since the last run to the branch "stats" - nothing else on
  that branch. Counts are downloads, not installations; the app's updater
  downloads a release too. Scheduled runs start once the workflow is on
  main. Script tried here against the live counts, twice (growth column).
  Telemetry from the app (opt-in) not pursued for now.
- **App icon (Vijabei, 2026-12-24, after 1.4.0 was built):** his own knight's
  helmet, rights with him. assets/icon/workshop-manager-icon.png (805 px,
  transparent) -> Resources/app.ico (9 sizes, 16-256); ApplicationIcon in
  the project, embedded as WorkshopManager.app.ico, Theme.AppIcon set on
  every form in Theme.Apply. Checked: the built exe holds RT_GROUP_ICON with
  all 9 sizes. Not yet seen on Windows. Comes with the first build after
  1.4.0. Licence decided by Vijabei: all rights reserved, not Apache 2.0 -
  stated in NOTICE, README (License) and assets/icon/README.md. Found: "SteamCMD's record ... listed mods whose files are gone"
  24 times - ForgetStaleWorkshopState removed the record whenever a mod of
  the batch had no files, which is true of every mod about to be downloaded.
  Fixed on `beta` (for RC2): only when the record lists such a mod (harness:
  old code fails the "new mods" case, new code passes all three).
- Seen in passing: Garry's Mod legacy addons arrive as
  `<manifest>_legacy.bin`; the Web API names the original `.gma`. Roadmap.

## "Load installed library" and the install run (found 2026-12-21, to look at closely)

Vijabei loaded the library with the install folder set to
`B:\SteamLibrary\steamapps\workshop\content\252490` (Steam's own Workshop
folder of another game) and got Project Zomboid mods (108600). What the code
does, read but not yet changed:

- **"Load installed library" is not "what is in this folder".** It lists
  the app's library - every mod ever installed with the app, any game, any
  folder - plus the info files found in the current folder. A run then
  installs all of them into the current folder. The name promises less than
  it does.
- **Install mode has no guard against a game's or Steam's own folder.** The
  warning about game folders only covers archiving; installing into
  `steamapps\workshop\content\<other app>` goes ahead.
- **The two install folders.** The main window and Settings → Downloading
  show the same value (the window writes it to the settings before the
  dialog opens and reads it back after). Per-game folders (#9) do not exist
  in the dialog yet, so one folder serves every game in the list.
- **No progress per mod while downloading.** A whole batch (default 30) is
  set to "Downloading" before SteamCMD starts, and the bar moves only when a
  mod is installed. SteamCMD reports "Success. Downloaded item <id>" per
  mod; the app only logs it.
- **Bug: rows stay "Downloading" after Cancel - fixed on `beta` after
  beta.10.** Cancel ended SteamCMD, but nobody reset the rows, and
  `RefreshInstalledStatus` skips rows that say "Downloading". Now
  `InstallModsAsync` puts them back to "Pending" when a run is cancelled or
  fails, and the window does the same before its refresh. Harness: a run
  against a fake SteamCMD that waits, cancelled after 3 s - all three rows
  went Downloading, then Pending, and the list was told each time. Not
  seen on Windows.
- **Requires column of the Project Zomboid mods** showed "that DAMN Library -
  Mangled animated parts are a base game issue." Checked 2026-12-21: not the
  parser. The page of '86 Oshkosh P19A (2566953935) lists only "that DAMN
  Library" in its Required items block, and neither that page nor the
  library's own (3171167894, updated 2026-12-16) contains "Mangled". Most
  likely the required item's title carried that notice when those mods were
  checked, and the library kept the name of that day. Confirmed the same
  evening: a fresh archive run wrote the old name again, because the check
  reuses the library's requirements for an unchanged mod. Since beta.8 the
  names are refreshed through the Web API. Still open: a mod checked from the
  library gets no "Created By" lines when the library has no authors for it.

## To research

- **Mods with the same title** (#1, 29 November). Expected to be impossible
  to mix up: with folders named by title, a second mod whose title is taken
  gets `Title [id]` (`NewFolderName` in `InstallationService.cs`), and the
  naming does not depend on the operating system. GSUser43 had no example;
  Vijabei wants to look into it. To confirm: archive two mods with the same
  title from one collection on Windows and check both folders.

## Not yet tested

The install path is now covered end to end (see below). Still unexercised:

- **beta.8 on Vijabei's connection (2026-12-21):** "PZ 42" (105 mods) - the
  refusal came after about 20 mods there as well, and the waits grew to
  8 minutes before the test was stopped. Waiting it out is no way to check
  a large collection; hence the browser session below.
- **beta.9 on Vijabei's connection (2026-12-21):** pages were read through
  the browser session (log confirms), and the refusal still came after
  about 20 mods. The session does not lift the limit.
- **What the limit covers (measured 2026-12-21 from the build machine):**
  only the item pages (`sharedfiles/filedetails`). While they were refused
  with 429, the new browse pages, the Workshop home of a game and profile
  pages (`myworkshopfiles`) answered 200. Requests shaped like a navigation
  instead of a plain request got two more pages through, then were refused
  as well. That is why browsing in the built-in browser seemed unaffected.
- **Reading pages through the browser session - removed again on `beta`
  after beta.9.** It did not lift the limit, and making automated requests
  look like a person browsing would work around a protection Steam put
  there on purpose, with the user's sign-in at stake. Decided 2026-12-21:
  respect the limit. What it was, for the record -
  built on Linux only and never run: `BrowserPageFetcher` starts an invisible
  WebView2 on the visible browser's environment, opens
  `steamcommunity.com/robots.txt` and fetches each page there with
  `fetch(..., same-origin)`. To see on Windows: the log line "Workshop pages
  are read through the built-in browser's session" after start; a check of
  "PZ 42" (105 mods) signed in and signed out - how many pages before a
  refusal, compared with beta.8; the fallback line if it fails; turning the
  setting off and on without a restart. Unknown: whether Steam's higher
  tolerance comes from the sign-in, the browser's cookies or the browser
  itself - the signed-out run tells.
- **Since beta.8, on `beta`**: Settings → Downloading in two sections
  (SteamCMD downloads / Workshop pages), with *Mods per step* and *Pause
  (minutes)* for checking in steps. Not seen on Windows: the taller dialog
  (720) at every text size, the two spinners, and a check in steps using
  values other than 15 and 5.
- **1.3.1-beta.8**, released 2026-12-21, built on Linux only. Layout recognition covered offline
  against 43 saved real pages (see Verified); the pacer has been run against
  live Steam only as far as noted there. Not seen on Windows: the status line
  while waiting ("Steam is limiting requests - waiting 1 minute ..."), Cancel
  during a wait, the message "Workshop pages not readable" (only shows when
  Steam changes its pages - can be provoked by pointing a test build at a
  page in another layout), the caution colour of "none linked" / "not
  checked yet" in the detail pane in both themes.
- **1.3.1-beta.7 (#1, 29 November)**, released 2026-12-21, built on Linux only.
  Windows test list: the Claude Doc "Workshop Manager 1.3.1-beta.7 -
  Windows-Testliste"; the requirement items were all passed by hand on
  2026-12-21. The service side
  is harness-covered against live Steam (see Verified, 2026-12-03). Not seen
  on Windows, because it is UI:
  - *Requirements checked on add*: add a collection, a single mod, a script
    and subscriptions from the browser; the check runs with the controls
    locked and can be cancelled. Then *Install/Archive Mods* with mods that
    were never checked (loaded library): they are checked first.
  - *The requirements dialog*: mod on the left, "requires", the missing
    mods as checkboxes on the right; a mod required by two others moves its
    boxes together; DLC shown but not checkable; All/None; the note on what
    can be found. Added mods are checked in turn, and in archive mode land in
    the collection folder of the mod that needs them. Long lists scroll; large
    text sizes.
  - *Check requirements* button: with nothing missing, the message carries
    the note; with only DLC missing, the dialog shows it with *Close*.
  - *Detail pane*: the new texts for "not checked yet" and "none linked".
  - *End of an archive run with missing gallery images*: the message names
    them, *Yes* fetches only those, the second message says complete or
    still incomplete.
  - *Settings*: the reworded gallery hint fits its row at every text size.
  - Not tried at all: what Steam does when a whole large collection is
    checked on add - one page request per mod, half a second apart.

- **Follow-ups from #1 (18 November), built on Linux only, none of it seen
  on Windows yet:**
  - *Dark theme:* the tab strip and the progress bar now paint themselves
    (`ThemedControls.cs`). Check that no light band is left beside the tabs,
    around the page or at the bottom, that switching tabs by mouse and by
    Ctrl+Tab still works, and that the progress bar fills during an install.
  - *High DPI:* the app is now system DPI aware. Check at 125 %, 150 % and
    200 % scaling: text sharp, nothing clipped - the tabs, the list columns,
    the bottom bar, the settings dialog and the linked collections dialog.
    Moving the window to a monitor with different scaling still stretches
    it, as before.
  - *Linked collections:* add a collection that links to others (one that
    links to none must not show the dialog). Check the counts in the dialog,
    that unchecked collections are left out, and with collection folders on
    that their mods land in `Collection\[Linked title]\`. The assignment and
    the folder layout are covered by a throwaway harness, the Steam lookup
    is not (blocked from the build machine).
  - *Info file:* with Workshop dates on, `mod_<id>.info` has no
    `Installation Date` line any more.
- **Archive mode**, built on Linux only. Covered by a throwaway harness:
  layouts of both modes, per-game folders only in install mode, migration
  of 1.3 settings (archive users start in archive mode with their exact
  options, everyone else stays in install mode, legacy keys are not
  written back), gallery parsing against three saved Workshop pages and one
  real gallery image (original name, upload date). Not seen on Windows:
  - the mode bar: both segments, the blue accent and band in archive mode,
    labels and window title following the mode, the switch disabled while
    installing, each mode keeping its own list and folder across switches
    and restarts
  - the warnings when archiving into a game folder or installing into the
    archive folder
  - an upgrade from 1.3.x with archiving options on: the one-time notice,
    start in archive mode on the old folder
  - a whole archive run with the gallery on, including the dates of the
    gallery images after Workshop dates are applied. Not tried: what Steam
    does after many hundred page requests - the 429 handling is written
    against the documented status code, never seen
  - a game with a `mods/` folder in archive mode: it now gets a folder of
    its own instead of being merged
- **1.3.1-beta.6 (#5, #10, #11, #12)**, UI only, built on Linux only, not
  seen on Windows: start a run, switch to another program, and check that
  the finished message comes up with the main window and the taskbar button
  flashes; the Log tab past 32,767 characters; the status text beside the
  fixed-size Install/Archive and Cancel buttons at several window widths
  and text sizes; minimize and restore with the list buttons in one and in
  two lines; the scope line on every settings tab and the Mod library tab
  layout.
- **1.3.1-beta.5 (#5, #6, #7)**, built on Linux only. Harness-covered: the
  folder each collection's details go to (own, linked, a mod installed
  from another collection ignored, none in install mode), the info text,
  and the background image read from a real collection page and
  downloaded. Not seen on Windows: the list buttons wrapping onto a second
  line in a narrow window and at large text sizes; a real archive run
  writing collection_<id>.info, the preview and background images and the
  Workshop link into the collection and [linked] folders, with dates.
- **Text size and the tabbed settings dialog**, built on Linux only. Check
  each step (Small to Largest) at 100 % and 150 % display scaling: the
  restart offer, nothing clipped in the main window, the settings tabs, the
  linked collections dialog and the mod description; windows staying on
  screen at Largest on a 1080p display. Drop-down lists now draw their
  entries themselves - check the closed box and the open list in both
  themes.

- **"Check installed / updates" asking Steam first** (issue #3). Built and
  checked on Linux against the WinForms reference assemblies, and the merge
  logic is covered by a throwaway harness. Not yet clicked in the real app on
  Windows: add a mod, install it, wait for an update on the Workshop (or lower
  `Time Updated` in its `mod_<id>.info` by hand) and press the button. The
  row should turn to "Update available" without re-adding the mod.

- **The info file inside the mod folder and collection folders** in the real
  app on Windows. Covered by the same harness: every layout is found again
  (beside, inside, in a collection, both), installed mods are skipped and
  updated in place, a mod from a second collection stays where it was first
  installed, a collection named like an existing mod folder goes to
  `<name> (collection)`. Not covered: resolving a real collection's title
  from Steam (blocked from the build machine) - add a collection, turn the
  option on, install, and check the folder name.
- **Replacing a mod folder on update, the preview image and the Workshop
  link** in the real app on Windows. Covered by a throwaway harness on Linux
  (stale files removed, read-only files, leftovers of a killed run, a failed
  copy leaving the old version intact, dates, the `mods/` layout, a foreign
  folder with the same title). What Linux cannot show: Windows refuses to
  rename a folder while the game holds a file in it open. The code relies on
  that refusal to keep the old version in place - worth trying once with the
  game running.
- the "Delete the raw SteamCMD downloads after installing" option -
  confirmed broken on 2026-12-23 and fixed for beta.11 (see the Remote
  Control section). The original note: the option deletes `content/<appid>` but leaves
  `steamapps/workshop/appworkshop_<appid>.acf`, which records what SteamCMD
  believes is installed. If SteamCMD trusts that file, a later update of a
  cleaned-up mod would not download and end as "Failed". Test: install with
  the option on, then install the same mod again.
- importing a legacy SteamCMD script via **Load script...**
- a requirements check across a large collection (only 8 mods have been run)
- the archiving options against a game that ships a `mods/` subfolder - those
  mods are merged into the target and never get a folder of their own, so
  neither the title naming nor the date stamping applies to them

---

# Verified

What has actually been exercised, so a later session does not repeat it or
assume more than was shown.

## Steam's request limit and the page layout (2026-12-21)

Measured from the build machine with plain page requests:

- 20 item pages in quick succession (about one a second) went through; the
  21st and every one after it came back with status **429** and Steam's page
  "You've made too many requests recently" - a real 429, so the app's
  existing handling applies.
- Spacing the requests 2.5 seconds apart did not help: 18 went through,
  then refusals for as long as the requests continued.
- The refusal lasted under a minute the first time, about ten minutes the
  second time (asked once a minute meanwhile), and more than seven minutes
  the third time even after four quiet minutes. It grows when it is pushed.
- After a refusal had ended, about 19 pages went through again.

Hence beta.8: one pacer for every page request, waits of 1, 2, 4, 8 and 16
minutes on a refusal, and only then is a page given up on.

The pacer itself ran live through the harness on the 30 most subscribed
RimWorld mods: 18 pages, then refusals; waits of 1, 2 and 4 minutes were
refused again, after the 8-minute wait (15 minutes in) the remaining 12 went
through. All 30 read, none lost, 16 minutes in all. So a large list runs at
roughly 20 pages per quarter of an hour once the first 20 are used up. The
required-item counts of all 30 matched what the new browse page lists.
The daily page check (`tests/WorkshopCanary`) passed against live Steam the
same day.

The layout check (`WorkshopPageParser.IsRecognised`) was run against 43
saved real pages: all 30 item pages recognised, all 10 refusal pages and
the 3 new browse pages not, nor a collection page. A refusal page throws, and
the mod stays unchecked rather than "none".

## Gallery record, kept galleries and the extended info file (2026-12-03)

A throwaway harness on Linux ran the real `InstallationService`,
`GalleryService` and `RequirementsService` against live Steam: the details
API, the Workshop pages of 2023507013 (Vanilla Expanded Framework) and
884461846 (Solar's GDCW P226, four gallery images), and the images
themselves. A fabricated SteamCMD download folder stood in for SteamCMD.
All 46 checks passed:

- One page read gives the requirements (VEF requires Harmony 2009463077),
  the gallery (4 for P226) and the authors (8 for VEF, with profile links).
- A fresh archive install saves the gallery and writes the record, the
  author id, profile and *Created by* lines, content manifest, file size,
  collection page, store page and writer version; no installation date with
  Workshop dates. Folder dated by the Workshop, images by their upload.
- One image deleted and recorded as missing: a retry downloaded exactly that
  one, without reading the page; the info file and both folders kept their
  dates, the other images were untouched.
- An update replaced the mod's files, kept all gallery files including one
  no longer on the page, downloaded no image again, removed the previous
  version and restored every image's upload date after re-stamping.
- A folder in the 1.3.1-beta layout (numbered files, no record) was taken
  over by position: three files adopted, only the fourth downloaded, no
  duplicates; the requirements read with the page went into the old info
  file, the description stayed as it was.
- An install-mode info file with `Requirements Checked: no` got the
  requirement with its link; reading it back gives the name without the link.
- With Steam's block simulated, all four images were recorded as missing and
  the run counted them; a later retry completed the gallery.

Not covered: `CarryOver` when a move fails (the previous version is then
kept and a warning logged), and anything in `MainForm` or the dialogs.

## Updating (2026-08-20)

The real 1.1.0 build was downloaded from GitHub into a throwaway folder and
started. It reported "A new version is available: 1.2.0 (installed: 1.1.0)",
downloaded, replaced itself, restarted, and came back as `1.2.0+3130cc5` - the
exact merge commit. Log line: "Workshop Manager 1.2.0 is up to date".

Version ordering is covered by nine checks against `SemanticVersion`: a stable
release outranks any pre-release of the same numbers, build metadata (`+sha`) is
stripped, no downgrade to an older beta, and later releases still order
correctly.

## Installing (2026-08-20)

First end-to-end run of the whole path:

- **"Download it for me"** fetched SteamCMD (1.69 MB) into an empty folder.
- **Installing mod 3776637622** produced 315 files, 1.5 MB, including
  `Assemblies/UniqueMeleeWeapons.dll`, `About/` and `Textures/`.
- `mod_<id>.info` was written with title, tags, preview URL and description.
- The library recorded the mod.
- A target path containing an umlaut (`testfälle`) caused no trouble.

Found by this run: the status line ended every installation one short
("Installed 0 of 1 mods" beside a dialog saying 1). Fixed in `a9276a8`.

## The 1.3 archiving options (2026-08-20)

With both options on, mod 3776637622 installed into a folder named
`Unique Melee Weapons` rather than `3776637622`, and every one of its 315 files
carried exactly one modification date and one creation date:

| | value | source |
| --- | --- | --- |
| modified | 2026-08-19 04:00:22 UTC | `time_updated` from the Web API |
| created | 2026-08-02 22:51:58 UTC | `time_created` from the Web API |

**The authors' original file dates cannot be recovered**, and this is settled
rather than assumed: before the change, all 315 files sat inside a three-second
window - the download time - in the SteamCMD folder as well as the target. Steam
does not transmit them, so no downloader can produce them.

Preview images are a different matter: the CDN sends
`Last-Modified: Sun, 02 Aug 2026 22:51:57 GMT`, which matches the API's
`time_created` to the second. That is why a browser preserves the date when you
save a preview by hand, and the cache now does the same.

## The release workflow (2026-08-20)

Both paths have run for real:

- A push to `main` built, verified the executable and kept the artifact, while
  correctly skipping the two tag-only steps.
- A deliberately wrong tag (`v9.9.9` against a project saying 1.2.0) failed at
  the version check and skipped everything after it. No release was created.
- The 1.3.0 tag produced the draft release including its zip.

One trap, worth remembering: **a PATCH to the releases API without `tag_name`
clears the tag association.** It happened while adding release notes - the draft
then pointed at `untagged-950ef84...`, and that field is what the updater reads
to determine the version. Publishing it would have silently offered the update
to nobody. Always send `tag_name` along.
