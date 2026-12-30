using System.Collections.Generic;
using System.Text;

namespace WorkshopManager
{
    /// <summary>
    /// The texts behind the help icons of the settings window, in one place
    /// so they can move into the translation catalog as a whole.
    /// </summary>
    internal static class SettingsHelp
    {
        private static readonly Dictionary<string, (string Title, string Text)> topics = new()
        {
            ["steamcmd"] = ("SteamCMD",
                "SteamCMD is Valve's command-line tool for downloading Workshop items. The app runs it for " +
                "you, signed in anonymously - no Steam account is needed for most mods.\n\n" +
                "\"Download it for me\" fetches it from Valve's server."),

            ["installFolder"] = ("Install folder",
                "Install mode puts each mod here, in the layout the game expects - usually the folder the " +
                "game loads mods from.\n\nArchive mode never writes here; it has a folder of its own on the " +
                "Archive mode tab."),

            ["batchSize"] = ("Mods per batch",
                "How many mods one SteamCMD run downloads before the app puts them in place and starts the " +
                "next run.\n\nLarger batches start SteamCMD less often; smaller ones lose less when a run " +
                "fails and show progress more often. Steam does not limit these downloads the way it limits " +
                "Workshop pages, so this is about reliability, not about being blocked."),

            ["retries"] = ("Retries",
                "How often a mod SteamCMD could not download is tried again in the same run before it counts " +
                "as failed.\n\nMods that need a Steam login, or that are no longer on the Workshop, fail every " +
                "time - more retries only make the run longer."),

            ["steamAccount"] = ("Steam account",
                "Some mods cannot be downloaded anonymously - for instance those of games you have to own. " +
                "With your Steam account name here, SteamCMD can download them with your account.\n\n" +
                "\"Sign in...\" opens SteamCMD in a window of its own: type your password there, and the Steam " +
                "Guard code if asked. SteamCMD keeps the sign-in in its own folder; the app stores only the " +
                "account name and never sees your password. Your Steam client stays signed in.\n\n" +
                "If the sign-in expires, the app says so - then sign in again here. In the log the account " +
                "name is shown as <account>, so a log can be shared without it."),

            ["accountUse"] = ("When the account is used",
                "\"Only for mods that fail without it\" downloads anonymously first and uses your account just " +
                "for the mods that could not be fetched that way. Most mods never touch your account. The app " +
                "remembers games whose mods need the account and uses it for them from the start; changing or " +
                "removing the account clears that memory.\n\n" +
                "\"For every download\" signs SteamCMD in with your account from the start."),

            ["cleanup"] = ("Delete the raw SteamCMD downloads",
                "SteamCMD downloads into its own folder first (steamapps\\workshop\\content); the app then " +
                "copies each mod into place.\n\nWith this on, those raw copies are deleted after each run, so " +
                "every mod takes up disk space only once. With it off, they stay beside SteamCMD."),

            ["skipInstalled"] = ("Skip mods that are already installed",
                "Mods already in the folder, with their info file, are not downloaded again - unless " +
                "\"Check installed / updates\" found a newer version of them.\n\nTurn it off to download and " +
                "replace every mod in the list."),

            ["largeCheck"] = ("More than 20 mods",
                "Requirements, gallery and authors are read from each mod's own Workshop page. Steam answers " +
                "about 20 page requests in a row, then refuses them for a while - and for longer, the more " +
                "the app keeps asking.\n\nWhen more than 20 mods need a check, the app can:\n" +
                "- ask each time,\n" +
                "- check all at once, waiting out each refusal (1, 2, 4, 8, then 16 minutes), or\n" +
                "- check in steps, with a pause between them.\n\n" +
                "Mods left unchecked are checked before they are installed or archived."),

            ["stepSize"] = ("Mods per step",
                "How many Workshop pages are read in one go when checking in steps.\n\nSteam refuses after " +
                "about 20 pages in a row, so no more than 20 can be set. Fewer per step make a refusal less " +
                "likely, but the whole check takes longer."),

            ["stepPause"] = ("Pause between steps",
                "How long the app waits between two steps, so that Steam's limit can wear off.\n\n" +
                "10 minutes worked in tests. If the log still shows \"Steam is limiting requests\", make the " +
                "pause longer or the steps smaller. The check can be cancelled during a pause."),

            ["archiveFolder"] = ("Archive folder",
                "Archive mode writes everything here: one folder per mod, with its files, its info file and - " +
                "as chosen below - pictures and a link to its Workshop page.\n\nGames do not load mods from " +
                "here; it is a collection to keep. Install mode never writes here."),

            ["folderNames"] = ("Folder names",
                "\"Mod title\" gives readable folder names, such as \"Vanilla Expanded Framework\". " +
                "\"Workshop ID\" gives the number, which is what games expect if you copy a mod over to " +
                "them.\n\nEither way the mod_<id>.info file names both."),

            ["workshopDates"] = ("Workshop dates",
                "Gives each mod's folder and files the dates of the Workshop: created when the mod was " +
                "published, modified when it was last updated. Explorer then shows how old a mod is, not when " +
                "you downloaded it.\n\nPictures keep the date Steam's image server sends with them."),

            ["previewImage"] = ("Preview image",
                "Saves the mod's preview picture - the one shown in Workshop lists - as workshop_preview in " +
                "the mod's folder."),

            ["gallery"] = ("Gallery images",
                "Saves the other pictures of the mod's Workshop page into a folder \"Workshop gallery\".\n\n" +
                "Each picture is one more request, and Steam may refuse requests for a while. Pictures that " +
                "could not be saved are recorded and fetched the next time you archive; files of your own in " +
                "that folder are left alone."),

            ["workshopLink"] = ("Link to the Workshop page",
                "Adds \"Workshop page.url\" to each mod's folder; a double click opens the mod's page in your " +
                "browser."),

            ["infoInside"] = ("Info file inside the mod folder",
                "The mod_<id>.info file holds the mod's details: title, authors, requirements, dates and " +
                "description.\n\nInside the folder it travels with it when you move or copy the folder. " +
                "Beside the folder, the folder holds only the mod's own files."),

            ["collectionFolders"] = ("Collection folders",
                "A collection added as a whole gets a folder named after it, with its own info file, pictures " +
                "and link, and its mods go inside.\n\nLinked collections you choose get a subfolder in " +
                "[brackets]. All mods added from an author's Workshop items go into a folder named after the " +
                "author.\n\nMods required by a mod are filed in the same folder as the mod that needs them."),

            ["updateChannel"] = ("Update channel",
                "\"Stable\" offers only tested releases. \"Beta\" also offers test builds with the newest " +
                "fixes, which may still have faults.")
        };

        public static (string Title, string Text) Get(string topic) => topics[topic];

        /// <summary>The topics there are; exposed for testing.</summary>
        public static IEnumerable<string> Topics => topics.Keys;

        /// <summary>Breaks text into lines of at most about <paramref name="width"/> characters.</summary>
        internal static string Wrap(string text, int width)
        {
            var result = new StringBuilder();
            foreach (var paragraph in text.Split('\n'))
            {
                var line = 0;
                foreach (var word in paragraph.Split(' '))
                {
                    if (line > 0 && line + 1 + word.Length > width)
                    {
                        result.Append('\n');
                        line = 0;
                    }
                    else if (line > 0)
                    {
                        result.Append(' ');
                        line++;
                    }
                    result.Append(word);
                    line += word.Length;
                }
                result.Append('\n');
            }
            return result.ToString().TrimEnd('\n');
        }

    }
}
