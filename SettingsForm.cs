using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace WorkshopManager
{
    /// <summary>
    /// One place for everything that is set up once and then forgotten -
    /// SteamCMD, the default install folder, download behaviour, appearance.
    /// Keeping these out of the main window leaves it to the actual workflow:
    /// pick mods, install them.
    /// </summary>
    public class SettingsForm : Form
    {
        private readonly Settings settings;
        private readonly ModLibrary library;

        private readonly TextBox steamCmdBox;
        private readonly TextBox installFolderBox;
        private readonly ComboBox themeCombo;
        private readonly ComboBox textSizeCombo;
        private readonly ComboBox channelCombo;
        private readonly ComboBox largeCheckCombo;
        private readonly NumericUpDown stepSize;
        private readonly NumericUpDown stepPause;

        /// <summary>Settings values of the large check choice, in the order of the drop-down.</summary>
        private static readonly string[] LargeCheckValues = { "Ask", "AllAtOnce", "InSteps" };
        private readonly NumericUpDown batchSize;
        private readonly NumericUpDown retries;
        private readonly TextBox accountBox;
        private readonly Label accountState;
        private readonly ComboBox accountUseCombo;
        private readonly CheckBox cleanupBox;
        private readonly CheckBox skipInstalledBox;
        private readonly CheckBox checkUpdatesBox;
        private readonly ComboBox folderNamingCombo;
        private readonly CheckBox workshopDatesBox;
        private readonly CheckBox previewImageBox;
        private readonly CheckBox workshopLinkBox;
        private readonly CheckBox infoInsideBox;
        private readonly CheckBox collectionFoldersBox;
        private readonly CheckBox galleryBox;
        private readonly TextBox archiveFolderBox;
        private readonly Label galleryWarning;
        private readonly List<Label> scopeLabels = new();
        private readonly Label steamCmdState;

        public SettingsForm(Settings settings, ModLibrary library)
        {
            this.settings = settings;
            this.library = library;

            // Sizes below are written for 96 DPI at normal text size. Building
            // the dialog with layout suspended lets resuming it scale
            // everything to the screen and text size, as in MainForm.
            SuspendLayout();
            AutoScaleDimensions = Theme.LayoutBase;
            AutoScaleMode = AutoScaleMode.Dpi;

            Text = "Settings";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            // Tall enough for the longest pages, Downloading and the archive
            // options. One long scrolling page was cut off at the bottom on
            // smaller screens.
            ClientSize = new Size(740, 820);   // 740: room for the help icons; 820: the Steam account rows

            // One tab per topic; each page is a table of rows
            var tabs = new ThemedTabControl { Dock = DockStyle.Fill };
            TableLayoutPanel layout = null;
            int row = 0;

            // Each page opens with the mode it applies to (#12), and ends in an
            // empty row of percent height: a table hands its spare space to
            // its last row, which made the Mod library's export button fill
            // most of the tab.
            void FinishPage()
            {
                if (layout == null) return;
                layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                layout.RowCount = row + 1;
            }

            void StartPage(string title, string scope)
            {
                FinishPage();

                layout = new TableLayoutPanel
                {
                    Dock = DockStyle.Fill,
                    ColumnCount = 3,
                    Padding = new Padding(14),
                    AutoScroll = true   // only a fallback, for very large text
                };
                // Names grow with the text size, and the help icon sits
                // beside them; the column grows along instead of cutting them
                layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,
                    (float)Math.Round(150 * Theme.TextScale) + Theme.BaseFont.Height + 8));
                layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
                row = 0;

                var page = new TabPage(title);
                page.Controls.Add(layout);
                tabs.TabPages.Add(page);

                AddRow(40);
                var scopeLabel = Hint(scope);
                scopeLabel.Font = Theme.BoldFont;
                scopeLabels.Add(scopeLabel);
                layout.Controls.Add(scopeLabel, 0, row);
                layout.SetColumnSpan(scopeLabel, 3);
                row++;
            }

            void AddRow(int height = 36) => layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));

            // A field's name with its help icon beside it, in the first column
            void Field(string text, string help)
            {
                var cell = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
                cell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                cell.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                cell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                cell.Controls.Add(FieldLabel(text), 0, 0);
                cell.Controls.Add(HelpIcon.For(help), 1, 0);
                layout.Controls.Add(cell, 0, row);
            }

            // A check box's help icon, in the first column left of it
            void BoxHelp(string help) => layout.Controls.Add(HelpIcon.For(help), 0, row);

            // A heading inside a page, with one line on what the section is
            // about - for pages that hold two different things.
            void Section(string title, string explanation)
            {
                AddRow(30);
                var heading = Hint(title);
                heading.Font = Theme.BoldFont;
                heading.TextAlign = ContentAlignment.BottomLeft;
                layout.Controls.Add(heading, 0, row);
                layout.SetColumnSpan(heading, 3);
                row++;

                AddRow(40);
                var line = Hint(explanation);
                line.TextAlign = ContentAlignment.TopLeft;
                layout.Controls.Add(line, 0, row);
                layout.SetColumnSpan(line, 3);
                row++;
            }

            // --- Downloading --------------------------------------------
            StartPage("Downloading",
                "Applies to both modes - except the install folder, which only install mode uses.");

            // Two different limits live here, and "batch" and "steps" read
            // alike: the downloads go through SteamCMD, which Steam does not
            // throttle like it throttles the Workshop's web pages.
            Section("Downloads through SteamCMD",
                "The mods themselves. Steam does not limit these downloads the way it limits Workshop pages.");

            AddRow();
            steamCmdBox = new TextBox { Dock = DockStyle.Fill, Margin = new Padding(3), Text = settings.SteamCmdPath };
            var browseSteamCmd = new Button { Text = "Browse...", Dock = DockStyle.Fill, Margin = new Padding(3) };
            browseSteamCmd.Click += BrowseSteamCmd;
            Field("SteamCMD:", "steamcmd");
            layout.Controls.Add(steamCmdBox, 1, row);
            layout.Controls.Add(browseSteamCmd, 2, row);
            row++;

            AddRow(34);
            steamCmdState = new Label { UseMnemonic = false, Dock = DockStyle.Fill, Font = Theme.SmallFont, Margin = new Padding(3, 0, 3, 0) };
            var getSteamCmd = new Button { Text = "Download it for me", Dock = DockStyle.Fill, Margin = new Padding(3) };
            getSteamCmd.Click += DownloadSteamCmd;
            layout.Controls.Add(steamCmdState, 1, row);
            layout.Controls.Add(getSteamCmd, 2, row);
            row++;

            AddRow();
            installFolderBox = new TextBox { Dock = DockStyle.Fill, Margin = new Padding(3), Text = settings.LastTargetDirectory };
            var browseFolder = new Button { Text = "Browse...", Dock = DockStyle.Fill, Margin = new Padding(3) };
            browseFolder.Click += BrowseInstallFolder;
            Field("Install folder:", "installFolder");
            layout.Controls.Add(installFolderBox, 1, row);
            layout.Controls.Add(browseFolder, 2, row);
            row++;

            // Each mode has a folder of its own; without this the install
            // folder looked like an unused duplicate to someone who only
            // archives (#6).
            AddRow(40);
            var installFolderHint = Hint("Used by install mode (\"Install for games\") only. Archive mode keeps " +
                                         "its own folder, set on the Archive mode tab.");
            layout.Controls.Add(installFolderHint, 1, row);
            layout.SetColumnSpan(installFolderHint, 2);
            row++;

            AddRow();
            batchSize = Spinner(1, 200, settings.BatchSize);
            Field("Mods per batch:", "batchSize");
            layout.Controls.Add(batchSize, 1, row);
            layout.Controls.Add(Hint("Per SteamCMD run; smaller\nis slower, more reliable"), 2, row);
            row++;

            AddRow();
            retries = Spinner(0, 10, settings.MaxRetries);
            Field("Retries:", "retries");
            layout.Controls.Add(retries, 1, row);
            row++;

            // A Steam account for mods that cannot be downloaded anonymously.
            // Only the name lives here; the password is typed into SteamCMD's
            // own window and never reaches the app.
            AddRow();
            accountBox = new TextBox { Dock = DockStyle.Fill, Margin = new Padding(3), Text = settings.SteamAccount ?? "" };
            var signIn = new Button { Text = "Sign in...", Dock = DockStyle.Fill, Margin = new Padding(3) };
            signIn.Click += SignInToSteam;
            Field("Steam account:", "steamAccount");
            layout.Controls.Add(accountBox, 1, row);
            layout.Controls.Add(signIn, 2, row);
            row++;

            AddRow(34);
            accountState = new Label
            {
                UseMnemonic = false,
                Dock = DockStyle.Fill,
                Font = Theme.SmallFont,
                Margin = new Padding(3, 0, 3, 0),
                Text = string.IsNullOrEmpty(settings.SteamAccount)
                    ? "Optional. Without an account, mods are downloaded anonymously."
                    : "Sign in once with the button; SteamCMD keeps the sign-in."
            };
            layout.Controls.Add(accountState, 1, row);
            layout.SetColumnSpan(accountState, 2);
            row++;

            AddRow();
            accountUseCombo = Choice("Only for mods that fail without it", "For every download");
            accountUseCombo.SelectedIndex = settings.SteamAccountUse == SteamAccount.UseAlways ? 1 : 0;
            Field("Use the account:", "accountUse");
            layout.Controls.Add(accountUseCombo, 1, row);
            row++;

            AddRow(32);
            cleanupBox = new CheckBox
            {
                Text = "Delete the raw SteamCMD downloads after installing",
                Checked = settings.CleanupAfterInstall,
                Dock = DockStyle.Fill,
                Margin = new Padding(3, 0, 3, 0)
            };
            BoxHelp("cleanup");
            layout.Controls.Add(cleanupBox, 1, row);
            layout.SetColumnSpan(cleanupBox, 2);
            row++;

            AddRow(32);
            skipInstalledBox = new CheckBox
            {
                Text = "Skip mods that are already installed",
                Checked = settings.SkipInstalledMods,
                Dock = DockStyle.Fill,
                Margin = new Padding(3, 0, 3, 0)
            };
            BoxHelp("skipInstalled");
            layout.Controls.Add(skipInstalledBox, 1, row);
            layout.SetColumnSpan(skipInstalledBox, 2);
            row++;

            Section("Workshop pages",
                "Requirements, gallery and authors are read from each mod's own page. Steam answers about " +
                "20 pages in a row, then refuses them for a while.");

            AddRow();
            largeCheckCombo = Choice("Ask each time", "All at once", "In steps");
            var largeCheck = Array.IndexOf(LargeCheckValues, settings.LargeRequirementCheck ?? "Ask");
            largeCheckCombo.SelectedIndex = largeCheck >= 0 ? largeCheck : 0;
            Field("More than 20 mods:", "largeCheck");
            layout.Controls.Add(largeCheckCombo, 1, row);
            row++;

            AddRow();
            stepSize = Spinner(5, 20, settings.RequirementStepSize);
            Field("Mods per step:", "stepSize");
            layout.Controls.Add(stepSize, 1, row);
            layout.Controls.Add(Hint("At most 20; Steam\nrefuses above that"), 2, row);
            row++;

            AddRow();
            stepPause = Spinner(1, 30, settings.RequirementStepPauseMinutes);
            Field("Pause (minutes):", "stepPause");
            layout.Controls.Add(stepPause, 1, row);
            layout.Controls.Add(Hint("Between two steps;\nan estimate - adjust it"), 2, row);
            row++;

            // --- Archive mode ---------------------------------------------
            // Only used in archive mode, which is switched in the main window.
            // Install mode has none of these: it always lays mods out the way
            // games expect.
            var archive = settings.Archive ?? new ArchiveOptions();

            StartPage("Archive mode",
                "Applies to archive mode only - switched at the top of the main window. " +
                "Archives go into the archive folder below, never into the install folder.");

            AddRow();
            archiveFolderBox = new TextBox { Dock = DockStyle.Fill, Margin = new Padding(3), Text = settings.ArchiveDirectory };
            var browseArchive = new Button { Text = "Browse...", Dock = DockStyle.Fill, Margin = new Padding(3) };
            browseArchive.Click += BrowseArchiveFolder;
            Field("Archive folder:", "archiveFolder");
            layout.Controls.Add(archiveFolderBox, 1, row);
            layout.Controls.Add(browseArchive, 2, row);
            row++;

            AddRow();
            folderNamingCombo = Choice("Mod title", "Workshop ID");
            folderNamingCombo.SelectedItem = archive.FoldersByTitle ? "Mod title" : "Workshop ID";
            Field("Folder names:", "folderNames");
            layout.Controls.Add(folderNamingCombo, 1, row);
            layout.Controls.Add(Hint("Games need the ID:\nsee mod_<id>.info"), 2, row);
            row++;

            workshopDatesBox = ArchiveOption("Date files by when the mod was published, not downloaded", archive.WorkshopDates, "workshopDates");
            previewImageBox = ArchiveOption("Save the preview image into each mod folder", archive.PreviewImage, "previewImage");

            galleryBox = ArchiveOption("Save the other gallery images of the Workshop page", archive.Gallery, "gallery");
            galleryBox.CheckedChanged += ConfirmGallery;

            AddRow(40);
            galleryWarning = Hint("Downloads every image of each mod's gallery: many extra requests. Steam may block " +
                                      "you for a while - use at your own risk. Mods still install, and the missing " +
                                      "images are fetched the next time you archive.");
            galleryWarning.Margin = new Padding(24, 0, 3, 3);
            layout.Controls.Add(galleryWarning, 1, row);
            layout.SetColumnSpan(galleryWarning, 2);
            row++;

            workshopLinkBox = ArchiveOption("Add a link to the Workshop page to each mod folder", archive.WorkshopLink, "workshopLink");
            infoInsideBox = ArchiveOption("Keep the mod info file inside the mod folder", archive.InfoInside, "infoInside");
            collectionFoldersBox = ArchiveOption("Put the mods of a collection or an author into a folder named after it", archive.CollectionFolders, "collectionFolders");

            CheckBox ArchiveOption(string text, bool value, string help)
            {
                AddRow(32);
                BoxHelp(help);
                var box = new CheckBox
                {
                    Text = text,
                    Checked = value,
                    Dock = DockStyle.Fill,
                    Margin = new Padding(3, 0, 3, 0)
                };
                layout.Controls.Add(box, 1, row);
                layout.SetColumnSpan(box, 2);
                row++;
                return box;
            }

            // --- Appearance and updates ---------------------------------
            StartPage("Appearance", "Applies to both modes.");

            AddRow();
            themeCombo = Choice("Dark", "Light");
            themeCombo.SelectedItem = settings.Theme.Equals("Light", StringComparison.OrdinalIgnoreCase) ? "Light" : "Dark";
            layout.Controls.Add(FieldLabel("Theme:"), 0, row);
            layout.Controls.Add(themeCombo, 1, row);
            row++;

            AddRow();
            textSizeCombo = Choice(Theme.TextSizes.Select(t => $"{t.Name} ({t.Percent} %)").ToArray());
            var currentSize = Array.FindIndex(Theme.TextSizes, t => t.Percent == settings.TextSize);
            textSizeCombo.SelectedIndex = currentSize >= 0 ? currentSize : 1;
            layout.Controls.Add(FieldLabel("Text size:"), 0, row);
            layout.Controls.Add(textSizeCombo, 1, row);
            layout.Controls.Add(Hint("Applies after\na restart"), 2, row);
            row++;

            AddRow();
            channelCombo = Choice("Stable", "Beta");
            channelCombo.SelectedItem = settings.UpdateChannel.Equals("Beta", StringComparison.OrdinalIgnoreCase) ? "Beta" : "Stable";
            Field("Update channel:", "updateChannel");
            layout.Controls.Add(channelCombo, 1, row);
            layout.Controls.Add(Hint("Beta = newer,\nless tested"), 2, row);
            row++;

            AddRow(32);
            checkUpdatesBox = new CheckBox
            {
                Text = "Look for updates when the app starts",
                Checked = settings.CheckForUpdates,
                Dock = DockStyle.Fill,
                Margin = new Padding(3, 0, 3, 0)
            };
            layout.Controls.Add(checkUpdatesBox, 1, row);
            layout.SetColumnSpan(checkUpdatesBox, 2);
            row++;

            // --- Library -------------------------------------------------
            StartPage("Mod library",
                "Shared by both modes: every mod installed or archived with this app is recorded here.");

            AddRow(46);
            var libraryInfo = new Label
            {
                UseMnemonic = false, // shows titles and addresses, which may hold "&"
                Dock = DockStyle.Fill,
                Font = Theme.SmallFont,
                Text = $"{library.Count} mods recorded\n{library.FilePath}",
                Margin = new Padding(3, 0, 3, 0)
            };
            var openLibrary = new Button { Text = "Open folder", Dock = DockStyle.Fill, Margin = new Padding(3) };
            openLibrary.Click += (s, e) => OpenLibraryFolder();
            layout.Controls.Add(libraryInfo, 1, row);
            layout.Controls.Add(openLibrary, 2, row);
            row++;

            AddRow(34);
            var exportHint = Hint("Readable archive - one file per mod, works without this app");
            var exportButton = new Button { Text = "Export as Markdown", Dock = DockStyle.Fill, Margin = new Padding(3) };
            exportButton.Click += ExportLibrary;
            layout.Controls.Add(exportHint, 1, row);
            layout.Controls.Add(exportButton, 2, row);
            row++;

            FinishPage();

            // --- Buttons --------------------------------------------------
            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                FlowDirection = FlowDirection.RightToLeft,
                Height = 46,
                Padding = new Padding(10)
            };

            var cancel = new Button { Text = "Cancel", Size = new Size(100, 26), DialogResult = DialogResult.Cancel };
            var ok = new Button { Text = "Save", Size = new Size(100, 26) };
            ok.Click += Save;

            buttons.Controls.Add(cancel);
            buttons.Controls.Add(ok);

            Controls.Add(tabs);
            Controls.Add(buttons);
            CancelButton = cancel;

            Theme.Apply(this);
            galleryWarning.ForeColor = Theme.Warning;   // Apply dims every label
            foreach (var label in scopeLabels) label.ForeColor = Theme.Accent;
            Theme.StylePrimary(ok);
            Theme.ApplyTitleBar(this);
            RefreshSteamCmdState();

            ResumeLayout(false);
            PerformLayout();
            Theme.FitToScreen(this);
        }

        private static Label FieldLabel(string text) => new()
        {
            Text = text,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleRight,
            Margin = new Padding(3)
        };

        /// <summary>
        /// The note beside a field. The column is narrow, so the texts carry
        /// their own line breaks rather than being wrapped mid-phrase.
        /// </summary>
        private static Label Hint(string text) => new()
        {
            Text = text,
            Dock = DockStyle.Fill,
            Font = Theme.SmallFont,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoSize = false,
            Margin = new Padding(3)
        };

        private static ComboBox Choice(params string[] options)
        {
            var combo = new ComboBox
            {
                Dock = DockStyle.Fill,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Margin = new Padding(3, 4, 3, 4)
            };
            combo.Items.AddRange(options);
            return combo;
        }

        private static NumericUpDown Spinner(int min, int max, int value) => new()
        {
            Dock = DockStyle.Fill,
            Minimum = min,
            Maximum = max,
            Value = Math.Clamp(value, min, max),
            Margin = new Padding(3, 4, 3, 4)
        };

        /// <summary>
        /// Says in plain words whether SteamCMD is usable, so nobody has to
        /// guess what belongs in that box.
        /// </summary>
        private void RefreshSteamCmdState()
        {
            if (Settings.ValidateSteamCmdPath(steamCmdBox.Text))
            {
                steamCmdState.Text = "Ready to use.";
                steamCmdState.ForeColor = Theme.Success;
            }
            else if (string.IsNullOrWhiteSpace(steamCmdBox.Text))
            {
                steamCmdState.Text = "Not set up yet - downloading it is the easy way.";
                steamCmdState.ForeColor = Theme.Warning;
            }
            else
            {
                steamCmdState.Text = "That path does not point at steamcmd.exe.";
                steamCmdState.ForeColor = Theme.Error;
            }
        }

        private void BrowseSteamCmd(object sender, EventArgs e)
        {
            using var dialog = new OpenFileDialog
            {
                Filter = "SteamCMD|steamcmd.exe|All files (*.*)|*.*",
                Title = "Select steamcmd.exe"
            };

            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                steamCmdBox.Text = dialog.FileName;
                RefreshSteamCmdState();
            }
        }

        private async void DownloadSteamCmd(object sender, EventArgs e)
        {
            using var dialog = new FolderBrowserDialog
            {
                Description = "Choose an empty folder to install SteamCMD into"
            };

            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            var button = (Button)sender;
            button.Enabled = false;
            steamCmdState.Text = "Downloading SteamCMD...";
            steamCmdState.ForeColor = Theme.TextDim;

            try
            {
                steamCmdBox.Text = await SteamCmdDownloader.DownloadAndExtractAsync(
                    dialog.SelectedPath, CancellationToken.None);
            }
            catch (Exception ex)
            {
                ThemedMessage.Show($"The download failed: {ex.Message}",
                    "SteamCMD", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                button.Enabled = true;
                RefreshSteamCmdState();
            }
        }

        private void BrowseInstallFolder(object sender, EventArgs e)
        {
            using var dialog = new FolderBrowserDialog
            {
                Description = "Choose the folder your game loads mods from"
            };

            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                installFolderBox.Text = dialog.SelectedPath;
            }
        }

        private void BrowseArchiveFolder(object sender, EventArgs e)
        {
            using var dialog = new FolderBrowserDialog
            {
                Description = "Choose a folder for the archive - not a game's mod folder"
            };

            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                archiveFolderBox.Text = dialog.SelectedPath;
            }
        }

        /// <summary>
        /// Turning the gallery on is the one archive option with a cost to the
        /// user, so it asks once more, with the reason.
        /// </summary>
        private void ConfirmGallery(object sender, EventArgs e)
        {
            if (!galleryBox.Checked) return;

            var answer = ThemedMessage.Show(
                "Saving the gallery downloads every image on each mod's Workshop page - " +
                "for a large collection that is thousands of requests.\n\n" +
                "Steam answers too many requests by blocking you for a while. The app then notes " +
                "which images are missing and keeps installing the mods; archiving again later " +
                "fetches only those images. The block may also affect your browser on the Steam " +
                "Community for some time.\n\n" +
                "Turn it on anyway?",
                "Gallery images", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);

            if (answer != DialogResult.Yes) galleryBox.Checked = false;
        }

        private void ExportLibrary(object sender, EventArgs e)
        {
            if (library.Count == 0)
            {
                ThemedMessage.Show("There is nothing archived yet. The library fills up as you install mods.",
                    "Nothing to export", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using var dialog = new FolderBrowserDialog
            {
                Description = "Choose where to write the Markdown files"
            };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            try
            {
                var written = ModLibraryExport.Export(library, dialog.SelectedPath);
                ThemedMessage.Show(
                    $"Wrote {written} mods plus an index to:{Environment.NewLine}{dialog.SelectedPath}",
                    "Export finished", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                ThemedMessage.Show($"The export failed: {ex.Message}",
                    "Export", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OpenLibraryFolder()
        {
            try
            {
                var folder = System.IO.Path.GetDirectoryName(library.FilePath);
                Directory.CreateDirectory(folder);
                Process.Start(new ProcessStartInfo { FileName = folder, UseShellExecute = true });
            }
            catch
            {
                // Explorer missing or blocked - not worth an error dialog
            }
        }

        /// <summary>
        /// Opens SteamCMD in a window of its own, where the user signs in with
        /// password and, if asked, the Steam Guard code. Once it closes, the
        /// app asks SteamCMD - without a password - whether the sign-in holds.
        /// </summary>
        private async void SignInToSteam(object sender, EventArgs e)
        {
            var steamCmd = steamCmdBox.Text.Trim();
            var account = accountBox.Text.Trim();

            if (!File.Exists(steamCmd))
            {
                accountState.Text = "Set up SteamCMD first (above).";
                return;
            }
            if (!SteamAccount.IsValidName(account))
            {
                accountState.Text = "Enter your Steam account name first - letters, digits and underscores.";
                return;
            }

            var button = sender as Control;
            if (button != null) button.Enabled = false;
            try
            {
                accountState.Text = "Sign in in the SteamCMD window: your password, and the Steam Guard code if asked. " +
                                    "The window closes when done.";
                using (var window = SteamAccount.OpenSignInWindow(steamCmd, account))
                {
                    if (window != null) await window.WaitForExitAsync();
                }

                accountState.Text = "Checking the sign-in...";
                var signedIn = await SteamAccount.CheckAsync(steamCmd, account, CancellationToken.None);
                if (signedIn)
                {
                    // Kept at once: a sign-in that works should not wait for
                    // "Save" - closing the window without it left the account
                    // unused (RC3, 2026-12-24)
                    settings.ChangeSteamAccount(account);
                    settings.SteamAccountUse = accountUseCombo.SelectedIndex == 1 ? SteamAccount.UseAlways : SteamAccount.UseForFailed;
                    settings.Save();
                }
                accountState.Text = signedIn
                    ? "Signed in and saved. SteamCMD keeps this sign-in; the app never sees your password."
                    : "Not signed in - try again. Check the account name and the Steam Guard code.";
            }
            catch (Exception ex)
            {
                accountState.Text = $"Could not start SteamCMD: {ex.Message}";
            }
            finally
            {
                if (button != null) button.Enabled = true;
            }
        }

        private void Save(object sender, EventArgs e)
        {
            settings.SteamCmdPath = steamCmdBox.Text.Trim();
            settings.LastTargetDirectory = installFolderBox.Text.Trim();
            settings.BatchSize = (int)batchSize.Value;
            settings.MaxRetries = (int)retries.Value;

            var account = accountBox.Text.Trim();
            if (account.Length > 0 && !SteamAccount.IsValidName(account))
            {
                ThemedMessage.Show("A Steam account name has only letters, digits and underscores. " +
                                   "Enter the account name you sign in to Steam with, not your profile name.",
                    "Steam account", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            settings.ChangeSteamAccount(account);
            settings.SteamAccountUse = accountUseCombo.SelectedIndex == 1 ? SteamAccount.UseAlways : SteamAccount.UseForFailed;
            settings.CleanupAfterInstall = cleanupBox.Checked;
            settings.SkipInstalledMods = skipInstalledBox.Checked;
            if (largeCheckCombo.SelectedIndex >= 0) settings.LargeRequirementCheck = LargeCheckValues[largeCheckCombo.SelectedIndex];
            settings.RequirementStepSize = (int)stepSize.Value;
            settings.RequirementStepPauseMinutes = (int)stepPause.Value;
            settings.CheckForUpdates = checkUpdatesBox.Checked;
            settings.ArchiveDirectory = archiveFolderBox.Text.Trim();
            settings.Archive = new ArchiveOptions
            {
                FoldersByTitle = (folderNamingCombo.SelectedItem as string) == "Mod title",
                WorkshopDates = workshopDatesBox.Checked,
                PreviewImage = previewImageBox.Checked,
                Gallery = galleryBox.Checked,
                WorkshopLink = workshopLinkBox.Checked,
                InfoInside = infoInsideBox.Checked,
                CollectionFolders = collectionFoldersBox.Checked
            };
            settings.Theme = themeCombo.SelectedItem as string ?? "Dark";
            if (textSizeCombo.SelectedIndex >= 0) settings.TextSize = Theme.TextSizes[textSizeCombo.SelectedIndex].Percent;
            settings.UpdateChannel = channelCombo.SelectedItem as string ?? "Stable";
            settings.Save();

            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
