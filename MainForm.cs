using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Newtonsoft.Json.Linq;

namespace WorkshopManager
{
    public partial class MainForm : Form
    {
        private enum BrowserAction { None, AddCollection, CollectSubscriptions }

        private readonly Settings settings;
        private readonly Logger logger;
        private readonly CollectionService collectionService = new();
        private readonly ModLibrary library = new();
        private CancellationTokenSource cancellationTokenSource;

        // Mode. Each mode has its own list and folder, so nothing added
        // for an archive is ever installed into a game, or the other way round.
        private AppMode mode = AppMode.Install;
        private readonly List<WorkshopItem> installItems = new();
        private readonly List<WorkshopItem> archiveItems = new();
        private Panel modeBar;
        private Button installModeButton;
        private Button archiveModeButton;
        private Label modeDescription;
        private Label targetDirLabel;

        // Mod list state - the list of the current mode
        private List<WorkshopItem> modItems => mode == AppMode.Archive ? archiveItems : installItems;

        /// <summary>How mods are laid out on disk in the current mode.</summary>
        private ModLayout CurrentLayout => ModLayout.For(settings, mode);
        private readonly Dictionary<WorkshopItem, ListViewItem> listViewItems = new();

        // Tabs
        private TabControl tabControl;
        private TabPage browserTab;
        private TabPage installTab;
        private TabPage logTab;

        // Browser tab
        private WebView2 webView;
        private TextBox addressBox;
        private Button backButton;
        private Button forwardButton;
        private Button reloadButton;
        private Button homeButton;
        private Button addFromBrowserButton;
        private Label browserStatusLabel;
        private BrowserAction currentBrowserAction = BrowserAction.None;
        private bool webViewReady;
        private bool browserBusy;

        // Install tab
        private TextBox targetDirBox;
        private TextBox urlBox;
        private Button browseTargetButton;
        private Button addUrlButton;
        private Button loadScriptButton;
        private Button removeSelectedButton;
        private Button clearListButton;
        private Button checkInstalledButton;
        private Button loadInstalledButton;
        private Button checkRequirementsButton;
        private CheckBox cleanupCheckBox;
        private CheckBox skipInstalledCheckBox;
        private TextBox searchBox;
        private ListView modListView;

        // Column the list is sorted by, -1 for the order of adding, and its
        // direction
        private int sortColumn = -1;
        private bool sortDescending;
        private ModDetailPanel detailPanel;
        private ContextMenuStrip modContextMenu;
        private FlowLayoutPanel listButtonsPanel;
        private RowStyle listButtonsRow;
        private Button themeButton;
        private Button channelButton;
        private Button settingsButton;
        private Panel bottomBar;
        private SplitContainer listSplit;
        private Button installButton;
        private Button cancelButton;
        private ProgressBar progressBar;
        private Label statusLabel;

        // Log tab
        private TextBox logBox;

        public MainForm()
        {
            try
            {
                settings = Settings.Load();
                cancellationTokenSource = new CancellationTokenSource();

                Theme.SetMode(settings.Theme.Equals("Light", StringComparison.OrdinalIgnoreCase)
                    ? ThemeMode.Light
                    : ThemeMode.Dark);

                mode = settings.AppMode;
                Theme.SetArchiveAccent(mode == AppMode.Archive);
                Theme.SetTextScale(settings.TextSize);

                // Everything is built while layout is suspended, so that
                // resuming it scales the whole tree from 96 DPI to the
                // screen in one go. Controls added after that are not
                // scaled, and sizes set later at run time go through Px().
                SuspendLayout();
                InitializeComponent();
                SetupUI();

                // A refusal by Steam is waited out, not given up on. Say so,
                // or the check looks stuck for a minute.
                RequirementsService.WaitingForSteam += wait =>
                {
                    var length = wait.TotalMinutes >= 2 ? $"{(int)wait.TotalMinutes} minutes" : $"{(int)wait.TotalSeconds} seconds";
                    UpdateStatus($"Steam is limiting requests - waiting {length}, then continuing. Cancel stops.");

                    // In the log as well: whether the pause between steps is
                    // long enough can only be judged from the waits it needed
                    logger?.Warning($"Steam refused a Workshop page (too many requests); waiting {length}");
                };
                ApplyTheme();
                ResumeLayout(false);
                PerformLayout();
                Theme.FitToScreen(this);

                logger = new Logger(logBox);

                FormClosing += MainForm_FormClosing;
                Shown += async (s, e) =>
                {
                    Theme.ApplyTitleBar(this);
                    ApplyInitialSplitterDistance();
                    if (settings.ArchiveSettingsMigrated) ExplainArchiveMigration();
                    await InitializeWebViewAsync();
                    await CheckForUpdatesAsync();
                };
            }
            catch (Exception ex)
            {
                ThemedMessage.Show(
                    $"Error initializing the application: {ex.Message}",
                    "Initialization Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error
                );
                throw;
            }
        }

        private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            StoreFolderOfMode();
            settings.AppMode = mode;
            settings.CleanupAfterInstall = cleanupCheckBox.Checked;
            settings.SkipInstalledMods = skipInstalledCheckBox.Checked;
            settings.Save();
        }

        #region UI setup

        /// <summary>
        /// A size written for 96 DPI at normal text size, in pixels on this
        /// screen at the chosen text size. Only needed for sizes set at run
        /// time; the layout built in SetupUI is scaled as a whole.
        /// </summary>
        private int Px(int logical) => LogicalToDeviceUnits((int)Math.Round(logical * Theme.TextScale));

        private void SetupUI()
        {
            Text = "Workshop Mod Manager";
            Size = new Size(1100, 750);
            MinimumSize = new Size(850, 600);
            StartPosition = FormStartPosition.CenterScreen;

            tabControl = new ThemedTabControl { Dock = DockStyle.Fill };

            browserTab = new TabPage("Workshop Browser");
            installTab = new TabPage("Mods && Install");
            logTab = new TabPage("Log");

            SetupBrowserTab();
            SetupInstallTab();
            SetupLogTab();

            tabControl.TabPages.Add(browserTab);
            tabControl.TabPages.Add(installTab);
            tabControl.TabPages.Add(logTab);

            // A slim bar of its own rather than an overlay on the tab strip:
            // WinForms does not reliably clip sibling controls against each
            // other, so the tab control simply painted over a floating button.
            bottomBar = new Panel { Dock = DockStyle.Bottom, Height = 40 };

            themeButton = new Button { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, TabStop = false };
            themeButton.Click += ToggleTheme;
            bottomBar.Controls.Add(themeButton);

            channelButton = new Button { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, TabStop = false };
            channelButton.Click += ToggleUpdateChannel;
            bottomBar.Controls.Add(channelButton);

            settingsButton = new Button { Text = "Settings...", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, TabStop = false };
            settingsButton.Click += OpenSettings;
            bottomBar.Controls.Add(settingsButton);

            var tips = new ToolTip();
            tips.SetToolTip(channelButton,
                "Stable: only finished releases.\r\n" +
                "Beta: pre-release builds as well - newer, but less tested.");
            bottomBar.Resize += (s, e) => PositionThemeButton(bottomBar);
            bottomBar.Paint += (s, e) =>
            {
                using var separator = new Pen(Theme.Border);
                e.Graphics.DrawLine(separator, 0, 0, bottomBar.Width, 0);
            };

            SetupModeBar();

            // Docking order: the last added control docks first, so the mode
            // bar takes the top edge before the tabs fill the rest.
            Controls.Add(tabControl);
            Controls.Add(bottomBar);
            Controls.Add(modeBar);

            PositionThemeButton(bottomBar);
            ShowMode();
        }

        /// <summary>
        /// Lays the bottom bar out from the right edge. The buttons size
        /// themselves from their text, so this runs again whenever a label
        /// changes and not only on a resize.
        /// </summary>
        private void PositionThemeButton(Panel bar)
        {
            // Room around the label, so a button is never a tight box of text
            foreach (var b in new[] { themeButton, channelButton, settingsButton })
            {
                b.Padding = new Padding(Px(12), Px(5), Px(12), Px(5));
            }

            var top = (bar.ClientSize.Height - themeButton.Height) / 2;
            themeButton.Location = new Point(bar.ClientSize.Width - themeButton.Width - Px(12), top);
            channelButton.Location = new Point(themeButton.Left - channelButton.Width - Px(8), top);
            settingsButton.Location = new Point(channelButton.Left - settingsButton.Width - Px(8), top);
        }

        /// <summary>
        /// The bar at the top that says which mode the window is in and
        /// switches between them. It sits above the tabs, so it is in view
        /// whatever tab is open - including the browser, where mods are added.
        /// </summary>
        private void SetupModeBar()
        {
            modeBar = new Panel { Dock = DockStyle.Top, Height = 54, Padding = new Padding(10, 8, 10, 11) };

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 1,
                Margin = new Padding(0)
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            installModeButton = new Button { Text = "Install for games", Dock = DockStyle.Fill, Margin = new Padding(0), TabStop = false };
            archiveModeButton = new Button { Text = "Archive", Dock = DockStyle.Fill, Margin = new Padding(0), TabStop = false };
            installModeButton.Click += (s, e) => SwitchMode(AppMode.Install);
            archiveModeButton.Click += (s, e) => SwitchMode(AppMode.Archive);

            modeDescription = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                Margin = new Padding(14, 0, 0, 0)
            };

            var tips = new ToolTip();
            tips.SetToolTip(installModeButton,
                "Installs mods into the game's mod folder, laid out the way the game expects.");
            tips.SetToolTip(archiveModeButton,
                "Keeps mods for preservation in a separate archive folder, with their images,\r\n" +
                "details and Workshop dates. Archived folders are named by title - to play one,\r\n" +
                "copy it into the game and rename it to the id in its mod_<id>.info file.");

            layout.Controls.Add(installModeButton, 0, 0);
            layout.Controls.Add(archiveModeButton, 1, 0);
            layout.Controls.Add(modeDescription, 2, 0);
            modeBar.Controls.Add(layout);

            // A band in the mode's colour - green for install, blue for the
            // archive - so the mode shows even at a glance.
            modeBar.Paint += (s, e) =>
            {
                var height = Px(4);
                using var band = new SolidBrush(Theme.Accent);
                e.Graphics.FillRectangle(band, 0, modeBar.Height - height, modeBar.Width, height);
            };
        }

        /// <summary>
        /// Colours the mode switch like a segmented control: the active mode
        /// filled with the accent, the other one plain. Runs after anything
        /// that restyles buttons generically.
        /// </summary>
        private void StyleModeBar()
        {
            if (modeBar == null) return;

            modeBar.BackColor = Theme.Surface;

            foreach (var (button, buttonMode) in new[] { (installModeButton, AppMode.Install), (archiveModeButton, AppMode.Archive) })
            {
                bool active = buttonMode == mode;
                button.FlatStyle = FlatStyle.Flat;
                button.FlatAppearance.BorderColor = active ? Theme.Accent : Theme.Border;
                button.FlatAppearance.BorderSize = 1;
                button.FlatAppearance.MouseOverBackColor = active ? Theme.AccentHover : Theme.SurfaceHover;
                button.FlatAppearance.MouseDownBackColor = active ? Theme.AccentHover : Theme.SurfaceAlt;
                button.Font = active ? Theme.BoldFont : Theme.BaseFont;
                button.BackColor = active ? Theme.Accent : Theme.Background;
                button.ForeColor = active ? Theme.TextOnAccent : (button.Enabled ? Theme.Text : Theme.Muted);
                button.Cursor = active ? Cursors.Default : Cursors.Hand;
            }

            modeDescription.ForeColor = Theme.Text;
            modeDescription.BackColor = Color.Transparent;
            modeBar.Invalidate();

            StyleSettingsButton();
        }

        /// <summary>
        /// The settings are where SteamCMD, the folders and the archive options
        /// live, so the button stands out from its neighbours: accent text and
        /// border, without competing with the filled main button.
        /// </summary>
        private void StyleSettingsButton()
        {
            if (settingsButton == null) return;

            settingsButton.Font = Theme.BoldFont;
            settingsButton.FlatAppearance.BorderColor = settingsButton.Enabled ? Theme.Accent : Theme.Border;
            if (settingsButton.Enabled) settingsButton.ForeColor = Theme.Accent;
            if (bottomBar != null) PositionThemeButton(bottomBar);
        }

        /// <summary>Puts the current mode into every label that depends on it.</summary>
        private void ShowMode()
        {
            bool archive = mode == AppMode.Archive;

            Text = archive ? "Workshop Mod Manager - Archive" : "Workshop Mod Manager";
            installTab.Text = archive ? "Mods && Archive" : "Mods && Install";
            targetDirLabel.Text = archive ? "Archive folder:" : "Install folder:";
            installButton.Text = archive ? "Archive Mods" : "Install Mods";
            modeDescription.Text = archive
                ? "Archive mode - mods are kept for preservation: named by title, dated by the Workshop, " +
                  "with images and details. Games do not load them from here as they are."
                : "Install mode - mods go into the game's mod folder, the way the game expects them.";

            StyleModeBar();
            tabControl.Invalidate();
        }

        /// <summary>
        /// Switches between installing and archiving. Each mode keeps its own
        /// folder and its own list, so switching never carries mods or a
        /// layout across.
        /// </summary>
        private void SwitchMode(AppMode newMode)
        {
            if (newMode == mode) return;

            StoreFolderOfMode();
            mode = newMode;
            settings.AppMode = mode;
            Theme.SetArchiveAccent(mode == AppMode.Archive);

            targetDirBox.Text = FolderOfMode(mode);
            ShowMode();
            RebuildModListView();
            ApplyTheme();
            detailPanel.ShowItem(null);
            RefreshInstalledStatus();
            settings.Save();

            UpdateStatus(mode == AppMode.Archive
                ? $"Archive mode - {modItems.Count} mods in the archive list"
                : $"Install mode - {modItems.Count} mods in the install list");
        }

        private string FolderOfMode(AppMode m) =>
            m == AppMode.Archive ? settings.ArchiveDirectory : settings.LastTargetDirectory;

        /// <summary>Remembers the folder in the box as the current mode's folder.</summary>
        private void StoreFolderOfMode()
        {
            if (targetDirBox == null) return;

            if (mode == AppMode.Archive) settings.ArchiveDirectory = targetDirBox.Text;
            else settings.LastTargetDirectory = targetDirBox.Text;
        }

        /// <summary>
        /// The window is laid out once, at the text size it was built with, so
        /// a new size needs a fresh start. The lists are not stored, so the
        /// question says what a restart costs.
        /// </summary>
        private void OfferRestartForTextSize()
        {
            var listed = installItems.Count + archiveItems.Count;

            var answer = ThemedMessage.Show(
                "The new text size is used from the next start of the app.\n\n" +
                "Restart now?" +
                (listed > 0 ? $"\n\nThe {listed} mods in the lists are not kept - they can be added again, " +
                              "or loaded with \"Load installed library\"." : ""),
                "Text size", MessageBoxButtons.YesNo, MessageBoxIcon.Question);

            if (answer != DialogResult.Yes) return;

            StoreFolderOfMode();
            settings.AppMode = mode;
            settings.Save();
            Application.Restart();
        }

        private void ExplainArchiveMigration()
        {
            ThemedMessage.Show(
                "Archiving has a mode of its own now.\n\n" +
                "The archiving options you had turned on - such as folders named by title or " +
                "Workshop dates - have moved into the new archive mode, exactly as you set them. " +
                "The app has started in archive mode, on your current folder.\n\n" +
                "Install mode, switched at the top of the window, installs mods the way games " +
                "expect them, with its own folder and its own list.",
                "Archive mode", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        /// <summary>
        /// True if a folder is where mods are installed for games: the install
        /// folder, a per-game folder, or anything inside a Steam library.
        /// </summary>
        private bool IsGameFolder(string folder)
        {
            if (SamePath(folder, settings.LastTargetDirectory)) return true;

            if (settings.GameRules != null &&
                settings.GameRules.Values.Any(r => SamePath(folder, r?.TargetDirectory))) return true;

            return folder.Replace('/', '\\').IndexOf("\\steamapps\\", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool SamePath(string a, string b)
        {
            if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) return false;

            try
            {
                return string.Equals(
                    Path.GetFullPath(a).TrimEnd('\\', '/'),
                    Path.GetFullPath(b).TrimEnd('\\', '/'),
                    StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// Opens the setup dialog and takes over whatever changed. Everything
        /// in there is stored in the settings file, so the main window only
        /// has to re-read it.
        /// </summary>
        private void OpenSettings(object sender, EventArgs e)
        {
            // The dialog edits both folders; hand it the one being typed here
            StoreFolderOfMode();
            var textSizeBefore = settings.TextSize;
            using var dialog = new SettingsForm(settings, library);
            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            if (settings.TextSize != textSizeBefore) OfferRestartForTextSize();

            targetDirBox.Text = FolderOfMode(mode);
            cleanupCheckBox.Checked = settings.CleanupAfterInstall;
            skipInstalledCheckBox.Checked = settings.SkipInstalledMods;

            Theme.SetMode(settings.Theme.Equals("Light", StringComparison.OrdinalIgnoreCase)
                ? ThemeMode.Light
                : ThemeMode.Dark);
            ApplyTheme();
            RefreshInstalledStatus();
        }

        private async void ToggleUpdateChannel(object sender, EventArgs e)
        {
            settings.UpdateChannel = OnBetaChannel ? "Stable" : "Beta";
            UpdateChannelButtonText();
            settings.Save();

            // Switching to beta should show what is waiting there right away
            if (OnBetaChannel) await CheckForUpdatesAsync();
        }

        private bool OnBetaChannel =>
            settings.UpdateChannel.Equals("Beta", StringComparison.OrdinalIgnoreCase);

        private void UpdateChannelButtonText()
        {
            channelButton.Text = OnBetaChannel ? "Updates: Beta" : "Updates: Stable";
            channelButton.ForeColor = OnBetaChannel ? Theme.Warning : Theme.Text;
            if (bottomBar != null) PositionThemeButton(bottomBar);
        }

        private void ToggleTheme(object sender, EventArgs e)
        {
            Theme.SetMode(Theme.Mode == ThemeMode.Dark ? ThemeMode.Light : ThemeMode.Dark);
            settings.Theme = Theme.Mode.ToString();
            ApplyTheme();
        }

        /// <summary>
        /// Applies the current theme to the whole form. Safe to call again on
        /// every switch: Theme.Apply overwrites what it sets and attaches its
        /// owner-draw handlers only once.
        /// </summary>
        private void ApplyTheme()
        {
            Theme.Apply(this);
            Theme.StylePrimary(installButton);
            detailPanel.RestyleFromTheme();

            // Applied after Theme.Apply, which makes every panel transparent -
            // a transparent bar lets the content above bleed through it.
            bottomBar.BackColor = Theme.Surface;
            StyleModeBar();

            // The only sign of progress during a run - not dimmed like a hint
            statusLabel.ForeColor = Theme.Text;

            themeButton.Text = Theme.Mode == ThemeMode.Dark ? "Light mode" : "Dark mode";
            UpdateChannelButtonText();

            // Row colours are baked into the items, so they have to be redone
            foreach (var item in modItems) UpdateListViewItem(item);

            if (IsHandleCreated) Theme.ApplyTitleBar(this);
            modListView.Invalidate();
            tabControl.Invalidate();

            // Fonts were just set again, which can change the buttons' size
            FitListButtons();
        }

        private void SetupBrowserTab()
        {
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            // Navigation bar
            var navPanel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 6,
                RowCount = 1,
                Margin = new Padding(0)
            };
            navPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 40));
            navPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 40));
            navPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 40));
            navPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 72));
            navPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            navPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 55));

            backButton = new Button { Text = "◀", Dock = DockStyle.Fill, Margin = new Padding(3) };
            backButton.Click += (s, e) => { if (webViewReady && webView.CanGoBack) webView.GoBack(); };

            forwardButton = new Button { Text = "▶", Dock = DockStyle.Fill, Margin = new Padding(3) };
            forwardButton.Click += (s, e) => { if (webViewReady && webView.CanGoForward) webView.GoForward(); };

            reloadButton = new Button { Text = "↻", Dock = DockStyle.Fill, Margin = new Padding(3) };
            reloadButton.Click += (s, e) => { if (webViewReady) webView.Reload(); };

            homeButton = new Button { Text = "Home", Dock = DockStyle.Fill, Margin = new Padding(3) };
            homeButton.Click += (s, e) => NavigateTo(settings.BrowserHomeUrl);

            addressBox = new TextBox { Dock = DockStyle.Fill, Margin = new Padding(3) };
            addressBox.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    NavigateTo(addressBox.Text);
                }
            };

            var goButton = new Button { Text = "Go", Dock = DockStyle.Fill, Margin = new Padding(3) };
            goButton.Click += (s, e) => NavigateTo(addressBox.Text);

            navPanel.Controls.Add(backButton, 0, 0);
            navPanel.Controls.Add(forwardButton, 1, 0);
            navPanel.Controls.Add(reloadButton, 2, 0);
            navPanel.Controls.Add(homeButton, 3, 0);
            navPanel.Controls.Add(addressBox, 4, 0);
            navPanel.Controls.Add(goButton, 5, 0);

            // Action bar
            var actionPanel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Margin = new Padding(0)
            };
            actionPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 280));
            actionPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            addFromBrowserButton = new Button
            {
                Text = "Add to mod list",
                Dock = DockStyle.Fill,
                Margin = new Padding(3),
                Enabled = false
            };
            addFromBrowserButton.Click += AddFromBrowser;

            browserStatusLabel = new Label
            {
                UseMnemonic = false, // shows titles and addresses, which may hold "&"
                Text = "Browse the Steam Workshop; collections, subscriptions and an author's items can be imported directly.",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true
            };

            actionPanel.Controls.Add(addFromBrowserButton, 0, 0);
            actionPanel.Controls.Add(browserStatusLabel, 1, 0);

            webView = new WebView2 { Dock = DockStyle.Fill };

            layout.Controls.Add(navPanel, 0, 0);
            layout.Controls.Add(actionPanel, 0, 1);
            layout.Controls.Add(webView, 0, 2);

            browserTab.Controls.Add(layout);
        }

        private void SetupInstallTab()
        {
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 7,
                Padding = new Padding(10)
            };

            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));

            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));   // Target dir
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));   // URL add
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));   // Options
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));   // Mod list
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));   // List buttons - grows to fit, see FitListButtons
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));   // Status, Install/Cancel
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));   // Progress

            // Row 0: Target directory - SteamCMD and the rest of the setup
            // live in the settings dialog, so this tab stays about the work
            targetDirBox = new TextBox
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(3),
                Text = FolderOfMode(mode)
            };
            browseTargetButton = new Button { Text = "Browse", Dock = DockStyle.Fill, Margin = new Padding(3) };
            browseTargetButton.Click += BrowseTargetDir;

            targetDirLabel = MakeLabel("Install folder:");
            layout.Controls.Add(targetDirLabel, 0, 0);
            layout.Controls.Add(targetDirBox, 1, 0);
            layout.Controls.Add(browseTargetButton, 2, 0);

            // Row 1: Add by URL / id + load legacy script
            urlBox = new HintTextBox
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(3),
                Hint = "URLs or ids of mods and collections, or an author's Workshop items, e.g. https://steamcommunity.com/sharedfiles/filedetails/?id=...",
                HintColor = Theme.TextDim
            };
            urlBox.KeyDown += async (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    await AddFromInputAsync(urlBox.Text);
                }
            };
            addUrlButton = new Button { Text = "Add", Dock = DockStyle.Fill, Margin = new Padding(3) };
            addUrlButton.Click += async (s, e) => await AddFromInputAsync(urlBox.Text);
            loadScriptButton = new Button { Text = "Load script...", Dock = DockStyle.Fill, Margin = new Padding(3) };
            loadScriptButton.Click += LoadScriptFile;

            layout.Controls.Add(MakeLabel("Add mods:"), 0, 1);
            layout.Controls.Add(urlBox, 1, 1);
            layout.Controls.Add(addUrlButton, 2, 1);
            layout.Controls.Add(loadScriptButton, 3, 1);

            // Row 2: Options
            var optionsPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                Margin = new Padding(0)
            };
            cleanupCheckBox = new CheckBox
            {
                Text = "Clean up workshop files after installation",
                Checked = settings.CleanupAfterInstall,
                AutoSize = true,
                Margin = new Padding(3, 6, 15, 3)
            };
            skipInstalledCheckBox = new CheckBox
            {
                Text = "Skip already installed mods",
                Checked = settings.SkipInstalledMods,
                AutoSize = true,
                Margin = new Padding(3, 6, 3, 3)
            };
            optionsPanel.Controls.Add(cleanupCheckBox);
            optionsPanel.Controls.Add(skipInstalledCheckBox);

            layout.Controls.Add(optionsPanel, 1, 2);
            layout.SetColumnSpan(optionsPanel, 3);

            // Row 3: Mod list
            modListView = new ListView
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(3),
                View = View.Details,
                FullRowSelect = true,
                HideSelection = false
            };
            // Narrower than before: the detail pane now takes part of the width
            modListView.Columns.Add("Title", 225);
            modListView.Columns.Add("Mod ID", 85);
            modListView.Columns.Add("Game", 60);
            modListView.Columns.Add("Size", 70);
            modListView.Columns.Add("Updated", 82);
            modListView.Columns.Add("Status", 88);
            // Last column, so it takes the remaining width - requirement lists
            // are the widest thing in the table.
            modListView.Columns.Add("Requires", 200);

            // The form's scaling covers bounds, margins and table rows, but
            // not column widths.
            foreach (ColumnHeader column in modListView.Columns) column.Width = Px(column.Width);

            // Wide enough for each name with the sort arrow beside it, at
            // any text size - "Game", "Mod ID" and "Updated" were cut short
            foreach (ColumnHeader column in modListView.Columns)
            {
                column.Width = Math.Max(column.Width, Theme.HeaderWidthWithArrow(column.Text));
            }
            modListView.ColumnClick += SortByColumn;
            modListView.SelectedIndexChanged += ModListSelectionChanged;
            modListView.DoubleClick += (s, e) => OpenSelectedModInBrowser();
            modListView.KeyDown += (s, e) =>
            {
                if (e.Control && e.KeyCode == Keys.A)
                {
                    SelectAllMods();
                    e.Handled = e.SuppressKeyPress = true;
                }
            };

            modContextMenu = new ContextMenuStrip();
            modContextMenu.Opening += BuildModContextMenu;
            Theme.StyleMenu(modContextMenu);
            modListView.ContextMenuStrip = modContextMenu;
            Theme.StyleListView(modListView);

            detailPanel = new ModDetailPanel { Dock = DockStyle.Fill };
            detailPanel.OpenUrlRequested += OpenInInternalBrowser;

            // List on the left, details on the right. The detail pane keeps
            // its width when the window is resized.
            // Panel1MinSize/Panel2MinSize are applied later: the container is
            // still at its design width here and would reject them.
            listSplit = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(3),
                SplitterWidth = 6
            };
            listSplit.Panel1.Controls.Add(modListView);
            listSplit.Panel2.Controls.Add(detailPanel);

            layout.Controls.Add(listSplit, 0, 3);
            layout.SetColumnSpan(listSplit, 4);

            // Row 4: List management buttons
            var listButtonsPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                Margin = new Padding(0)
            };
            searchBox = new HintTextBox
            {
                Width = 250,
                Margin = new Padding(3, 4, 15, 3),
                Hint = "Filter: title, id, tag or description...",
                HintColor = Theme.TextDim
            };
            searchBox.TextChanged += (s, e) => RebuildModListView();

            removeSelectedButton = new Button { Text = "Remove selected", AutoSize = true, Margin = new Padding(3) };
            removeSelectedButton.Click += RemoveSelectedMods;
            clearListButton = new Button { Text = "Clear list", AutoSize = true, Margin = new Padding(3) };
            clearListButton.Click += ClearModList;
            checkInstalledButton = new Button { Text = "Check installed / updates", AutoSize = true, Margin = new Padding(3) };
            checkInstalledButton.Click += async (s, e) => await CheckForModUpdatesAsync();
            loadInstalledButton = new Button { Text = "Load installed library", AutoSize = true, Margin = new Padding(3) };
            loadInstalledButton.Click += LoadInstalledLibrary;
            checkRequirementsButton = new Button { Text = "Check requirements", AutoSize = true, Margin = new Padding(3) };
            checkRequirementsButton.Click += CheckRequirements;

            listButtonsPanel.Controls.Add(searchBox);
            listButtonsPanel.Controls.Add(checkRequirementsButton);
            listButtonsPanel.Controls.Add(loadInstalledButton);
            listButtonsPanel.Controls.Add(removeSelectedButton);
            listButtonsPanel.Controls.Add(clearListButton);
            listButtonsPanel.Controls.Add(checkInstalledButton);

            layout.Controls.Add(listButtonsPanel, 0, 4);
            layout.SetColumnSpan(listButtonsPanel, 4);

            // The buttons wrap onto a second line when the window is narrow.
            // A fixed row cut that line off, and with it the buttons (#5), so
            // the row takes whatever height the buttons need at this width.
            listButtonsRow = layout.RowStyles[4];
            this.listButtonsPanel = listButtonsPanel;
            listButtonsPanel.SizeChanged += (s, e) => FitListButtons();

            // Restoring from the taskbar resizes the window, not always the
            // panel, so the row is checked again then too.
            Resize += (s, e) => FitListButtons();

            // Row 5: status text, then Install / Cancel on the right (#11).
            // The status used to sit in the 120-pixel label column and was
            // cut off after a few words, while the main button stretched
            // across the window. Now the text takes the width and the
            // buttons keep a size of their own.
            var actionRow = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 1,
                Margin = new Padding(0)
            };
            actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 200));
            actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
            actionRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            statusLabel = new Label
            {
                UseMnemonic = false, // shows titles and addresses, which may hold "&"
                Text = "Ready",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                Margin = new Padding(3, 0, 12, 0)
            };
            installButton = new Button { Text = "Install Mods", Dock = DockStyle.Fill, Margin = new Padding(3) };
            installButton.Click += InstallMods;
            cancelButton = new Button { Text = "Cancel", Dock = DockStyle.Fill, Margin = new Padding(3), Enabled = false };
            cancelButton.Click += CancelInstallation;

            actionRow.Controls.Add(statusLabel, 0, 0);
            actionRow.Controls.Add(installButton, 1, 0);
            actionRow.Controls.Add(cancelButton, 2, 0);
            layout.Controls.Add(actionRow, 0, 5);
            layout.SetColumnSpan(actionRow, 4);

            // Row 6: progress across the whole width
            progressBar = new ThemedProgressBar
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(3),
                Style = ProgressBarStyle.Continuous
            };

            layout.Controls.Add(progressBar, 0, 6);
            layout.SetColumnSpan(progressBar, 4);

            installTab.Controls.Add(layout);
        }

        private void SetupLogTab()
        {
            logBox = new TextBox
            {
                Multiline = true,
                ScrollBars = ScrollBars.Vertical,
                Dock = DockStyle.Fill,
                ReadOnly = true,
                // The default limit of 32,767 characters made the tab stop
                // showing new lines partway through a run (#10). 0 lifts it
                // to what Windows allows for a multi-line box.
                MaxLength = 0,
                BackColor = Color.White,
                Font = new Font(FontFamily.GenericMonospace, 9 * Theme.TextScale)
            };
            logTab.Controls.Add(logBox);
        }

        private static Label MakeLabel(string text) => new()
        {
            Text = text,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleRight
        };

        #endregion

        #region Updates

        /// <summary>
        /// Silent startup check for a newer release on GitHub. Failures are
        /// only logged - updates must never block using the app.
        /// </summary>
        private async Task CheckForUpdatesAsync()
        {
            if (!settings.CheckForUpdates) return;

            try
            {
                var updateService = new UpdateService();
                var update = await updateService.CheckForUpdateAsync(OnBetaChannel, CancellationToken.None);

                if (!update.UpdateAvailable)
                {
                    logger.Info($"Workshop Manager {update.CurrentVersion} is up to date");
                    return;
                }

                if (settings.SkippedUpdateVersion == update.LatestVersion.ToString())
                {
                    logger.Info($"Update {update.LatestVersion} available but skipped by user choice");
                    return;
                }

                var kind = update.IsPreRelease ? "beta version" : "version";
                var choice = ThemedMessage.Show(
                    $"A new {kind} is available: {update.LatestVersion} " +
                    $"(installed: {update.CurrentVersion}).\n\n" +
                    "Install now? The app will restart automatically.\n\n" +
                    "Yes = update now\nNo = remind me next time\nCancel = skip this version",
                    "Update available",
                    MessageBoxButtons.YesNoCancel,
                    MessageBoxIcon.Information);

                if (choice == DialogResult.Cancel)
                {
                    settings.SkippedUpdateVersion = update.LatestVersion.ToString();
                    settings.Save();
                    return;
                }

                if (choice != DialogResult.Yes) return;

                SetControlsEnabled(false);
                try
                {
                    await updateService.DownloadAndApplyAsync(
                        update, new Progress<string>(UpdateStatus), CancellationToken.None);
                }
                catch (Exception ex)
                {
                    logger.Error($"Update failed: {ex.Message}");
                    SetControlsEnabled(true);
                    UpdateStatus("Ready");

                    if (ThemedMessage.Show(
                        $"The automatic update failed:\n{ex.Message}\n\n" +
                        "Open the download page in the browser instead?",
                        "Update failed", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                    {
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                        {
                            FileName = update.ReleasePageUrl,
                            UseShellExecute = true
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                // No network, rate limit, etc. - never bother the user
                logger.Info($"Update check skipped: {ex.Message}");
            }
        }

        #endregion

        #region Browser

        private async Task InitializeWebViewAsync()
        {
            try
            {
                // User data folder must be writable; the exe folder may not be.
                string userDataFolder = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "WorkshopManager", "WebView2");

                var environment = await CoreWebView2Environment.CreateAsync(null, userDataFolder);
                await webView.EnsureCoreWebView2Async(environment);

                // The browser's own link preview at the bottom left is a
                // window of its own and stayed on screen over other tabs
                // after switching away from the browser. The address bar
                // already shows where a page is.
                webView.CoreWebView2.Settings.IsStatusBarEnabled = false;

                webViewReady = true;
                webView.SourceChanged += (s, e) => OnBrowserNavigated();
                webView.NavigationCompleted += (s, e) => OnBrowserNavigated();

                NavigateTo(settings.BrowserHomeUrl);
                logger.Info("Internal browser initialized");
            }
            catch (Exception ex)
            {
                logger.Warning($"Internal browser unavailable: {ex.Message}");
                browserStatusLabel.Text =
                    "Internal browser unavailable. Please install the Microsoft WebView2 Runtime " +
                    "(https://developer.microsoft.com/microsoft-edge/webview2/).";
            }
        }

        private void NavigateTo(string url)
        {
            if (!webViewReady || string.IsNullOrWhiteSpace(url)) return;

            if (!Regex.IsMatch(url, @"^https?://", RegexOptions.IgnoreCase))
            {
                url = "https://" + url.Trim();
            }

            try
            {
                webView.Source = new Uri(url);
            }
            catch (UriFormatException)
            {
                UpdateStatus("Invalid URL");
            }
        }

        private void OnBrowserNavigated()
        {
            if (!webViewReady) return;

            string url = webView.Source?.ToString() ?? "";
            addressBox.Text = url;

            backButton.Enabled = webView.CanGoBack;
            forwardButton.Enabled = webView.CanGoForward;

            if (browserBusy) return;

            if (Regex.IsMatch(url, @"steamcommunity\.com/(sharedfiles|workshop)/filedetails/.*[?&]id=\d+"))
            {
                currentBrowserAction = BrowserAction.AddCollection;
                addFromBrowserButton.Text = "Add this collection / mod to list";
                addFromBrowserButton.Enabled = true;
            }
            else if (WorkshopListPages.IsListAddress(url) &&
                     WorkshopListPages.KindOf(url) != WorkshopListKind.NotMods)
            {
                currentBrowserAction = BrowserAction.CollectSubscriptions;
                addFromBrowserButton.Text = "Collect items from all pages";
                addFromBrowserButton.Enabled = true;
            }
            else
            {
                currentBrowserAction = BrowserAction.None;
                addFromBrowserButton.Text = "Add to mod list";
                addFromBrowserButton.Enabled = false;
            }
        }

        private async void AddFromBrowser(object sender, EventArgs e)
        {
            if (!webViewReady || browserBusy) return;

            string url = webView.Source?.ToString() ?? "";

            browserBusy = true;
            addFromBrowserButton.Enabled = false;

            try
            {
                if (currentBrowserAction == BrowserAction.AddCollection)
                {
                    await AddFromInputAsync(url);
                }
                else if (currentBrowserAction == BrowserAction.CollectSubscriptions)
                {
                    await CollectSubscriptionsAsync();
                }
            }
            finally
            {
                browserBusy = false;
                OnBrowserNavigated();
            }
        }

        /// <summary>
        /// Collects the mods from all pages of the profile list open in the
        /// browser - subscriptions, or an author's items - with the user's
        /// own session (WorkshopListPages.CollectScript).
        /// </summary>
        private async Task CollectSubscriptionsAsync()
        {
            browserStatusLabel.Text = "Collecting items from all pages...";
            UpdateStatus("Collecting items from browser...");
            var kind = WorkshopListPages.KindOf(webView.Source?.ToString());

            var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

            void Handler(object s, CoreWebView2WebMessageReceivedEventArgs e)
            {
                try { tcs.TrySetResult(e.TryGetWebMessageAsString()); }
                catch { tcs.TrySetResult(e.WebMessageAsJson); }
            }

            webView.CoreWebView2.WebMessageReceived += Handler;
            List<WorkshopItem> items = null;
            BeginListRead();
            var token = cancellationTokenSource.Token;

            try
            {
                int.TryParse(await webView.CoreWebView2.ExecuteScriptAsync(WorkshopListPages.TotalScript), out var shownTotal);
                if (shownTotal >= WorkshopListPages.LargeList && !ConfirmLargeList(shownTotal))
                {
                    throw new OperationCanceledException();
                }

                // Cancel stops the script before its next page; the answer
                // it then sends is not waited for
                using var stop = token.Register(() =>
                {
                    tcs.TrySetCanceled();
                    BeginInvoke(new Action(async () =>
                    {
                        try { await webView.CoreWebView2.ExecuteScriptAsync(WorkshopListPages.CancelCollectScript); }
                        catch { /* the page may be gone */ }
                    }));
                });

                await webView.CoreWebView2.ExecuteScriptAsync(WorkshopListPages.CollectScript);

                // About 2.3 s per page measured (3,741 favourites took 292 s),
                // so a fixed 5 minutes cut the largest lists off; allow 10 s a
                // page. Cancel ends it sooner.
                var pages = (shownTotal + 29) / 30;
                var limit = TimeSpan.FromSeconds(Math.Max(300, pages * 10));
                var completed = await Task.WhenAny(tcs.Task, Task.Delay(limit));
                if (completed != tcs.Task)
                {
                    UpdateStatus("Collecting items timed out");
                    return;
                }

                var result = JObject.Parse(await tcs.Task);
                if ((bool?)result["cancelled"] == true) throw new OperationCanceledException();
                if (!(bool?)result["ok"] ?? true)
                {
                    UpdateStatus($"Collecting items failed: {result["error"]}");
                    return;
                }

                var ids = (result["ids"] as JArray)?.Select(t => (string)t).Where(id => id != null).ToList()
                          ?? new List<string>();
                string fallbackAppId = (string)result["appId"] ?? "";

                if (ids.Count == 0)
                {
                    UpdateStatus("No workshop items found on this page");
                    ThemedMessage.Show(
                        "No workshop items were found. Make sure you are viewing a list with mods in it: " +
                        "your subscribed items for a game, or the Workshop items of an author.",
                        "Nothing found", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                LogListCount(ids.Count, (int?)result["total"] ?? 0);
                UpdateStatus($"Found {ids.Count} items, fetching details...");
                items = await collectionService.GetDetailsAsync(
                    ids, token, new Progress<string>(UpdateStatus), fallbackAppId);
                if (kind == WorkshopListKind.Published) FileUnderAuthor(items, (string)result["owner"]);
            }
            catch (OperationCanceledException)
            {
                ListReadCancelled();
            }
            catch (Exception ex)
            {
                logger.Error($"Collecting subscriptions failed: {ex.Message}");
                UpdateStatus("Collecting items failed");
            }
            finally
            {
                webView.CoreWebView2.WebMessageReceived -= Handler;
                browserStatusLabel.Text = "";
                EndListRead();
            }

            if (items != null) await CheckAddedModsAsync(AddItemsToList(items));
        }

        #endregion

        #region Mod list

        /// <summary>
        /// Adds everything a profile's Workshop page lists, read signed out
        /// from the pasted address (#13).
        /// </summary>
        private async Task AddFromListAddressAsync(string address)
        {
            var kind = WorkshopListPages.KindOf(address);
            if (kind == WorkshopListKind.NotMods)
            {
                ThemedMessage.Show(
                    "This page lists collections or guides, not mods. To add a collection, open it and " +
                    "use its own address.",
                    "No mods at this address", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            List<WorkshopItem> items = null;
            BeginListRead();
            try
            {
                var token = cancellationTokenSource.Token;
                var progress = new Progress<string>(UpdateStatus);
                var list = await WorkshopListPages.ReadAllAsync(address, token, progress, ConfirmLargeList);

                if (list.Ids.Count == 0)
                {
                    UpdateStatus("Ready");
                    ThemedMessage.Show(
                        $"{list.OwnerName} has no public Workshop items at this address.",
                        "Nothing found", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                LogListCount(list.Ids.Count, list.Total);
                items = await collectionService.GetDetailsAsync(list.Ids, token, progress);
                if (kind == WorkshopListKind.Published) FileUnderAuthor(items, list.OwnerName);
            }
            catch (OperationCanceledException)
            {
                ListReadCancelled();
            }
            catch (Exception ex)
            {
                logger.Error($"Could not read the Workshop list: {ex.Message}");
                ThemedMessage.Show(
                    $"Could not read the Workshop items at this address:\n{ex.Message}",
                    "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                UpdateStatus("Ready");
            }
            finally
            {
                EndListRead();
            }

            if (items == null) return;
            var added = AddItemsToList(items);
            urlBox.Clear();
            await CheckAddedModsAsync(added);
        }

        /// <summary>
        /// Reading a list's pages can take minutes; the controls are locked
        /// and Cancel stops it, as during a requirement check.
        /// </summary>
        private void BeginListRead()
        {
            SetControlsEnabled(false);
            cancellationTokenSource = new CancellationTokenSource();
            cancelButton.Enabled = true;
        }

        private void EndListRead()
        {
            SetControlsEnabled(true);
            cancelButton.Enabled = false;
            ModListSelectionChanged(null, EventArgs.Empty);
        }

        private void ListReadCancelled()
        {
            logger.Info("Reading the Workshop list was cancelled; nothing was added");
            UpdateStatus("Ready");
        }

        /// <summary>Asks before a list of thousands of mods is read and checked.</summary>
        private bool ConfirmLargeList(int total)
        {
            if (InvokeRequired) return (bool)Invoke(new Func<int, bool>(ConfirmLargeList), total);

            return ThemedMessage.Show(
                $"This list has {total:N0} mods.\n\n" +
                "Reading them all and checking what they require can take a long time - with " +
                "Steam's limit on page requests, several hours. You can cancel at any time.\n\n" +
                $"Add all {total:N0} mods?",
                "Large list", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
        }

        /// <summary>Has the archive keep an author's mods in one folder.</summary>
        private static void FileUnderAuthor(IEnumerable<WorkshopItem> items, string author)
        {
            foreach (var item in items) item.AuthorFolder = author ?? "";
        }

        private void LogListCount(int found, int total)
        {
            if (total > found) logger.Warning($"Steam counts {total} items in this list, but shows only {found}");
            else logger.Info($"Collected {found} items from the list");
        }

        /// <summary>
        /// Adds several mods and collections pasted at once. Everything is
        /// looked up first and added together, so an error or Cancel on the
        /// way leaves the list as it was. Entries that are no Workshop link
        /// or id are named and left out; so are profile addresses, which are
        /// read page by page and belong into the field on their own.
        /// </summary>
        private async Task AddSeveralAsync(List<string> entries)
        {
            var ids = new List<string>();
            var skipped = new List<string>();
            foreach (var entry in entries)
            {
                var id = WorkshopListPages.IsListAddress(entry) ? null : CollectionService.ExtractWorkshopId(entry);
                if (id == null) skipped.Add(entry);
                else if (!ids.Contains(id)) ids.Add(id);
            }

            if (skipped.Count > 0)
            {
                const int shown = 5;
                var list = string.Join("\n", skipped.Take(shown).Select(s => s.Length > 80 ? s.Substring(0, 77) + "..." : s)) +
                           (skipped.Count > shown ? $"\nand {skipped.Count - shown} more" : "");
                var text = $"Not a link or id of a mod or collection:\n\n{list}\n\n" +
                           "The address of an author's Workshop items has to be added on its own.";

                if (ids.Count == 0)
                {
                    ThemedMessage.Show(text, "Invalid input", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (ThemedMessage.Show($"{text}\n\nAdd the other {ids.Count}?", "Some entries are not usable",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            }

            var items = new List<WorkshopItem>();
            BeginListRead();
            try
            {
                var token = cancellationTokenSource.Token;
                var progress = new Progress<string>(UpdateStatus);

                UpdateStatus($"Looking up {ids.Count} Workshop entries...");
                var collections = await collectionService.FindCollectionsAsync(ids, token);
                var singles = ids.Where(id => !collections.Contains(id)).ToList();
                var details = (await collectionService.GetDetailsAsync(singles, token, progress)).ToDictionary(m => m.ModId);

                foreach (var id in ids)
                {
                    if (details.TryGetValue(id, out var single))
                    {
                        items.Add(single);
                        continue;
                    }

                    var collection = await collectionService.GetCollectionAsync(id, token, progress);
                    if (collection == null) throw new InvalidOperationException($"Steam no longer lists the collection {id}.");
                    if (!AskForLinkedCollections(collection, out var included)) throw new OperationCanceledException();
                    items.AddRange(await collectionService.GetItemsAsync(collection, included, token, progress));
                }
            }
            catch (OperationCanceledException)
            {
                logger.Info("Adding the entries was cancelled; nothing was added");
                UpdateStatus("Ready");
                return;
            }
            catch (Exception ex)
            {
                logger.Error($"Could not look up the Workshop entries: {ex.Message}");
                ThemedMessage.Show(
                    $"Could not look up the Workshop entries, nothing was added:\n{ex.Message}",
                    "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                UpdateStatus("Ready");
                return;
            }
            finally
            {
                EndListRead();
            }

            var added = AddItemsToList(items);
            urlBox.Clear();
            await CheckAddedModsAsync(added);
        }

        /// <summary>
        /// Asks which linked collections to include, if there are any. Null
        /// in <paramref name="included"/> means there was nothing to choose.
        /// False if the user cancelled.
        /// </summary>
        private bool AskForLinkedCollections(CollectionNode collection, out IReadOnlyCollection<string> included)
        {
            included = null;
            if (collection.Linked.Count == 0) return true;

            using var dialog = new LinkedCollectionsDialog(collection, CurrentLayout.CollectionFolders);
            if (dialog.ShowDialog(this) != DialogResult.OK) return false;
            included = dialog.IncludedIds;
            return true;
        }

        private async Task AddFromInputAsync(string input)
        {
            var entries = CollectionService.SplitEntries(input);
            if (entries.Count > 1)
            {
                await AddSeveralAsync(entries);
                return;
            }

            if (WorkshopListPages.IsListAddress(input))
            {
                await AddFromListAddressAsync(input);
                return;
            }

            var id = CollectionService.ExtractWorkshopId(input);
            if (id == null)
            {
                ThemedMessage.Show(
                    "Please enter a Steam Workshop URL or a numeric workshop id.\n" +
                    "Example: https://steamcommunity.com/sharedfiles/filedetails/?id=123456789\n\n" +
                    "For all mods of an author, enter the address of their Workshop items:\n" +
                    "https://steamcommunity.com/id/NAME/myworkshopfiles/",
                    "Invalid input", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            addUrlButton.Enabled = false;
            try
            {
                UpdateStatus($"Resolving workshop id {id}...");
                var progress = new Progress<string>(UpdateStatus);
                var collection = await collectionService.GetCollectionAsync(id, CancellationToken.None, progress);

                List<WorkshopItem> items;
                if (collection == null)
                {
                    // Not a collection: a single mod
                    items = await collectionService.GetDetailsAsync(new[] { id }, CancellationToken.None, progress);
                }
                else
                {
                    if (!AskForLinkedCollections(collection, out var included))
                    {
                        UpdateStatus("Ready");
                        return;
                    }

                    items = await collectionService.GetItemsAsync(collection, included, CancellationToken.None, progress);

                    if (items.Count == 0)
                    {
                        UpdateStatus("Ready");
                        ThemedMessage.Show(
                            "Nothing to add: the collection has no mods of its own, and none of its " +
                            "linked collections were chosen.",
                            "Nothing added", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }
                }

                var added = AddItemsToList(items);
                urlBox.Clear();

                await CheckAddedModsAsync(added);
            }
            catch (Exception ex)
            {
                logger.Error($"Could not resolve workshop id {id}: {ex.Message}");
                ThemedMessage.Show(
                    $"Could not resolve the workshop item:\n{ex.Message}",
                    "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                UpdateStatus("Ready");
            }
            finally
            {
                addUrlButton.Enabled = true;
            }
        }

        /// <summary>
        /// Loads every mod installed in the configured target directories
        /// from its mod_&lt;id&gt;.info file. Works entirely offline and also
        /// lists mods whose Workshop page no longer exists.
        /// </summary>
        private async void LoadInstalledLibrary(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(targetDirBox.Text))
            {
                ThemedMessage.Show(
                    "Please select the install folder first - that is where the mod info files are stored.",
                    "No install folder", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // The library is the richer source and survives a wiped game
            // folder; the info files still cover anything installed before the
            // library existed, or by an older version.
            var installed = library.All();
            var known = new HashSet<string>(installed.Select(m => m.ModId));

            var fromDisk = InstallationService.LoadInstalledMods(CurrentLayout, targetDirBox.Text);
            var recovered = fromDisk.Where(m => known.Add(m.ModId)).ToList();
            installed.AddRange(recovered);

            if (installed.Count == 0)
            {
                ThemedMessage.Show(
                    "No installed mods found yet. The library fills up as you install mods " +
                    "with this app, and it keeps their details even after a mod disappears " +
                    "from the Workshop.",
                    "Nothing found", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            logger.Info($"Loaded {installed.Count} mods " +
                        $"({installed.Count - recovered.Count} from the library, " +
                        $"{recovered.Count} from info files on disk)");
            AddItemsToList(installed);

            // Stored names of required mods can be years old; one quick
            // request brings them up to date.
            UpdateStatus("Updating the names of required mods...");
            await RefreshRequirementNamesAsync(installed.Where(m => m.RequiredMods.Count > 0).ToList(), CancellationToken.None);
            UpdateStatus("Ready");
        }

        /// <summary>
        /// Looks up the requirements of the selected mods, or of the whole
        /// list, and reports what is missing. Mods are checked on their own
        /// when they are added and before they are installed; this button is
        /// for an overview, and for mods that came in without a check - say,
        /// from the installed library.
        /// </summary>
        private async void CheckRequirements(object sender, EventArgs e)
        {
            var targets = modListView.SelectedItems.Count > 0
                ? modListView.SelectedItems.Cast<ListViewItem>()
                    .Select(lvi => lvi.Tag as WorkshopItem).Where(m => m != null).ToList()
                : modItems.ToList();

            if (targets.Count == 0)
            {
                ThemedMessage.Show("The mod list is empty.", "Nothing to check",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            // More than 20 pages ask how to go about it, in FetchRequirementsAsync
            var pending = targets.Where(m => !m.RequirementsChecked).ToList();

            var outcome = new RequirementCheck();

            if (pending.Count > 0)
            {
                SetControlsEnabled(false);
                cancelButton.Enabled = true;
                cancellationTokenSource = new CancellationTokenSource();

                try
                {
                    outcome = await FetchRequirementsAsync(pending, cancellationTokenSource.Token);
                }
                catch (OperationCanceledException)
                {
                    logger.Warning("Requirement check cancelled");
                }
                finally
                {
                    SetControlsEnabled(true);
                    cancelButton.Enabled = false;
                    progressBar.Value = 0;
                    UpdateStatus("Ready");

                    // Let the detail pane pick up the requirements of whatever
                    // is selected right now
                    ModListSelectionChanged(null, EventArgs.Empty);
                }
            }

            // Mods checked earlier keep the names of that day; refresh them
            var checkedBefore = targets.Where(m => m.RequirementsChecked && !pending.Contains(m) && m.RequiredMods.Count > 0).ToList();
            if (checkedBefore.Count > 0) await RefreshRequirementNamesAsync(checkedBefore, CancellationToken.None);

            await ReportRequirementsAsync(targets, outcome);
        }

        /// <summary>The result of looking up requirements on the Workshop.</summary>
        private class RequirementCheck
        {
            public int Fetched { get; set; }
            public int FromLibrary { get; set; }
            public int Failed { get; set; }

            /// <summary>Steam refused further requests; the rest were not asked for.</summary>
            public bool Refused { get; set; }

            /// <summary>Mods left for later because the user chose "Not now".</summary>
            public int Postponed { get; set; }

            /// <summary>
            /// Pages came back in a layout this version cannot read, so many
            /// in a row that Steam has most likely changed its Workshop pages.
            /// </summary>
            public bool Unrecognised { get; set; }
        }

        /// <summary>
        /// Unrecognised pages in a row, with none read in between, before the
        /// check stops: one such page is a mod that is hidden or gone, five
        /// are a changed layout, and asking for the rest would only cost
        /// requests.
        /// </summary>
        private const int UnrecognisedPagesBeforeStop = 5;

        /// <summary>Said once per session, not after every check.</summary>
        private bool layoutChangeReported;

        /// <summary>
        /// Looks up the requirements of the given mods. What the library
        /// knows for the very same version is taken from there; everything
        /// else costs one Workshop page request, which also brings the
        /// gallery and the authors, so archiving needs no second request for
        /// them. Stops asking once Steam refuses requests as too many.
        /// Cancellation propagates.
        /// </summary>
        private async Task<RequirementCheck> FetchRequirementsAsync(List<WorkshopItem> pending, CancellationToken token)
        {
            var outcome = new RequirementCheck();
            var toFetch = new List<WorkshopItem>();

            foreach (var mod in pending)
            {
                var entry = library.Find(mod.ModId);
                if (entry != null && entry.RequirementsChecked && mod.TimeUpdated > 0 && entry.TimeUpdated == mod.TimeUpdated)
                {
                    mod.RequiredMods = new List<ModRequirement>(entry.RequiredMods);
                    mod.RequiredDlc = new List<ModRequirement>(entry.RequiredDlc);
                    mod.RequirementsChecked = true;
                    if (mod.Authors.Count == 0 && entry.Authors?.Count > 0) mod.Authors = new List<ModAuthor>(entry.Authors);
                    UpdateListViewItem(mod);
                    outcome.FromLibrary++;
                }
                else
                {
                    toFetch.Add(mod);
                }
            }

            if (outcome.FromLibrary > 0)
            {
                await RefreshRequirementNamesAsync(pending.Where(m => !toFetch.Contains(m)).ToList(), token);
            }

            // Steam answers about 20 pages in a row, then refuses for a while
            var pace = LargeCheckPace.AllAtOnce;
            if (toFetch.Count > LargeCheckDialog.Threshold)
            {
                pace = LargeCheckDialog.Remembered(settings.LargeRequirementCheck) ?? AskLargeCheckPace(toFetch.Count);
                if (pace == LargeCheckPace.NotNow)
                {
                    outcome.Postponed = toFetch.Count;
                    logger.Info($"Requirement check of {toFetch.Count} mods left for later; " +
                                "they are checked before they are installed");
                    RememberRequirements(pending);
                    return outcome;
                }
                logger.Info($"Checking the requirements of {toFetch.Count} mods " +
                            (pace == LargeCheckPace.InSteps
                                ? $"in steps of {StepSize}, {StepPause.TotalMinutes:0} minutes apart"
                                : "all at once, waiting out refusals"));
            }

            var unrecognisedInRow = 0;
            var anyRead = false;

            for (int i = 0; i < toFetch.Count; i++)
            {
                token.ThrowIfCancellationRequested();

                // In steps: a pause before every step but the first
                if (pace == LargeCheckPace.InSteps && i > 0 && i % StepSize == 0)
                {
                    var until = DateTime.Now + StepPause;
                    UpdateStatus($"Checked {i} of {toFetch.Count} - pausing until {until:HH:mm} to stay under " +
                                 "Steam's limit. Cancel stops.");
                    await Task.Delay(StepPause, token);
                }

                var mod = toFetch[i];
                UpdateStatus($"Checking requirements {i + 1} of {toFetch.Count}: {mod.Title}");
                progressBar.Value = (int)((i + 1) * 100.0 / toFetch.Count);

                try
                {
                    mod.ApplyPage(await RequirementsService.FetchWorkshopPageAsync(mod.ModId, token));
                    outcome.Fetched++;
                    unrecognisedInRow = 0;
                    anyRead = true;

                    // The row carries the requirements now, so it has to be
                    // redrawn as each result comes in.
                    UpdateListViewItem(mod);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.TooManyRequests)
                {
                    outcome.Refused = true;
                    outcome.Failed += toFetch.Count - i;
                    logger.Warning("Steam kept refusing requests (too many requests) through every wait. " +
                                   $"The requirements of {toFetch.Count - i} mod(s) stay unchecked; " +
                                   "they are checked again before they are installed.");
                    break;
                }
                catch (UnrecognisedPageException ex)
                {
                    // Recorded as unchecked, never as "none": a later check
                    // with a version that reads the page fills it in.
                    outcome.Failed++;
                    unrecognisedInRow++;
                    logger.Warning($"Could not read the Workshop page of {mod.ModId}: {ex.Message}");

                    if (!anyRead && unrecognisedInRow >= UnrecognisedPagesBeforeStop)
                    {
                        outcome.Unrecognised = true;
                        outcome.Failed += toFetch.Count - i - 1;
                        logger.Warning($"{unrecognisedInRow} Workshop pages in a row could not be read. Steam has " +
                                       "probably changed their layout; the check stops here and asks for no more pages.");
                        break;
                    }
                }
                catch (Exception ex)
                {
                    outcome.Failed++;
                    logger.Warning($"Could not read requirements for {mod.ModId}: {ex.Message}");
                }
            }

            if (outcome.Unrecognised) ReportLayoutChange();

            RememberRequirements(pending);
            return outcome;
        }

        /// <summary>
        /// Brings the names of required mods taken from the library up to
        /// date. What a mod requires changes only with the mod, but the
        /// required mods get renamed on their own: the library kept "that DAMN
        /// Library - Mangled animated parts are a base game issue." long after
        /// the library itself had dropped the notice. One Web API request for
        /// all of them, which Steam does not limit like pages. A failure keeps
        /// the stored names.
        /// </summary>
        private async Task RefreshRequirementNamesAsync(List<WorkshopItem> mods, CancellationToken token)
        {
            var ids = mods.SelectMany(m => m.RequiredMods).Select(r => r.Id).Distinct().ToList();
            if (ids.Count == 0) return;

            try
            {
                var titles = (await collectionService.GetDetailsAsync(ids, token))
                    .Where(d => d.TimeUpdated > 0 && !string.IsNullOrWhiteSpace(d.Title))
                    .ToDictionary(d => d.ModId, d => d.Title);

                var renamedMods = new List<WorkshopItem>();
                foreach (var mod in mods)
                {
                    var renamed = false;
                    foreach (var requirement in mod.RequiredMods)
                    {
                        if (titles.TryGetValue(requirement.Id, out var title) && title != requirement.Name)
                        {
                            requirement.Name = title;
                            renamed = true;
                        }
                    }
                    if (renamed)
                    {
                        UpdateListViewItem(mod);
                        renamedMods.Add(mod);
                    }
                }

                // The library keeps the new names, so they do not come back
                // with the next load; info files follow with the next run.
                if (renamedMods.Count > 0)
                {
                    RememberRequirements(renamedMods);
                    logger.Info($"Brought the names of required mods up to date for {renamedMods.Count} mod(s)");
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.Warning($"Could not refresh the names of required mods: {ex.Message}");
            }
        }

        /// <summary>Mods per step when checking in steps, from the settings.</summary>
        private int StepSize => Math.Clamp(settings.RequirementStepSize, 5, 20);

        /// <summary>Pause between two steps, from the settings.</summary>
        private TimeSpan StepPause => TimeSpan.FromMinutes(Math.Clamp(settings.RequirementStepPauseMinutes, 1, 30));

        /// <summary>
        /// Asks how to check more than 20 mods, and keeps the answer when the
        /// user wants it kept.
        /// </summary>
        private LargeCheckPace AskLargeCheckPace(int pages)
        {
            using var dialog = new LargeCheckDialog(pages, StepSize, (int)StepPause.TotalMinutes);
            dialog.ShowDialog(this);

            if (dialog.Remember && dialog.Choice != LargeCheckPace.NotNow)
            {
                settings.LargeRequirementCheck = LargeCheckDialog.ToSetting(dialog.Choice);
                settings.Save();
            }

            return dialog.Choice;
        }

        /// <summary>
        /// Tells the user, once per session, that the Workshop pages cannot be
        /// read - and that nothing wrong was recorded because of it.
        /// </summary>
        private void ReportLayoutChange()
        {
            if (layoutChangeReported) return;
            layoutChangeReported = true;

            ThemedMessage.Show(
                "The Workshop pages could not be read: Steam seems to have changed their layout.\n\n" +
                "Requirements, gallery images and authors stay unchecked for now - nothing wrong is " +
                "recorded, and mods still install. A later version of Workshop Manager that reads the " +
                "new pages fills them in.\n\n" +
                "Please check for an update, or report it on GitHub if there is none yet.",
                "Workshop pages not readable", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        /// <summary>
        /// Refreshes what the library knows, but does not add mods that were
        /// never installed - the library is an inventory, not a wish list.
        /// </summary>
        private void RememberRequirements(IEnumerable<WorkshopItem> mods)
        {
            var touched = false;
            foreach (var mod in mods)
            {
                if (!mod.RequirementsChecked || library.Find(mod.ModId) == null) continue;
                library.Record(mod, "");
                touched = true;
            }
            if (touched) library.Save();
        }

        /// <summary>
        /// Checks the requirements of mods just added to the list and offers
        /// the missing ones, then does the same for whatever that added. Runs
        /// with the controls disabled and can be cancelled; what is left
        /// unchecked is checked before installing.
        /// </summary>
        private async Task CheckAddedModsAsync(List<WorkshopItem> added)
        {
            if (added == null || added.Count == 0) return;

            // Mods added while something else runs - a script's mods once
            // their titles arrived, say - are checked before installing.
            if (operationRunning) return;

            SetControlsEnabled(false);
            cancelButton.Enabled = true;
            cancellationTokenSource = new CancellationTokenSource();

            try
            {
                await CheckAndOfferAsync(added, cancellationTokenSource.Token);
            }
            catch (OperationCanceledException)
            {
                logger.Warning("Requirement check cancelled; unchecked mods are checked before they are installed");
            }
            catch (Exception ex)
            {
                logger.Warning($"Could not check the requirements of the added mods: {ex.Message}");
            }
            finally
            {
                SetControlsEnabled(true);
                cancelButton.Enabled = false;
                progressBar.Value = 0;
                UpdateStatus("Ready");
                ModListSelectionChanged(null, EventArgs.Empty);
            }
        }

        /// <summary>
        /// Checks the given mods, offers what they need, and repeats for the
        /// mods that adds - until nothing new comes in. Returns the outcome
        /// of all checks together.
        /// </summary>
        private async Task<RequirementCheck> CheckAndOfferAsync(List<WorkshopItem> mods, CancellationToken token)
        {
            var total = new RequirementCheck();
            var round = mods;

            while (round.Count > 0)
            {
                var pending = round.Where(m => !m.RequirementsChecked).ToList();
                if (pending.Count > 0)
                {
                    var outcome = await FetchRequirementsAsync(pending, token);
                    total.Fetched += outcome.Fetched;
                    total.FromLibrary += outcome.FromLibrary;
                    total.Failed += outcome.Failed;
                    total.Refused |= outcome.Refused;
                    progressBar.Value = 0;
                }

                round = await OfferMissingRequirementsAsync(round, includeDlcOnly: false, token);
                if (total.Refused) break;
            }

            // Count only mods whose requirements are known: those left for
            // later would make "11 of 183" read as if 172 needed nothing.
            var known = mods.Count(m => m.RequirementsChecked);
            var found = mods.Count(m => m.RequirementsChecked && (m.RequiredMods.Count > 0 || m.RequiredDlc.Count > 0));
            var unknown = mods.Count - known;
            logger.Info($"Requirements: {total.Fetched} looked up, {total.FromLibrary} known from the library, " +
                        $"{total.Failed} not read; {found} of {known} checked mod(s) declare some" +
                        (unknown > 0 ? $", {unknown} not checked yet" : ""));
            return total;
        }

        /// <summary>
        /// Shows the mods among the given ones that need mods missing from
        /// the list, and adds the ones the user keeps checked. Returns the
        /// mods added, empty if none.
        /// </summary>
        private async Task<List<WorkshopItem>> OfferMissingRequirementsAsync(
            IEnumerable<WorkshopItem> mods, bool includeDlcOnly, CancellationToken token)
        {
            var inList = new HashSet<string>(modItems.Select(m => m.ModId));
            var needs = RequirementsDialog.MissingFor(mods, inList, includeDlcOnly);
            if (needs.Count == 0) return new List<WorkshopItem>();

            IReadOnlyCollection<string> chosen;
            using (var dialog = new RequirementsDialog(needs))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return new List<WorkshopItem>();
                chosen = dialog.SelectedIds;
            }
            if (chosen.Count == 0) return new List<WorkshopItem>();

            UpdateStatus($"Fetching details for {chosen.Count} required mod(s)...");
            var items = await collectionService.GetDetailsAsync(
                chosen.ToList(), token, new Progress<string>(UpdateStatus));

            // A required mod goes where the first mod that needs it goes, so
            // an archived collection keeps what it depends on beside it.
            foreach (var item in items)
            {
                var needer = needs.FirstOrDefault(n => n.Mods.Any(r => r.Id == item.ModId)).Mod;
                if (needer == null) continue;

                item.AuthorFolder = needer.AuthorFolder;
                item.CollectionTitle = needer.CollectionTitle;
                item.Collection = needer.Collection;
                item.LinkedCollectionTitle = needer.LinkedCollectionTitle;
                item.LinkedCollection = needer.LinkedCollection;
            }

            return AddItemsToList(items);
        }

        private async Task ReportRequirementsAsync(List<WorkshopItem> targets, RequirementCheck outcome)
        {
            var evaluated = targets.Where(m => m.RequirementsChecked).ToList();
            if (evaluated.Count == 0)
            {
                if (outcome.Failed > 0)
                {
                    ThemedMessage.Show(
                        "The requirements could not be read" +
                        (outcome.Refused ? ": Steam is refusing requests for now. Try again later." : ". See the Log tab."),
                        "Requirements", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                UpdateStatus("Ready");
                return;
            }

            var added = await OfferMissingRequirementsAsync(evaluated, includeDlcOnly: true, CancellationToken.None);
            if (added.Count > 0)
            {
                await CheckAddedModsAsync(added);
                return;
            }

            var inList = new HashSet<string>(modItems.Select(m => m.ModId));
            if (RequirementsDialog.MissingFor(evaluated, inList, includeDlcOnly: true).Count > 0)
            {
                // The dialog has shown it all, and the user chose
                return;
            }

            var declaring = evaluated.Count(m => m.RequiredMods.Count > 0 || m.RequiredDlc.Count > 0);
            var message = $"Checked {evaluated.Count} mod(s): " +
                (declaring == 0
                    ? "none of them declares a requirement."
                    : $"{declaring} declare requirements, and everything they need is in your list.");

            if (outcome.Failed > 0)
            {
                message += $"\n\nCould not be read: {outcome.Failed}" +
                           (outcome.Refused ? " (Steam is refusing requests for now)" : "");
            }

            message += "\n\n" + RequirementsDialog.ScopeNote;
            ThemedMessage.Show(message, "Requirements", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void LoadScriptFile(object sender, EventArgs e)
        {
            using var dialog = new OpenFileDialog
            {
                Filter = "Text files (*.txt)|*.txt|All files (*.*)|*.*",
                Title = "Select a SteamCMD script file (e.g. generated on softknight.de)"
            };

            if (dialog.ShowDialog() != DialogResult.OK) return;

            try
            {
                var items = CollectionService.ParseScript(dialog.FileName);
                if (items.Count == 0)
                {
                    ThemedMessage.Show(
                        "No 'workshop_download_item' commands were found in the selected file.",
                        "Nothing found", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                settings.LastScriptFile = dialog.FileName;
                var added = AddItemsToList(items);

                // Enrich the ids from the script with titles/sizes, then check
                // their requirements - in that order, so the check can name them
                _ = EnrichThenCheckAsync(items, added);
            }
            catch (Exception ex)
            {
                ThemedMessage.Show($"Could not read script file: {ex.Message}",
                    "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private async Task EnrichThenCheckAsync(List<WorkshopItem> scriptItems, List<WorkshopItem> added)
        {
            await EnrichScriptItemsAsync(scriptItems);
            await CheckAddedModsAsync(added);
        }

        private async Task EnrichScriptItemsAsync(List<WorkshopItem> scriptItems)
        {
            try
            {
                var ids = scriptItems.Select(i => i.ModId).ToList();
                var detailed = await collectionService.GetDetailsAsync(ids, CancellationToken.None,
                    new Progress<string>(UpdateStatus));
                var byId = detailed.ToDictionary(d => d.ModId);

                foreach (var item in modItems)
                {
                    if (byId.TryGetValue(item.ModId, out var d) && d.TimeUpdated > 0)
                    {
                        item.Title = d.Title;
                        item.FileSize = d.FileSize;
                        item.TimeUpdated = d.TimeUpdated;
                        if (string.IsNullOrEmpty(item.AppId)) item.AppId = d.AppId;
                        UpdateListViewItem(item);
                    }
                }

                RefreshInstalledStatus();
            }
            catch (Exception ex)
            {
                logger.Warning($"Could not fetch details for script mods: {ex.Message}");
                UpdateStatus("Ready");
            }
        }

        /// <summary>Adds mods to the list and returns those that were not in it yet.</summary>
        private List<WorkshopItem> AddItemsToList(IEnumerable<WorkshopItem> items)
        {
            if (InvokeRequired)
            {
                return (List<WorkshopItem>)Invoke(new Func<IEnumerable<WorkshopItem>, List<WorkshopItem>>(AddItemsToList), items);
            }

            int added = 0, duplicates = 0;
            var newItems = new List<WorkshopItem>();
            var existingIds = new HashSet<string>(modItems.Select(m => m.ModId));

            foreach (var item in items)
            {
                if (!existingIds.Add(item.ModId))
                {
                    duplicates++;
                    continue;
                }

                modItems.Add(item);
                newItems.Add(item);
                added++;
            }

            RebuildModListView();
            RefreshInstalledStatus();

            UpdateStatus(duplicates > 0
                ? $"Added {added} mods ({duplicates} already in list)"
                : $"Added {added} mods");

            if (added > 0)
            {
                tabControl.SelectedTab = installTab;
            }

            return newItems;
        }

        /// <summary>
        /// Repopulates the list view from <see cref="modItems"/>, honouring the
        /// current filter text. Filtering only affects what is displayed -
        /// installing always works on the complete list.
        /// </summary>
        private void RebuildModListView()
        {
            if (InvokeRequired)
            {
                Invoke(new Action(RebuildModListView));
                return;
            }

            var filter = searchBox?.Text ?? "";

            modListView.BeginUpdate();
            try
            {
                modListView.Items.Clear();
                listViewItems.Clear();

                foreach (var item in ModSort.Apply(modItems, sortColumn, sortDescending))
                {
                    if (!item.Matches(filter)) continue;

                    var lvi = new ListViewItem(item.Title) { Tag = item };
                    lvi.SubItems.Add(item.ModId);
                    lvi.SubItems.Add(item.AppId);
                    lvi.SubItems.Add(item.FileSizeText);
                    lvi.SubItems.Add(item.TimeUpdatedText);
                    lvi.SubItems.Add(item.StatusText);
                    lvi.SubItems.Add(item.RequirementsText);

                    modListView.Items.Add(lvi);
                    listViewItems[item] = lvi;
                    ApplyRowAppearance(item, lvi);
                }
            }
            finally
            {
                modListView.EndUpdate();
            }

            // The vertical scroll bar appears only now, so the last column has
            // to be measured against the reduced client width again.
            Theme.StretchLastColumn(modListView);

            if (!string.IsNullOrWhiteSpace(filter))
            {
                UpdateStatus($"Showing {modListView.Items.Count} of {modItems.Count} mods");
            }
        }

        /// <summary>
        /// A click on a column header sorts the list by it; a second click on
        /// the same header turns the order round. Only the list shown changes:
        /// mods are still installed in the order they were added. The marked
        /// mods stay marked.
        /// </summary>
        private void SortByColumn(object sender, ColumnClickEventArgs e)
        {
            if (e.Column == sortColumn) sortDescending = !sortDescending;
            else
            {
                sortColumn = e.Column;
                sortDescending = false;
            }

            // The header draws an arrow for this; see Theme.StyleListView
            for (int i = 0; i < modListView.Columns.Count; i++)
            {
                modListView.Columns[i].Tag = i == sortColumn
                    ? (sortDescending ? Theme.SortedDescending : Theme.SortedAscending)
                    : null;
            }
            modListView.Invalidate(true);

            var marked = modListView.SelectedItems.Cast<ListViewItem>()
                .Select(lvi => lvi.Tag as WorkshopItem).Where(m => m != null).ToHashSet();
            var focused = modListView.FocusedItem?.Tag as WorkshopItem;

            RebuildModListView();

            foreach (ListViewItem lvi in modListView.Items)
            {
                if (lvi.Tag is WorkshopItem mod && marked.Contains(mod)) lvi.Selected = true;
            }
            if (focused != null && listViewItems.TryGetValue(focused, out var again))
            {
                again.Focused = true;
                again.EnsureVisible();
            }
        }

        private bool listButtonsFitPending;

        /// <summary>
        /// Sizes the row of list buttons to the lines they wrap into at the
        /// panel's current width.
        ///
        /// Applied after the layout pass that asked for it, never within it:
        /// a row height changed mid-pass was not always laid out again, and
        /// after minimizing and restoring the row stayed far too tall (#5).
        /// </summary>
        private void FitListButtons()
        {
            if (listButtonsPanel == null || listButtonsRow == null) return;

            if (!IsHandleCreated)
            {
                ApplyListButtonsHeight();
                return;
            }

            if (listButtonsFitPending) return;
            listButtonsFitPending = true;
            BeginInvoke(new Action(() =>
            {
                listButtonsFitPending = false;
                ApplyListButtonsHeight();
            }));
        }

        private void ApplyListButtonsHeight()
        {
            // Minimized, the window is laid out at a tiny width at which every
            // button would need a line of its own. Nothing to fit then; the
            // restore brings a resize of its own.
            if (WindowState == FormWindowState.Minimized) return;

            var width = listButtonsPanel.Width;
            if (width <= 0) return;

            // Narrower than its widest control, the panel is between two
            // layouts rather than really that narrow
            var widest = 0;
            foreach (Control control in listButtonsPanel.Controls)
            {
                widest = Math.Max(widest, control.Width + control.Margin.Horizontal);
            }
            if (width < widest) return;

            var needed = listButtonsPanel.GetPreferredSize(new Size(width, 0)).Height;
            needed = Math.Max(needed, Px(36));

            // Changing the height resizes the panel and comes back here; the
            // comparison ends that loop.
            if ((int)listButtonsRow.Height != needed) listButtonsRow.Height = needed;
        }

        /// <summary>
        /// Gives the detail pane a sensible starting width once the form has
        /// a real size. Setting SplitterDistance earlier throws, because the
        /// container is still at its design size then.
        /// </summary>
        private void ApplyInitialSplitterDistance()
        {
            try
            {
                int listMin = Px(320);
                int detailMin = Px(260);

                // Distance first, minimum sizes afterwards - the reverse order
                // fails validation while the splitter still sits at its default.
                var max = listSplit.Width - detailMin - listSplit.SplitterWidth;
                if (max <= listMin) return;

                listSplit.SplitterDistance = Math.Clamp(listSplit.Width - Px(360), listMin, max);
                listSplit.Panel1MinSize = listMin;
                listSplit.Panel2MinSize = detailMin;
            }
            catch
            {
                // Keep the default split rather than failing startup
            }
        }

        /// <summary>
        /// Shows a page in the built-in browser instead of an external one, so
        /// the user stays inside the app and keeps their Steam session.
        /// </summary>
        private void OpenInInternalBrowser(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return;

            tabControl.SelectedTab = browserTab;
            NavigateTo(url);
        }

        private void OpenSelectedModInBrowser()
        {
            if (modListView.SelectedItems.Count == 0) return;
            if (modListView.SelectedItems[0].Tag is WorkshopItem item)
            {
                OpenInInternalBrowser(item.WorkshopUrl);
            }
        }

        /// <summary>
        /// Builds the row menu on demand: the required mods differ per row and
        /// are only known once the requirements have been checked.
        /// </summary>
        private void BuildModContextMenu(object sender, System.ComponentModel.CancelEventArgs e)
        {
            modContextMenu.Items.Clear();

            if (modListView.SelectedItems.Count == 0 ||
                modListView.SelectedItems[0].Tag is not WorkshopItem item)
            {
                e.Cancel = true;
                return;
            }

            void Add(string text, Action action, bool enabled = true)
            {
                var entry = new ToolStripMenuItem(text) { ForeColor = Theme.Text, Enabled = enabled };
                entry.Click += (s, args) => action();
                modContextMenu.Items.Add(entry);
            }

            Add("Open in workshop browser", () => OpenInInternalBrowser(item.WorkshopUrl));
            Add("Open on Steam (external browser)", () => OpenExternally(item.WorkshopUrl));

            if (item.RequiredMods.Count > 0 || item.RequiredDlc.Count > 0)
            {
                modContextMenu.Items.Add(new ToolStripSeparator());

                foreach (var requirement in item.RequiredMods)
                {
                    var url = $"https://steamcommunity.com/sharedfiles/filedetails/?id={requirement.Id}";
                    Add($"Requires: {requirement.Name}", () => OpenInInternalBrowser(url));
                }

                foreach (var dlc in item.RequiredDlc)
                {
                    var url = $"https://store.steampowered.com/app/{dlc.Id}";
                    Add($"Requires DLC: {dlc.Name}", () => OpenInInternalBrowser(url));
                }
            }
            else if (item.RequirementsChecked)
            {
                modContextMenu.Items.Add(new ToolStripSeparator());
                Add("No requirements declared", () => { }, enabled: false);
            }
        }

        private static void OpenExternally(string url)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = url,
                    UseShellExecute = true
                });
            }
            catch
            {
                // No browser available - not worth interrupting the user
            }
        }

        /// <summary>True while Ctrl+A selects row after row; the detail pane follows once at the end.</summary>
        private bool selectingAll;

        /// <summary>
        /// Selects every row shown - with a filter typed, the filtered rows,
        /// which is what Remove and Check requirements then act on.
        /// </summary>
        private void SelectAllMods()
        {
            selectingAll = true;
            modListView.BeginUpdate();
            try
            {
                foreach (ListViewItem lvi in modListView.Items) lvi.Selected = true;
            }
            finally
            {
                modListView.EndUpdate();
                selectingAll = false;
            }
            ModListSelectionChanged(null, EventArgs.Empty);
        }

        private void ModListSelectionChanged(object sender, EventArgs e)
        {
            if (selectingAll) return;

            detailPanel.ShowItem(modListView.SelectedItems.Count > 0
                ? modListView.SelectedItems[0].Tag as WorkshopItem
                : null);
        }

        private void RemoveSelectedMods(object sender, EventArgs e)
        {
            foreach (ListViewItem lvi in modListView.SelectedItems.Cast<ListViewItem>().ToList())
            {
                if (lvi.Tag is WorkshopItem item)
                {
                    modItems.Remove(item);
                    listViewItems.Remove(item);
                }
                modListView.Items.Remove(lvi);
            }
        }

        private void ClearModList(object sender, EventArgs e)
        {
            modItems.Clear();
            listViewItems.Clear();
            modListView.Items.Clear();
        }

        /// <summary>
        /// Asks Steam for the current version of every mod in the list, then
        /// compares that against what is installed.
        ///
        /// RefreshInstalledStatus alone cannot find an update: it compares the
        /// info file with the timestamp the mod had when it was added to the
        /// list. A mod updated on the Workshop since then looks unchanged, and
        /// one loaded from the installed library compares the info file with
        /// itself. Only removing and re-adding the mod used to fetch the new
        /// timestamp (issue #3).
        /// </summary>
        private async Task CheckForModUpdatesAsync()
        {
            var ids = modItems
                .Select(m => m.ModId)
                .Where(id => !string.IsNullOrEmpty(id))
                .Distinct()
                .ToList();

            if (ids.Count == 0)
            {
                RefreshInstalledStatus();
                return;
            }

            SetControlsEnabled(false);
            try
            {
                UpdateStatus($"Asking Steam for the current version of {ids.Count} mods...");

                List<WorkshopItem> fresh = null;
                try
                {
                    fresh = await collectionService.GetDetailsAsync(
                        ids, CancellationToken.None, new Progress<string>(UpdateStatus));
                }
                catch (Exception ex)
                {
                    // Offline or Steam unavailable: still show what can be
                    // known locally, but say that it may be out of date.
                    logger.Warning($"Could not fetch the current mod details from Steam: {ex.Message}");
                }

                int refreshed = 0;
                if (fresh != null)
                {
                    var byId = new Dictionary<string, WorkshopItem>();
                    foreach (var item in fresh) byId[item.ModId] = item;

                    foreach (var item in modItems)
                    {
                        if (byId.TryGetValue(item.ModId, out var current) &&
                            item.ApplyWorkshopDetails(current))
                        {
                            refreshed++;
                        }
                    }
                }

                RefreshInstalledStatus();

                // The detail pane shows the description and dates, which may
                // just have changed for the selected mod.
                ModListSelectionChanged(null, EventArgs.Empty);

                int updates = modItems.Count(m => m.Status == WorkshopItemStatus.UpdateAvailable);
                var summary = updates == 0 ? "no updates available" : $"{updates} update(s) available";

                if (fresh == null)
                {
                    UpdateStatus($"Could not reach Steam - compared with the details from when the mods were added: {summary}");
                }
                else
                {
                    logger.Info($"Update check: {refreshed} of {ids.Count} mods refreshed from Steam, {summary}");
                    UpdateStatus($"Checked {ids.Count} mods against Steam: {summary}");
                }
            }
            finally
            {
                SetControlsEnabled(true);
            }
        }

        /// <summary>
        /// Marks mods as installed / update available based on the
        /// mod_&lt;id&gt;.info files in the target directory. Works with the
        /// timestamps the list already holds - CheckForModUpdatesAsync
        /// fetches fresh ones first.
        /// </summary>
        private void RefreshInstalledStatus()
        {
            // One scan of the install folders for the whole list; info files
            // can sit in mod folders and collection folders, not just beside.
            var index = new InstalledIndex();
            var layout = CurrentLayout;

            foreach (var item in modItems)
            {
                if (item.Status is WorkshopItemStatus.Downloading or WorkshopItemStatus.Downloaded) continue;

                var installed = InstallationService.FindInstalled(layout, targetDirBox.Text, item, index);
                if (installed != null && File.Exists(installed.InfoPath))
                {
                    var installedTime = InstallationService.GetInstalledTimeUpdated(installed.InfoPath);
                    item.Status = item.TimeUpdated > 0 && installedTime.HasValue && item.TimeUpdated > installedTime.Value
                        ? WorkshopItemStatus.UpdateAvailable
                        : WorkshopItemStatus.Installed;
                }
                else if (item.Banned)
                {
                    // Not installed and gone from the Workshop - there is no
                    // way to download it any more.
                    item.Status = WorkshopItemStatus.Removed;
                }
                else if (item.Status is WorkshopItemStatus.Installed
                    or WorkshopItemStatus.UpdateAvailable
                    or WorkshopItemStatus.Skipped
                    or WorkshopItemStatus.Removed)
                {
                    item.Status = WorkshopItemStatus.Pending;
                }

                UpdateListViewItem(item);
            }
        }

        private void UpdateListViewItem(WorkshopItem item)
        {
            if (InvokeRequired)
            {
                Invoke(new Action<WorkshopItem>(UpdateListViewItem), item);
                return;
            }

            if (!listViewItems.TryGetValue(item, out var lvi)) return;

            lvi.Text = item.Title;
            lvi.SubItems[1].Text = item.ModId;
            lvi.SubItems[2].Text = item.AppId;
            lvi.SubItems[3].Text = item.FileSizeText;
            lvi.SubItems[4].Text = item.TimeUpdatedText;
            lvi.SubItems[5].Text = item.StatusText;
            lvi.SubItems[6].Text = item.RequirementsText;

            ApplyRowAppearance(item, lvi);
        }

        private static void ApplyRowAppearance(WorkshopItem item, ListViewItem lvi)
        {
            // Theme colours throughout: the named System.Drawing colours are
            // light-theme values and lose their contrast on a dark surface.
            lvi.ForeColor = item.Status switch
            {
                // An installed copy of a removed item still works, but the
                // user should see that it can no longer be re-downloaded.
                WorkshopItemStatus.Installed => item.Banned ? Theme.Warning : Theme.Success,
                WorkshopItemStatus.UpdateAvailable => Theme.Warning,
                WorkshopItemStatus.Failed => Theme.Error,
                WorkshopItemStatus.Removed => Theme.Error,
                WorkshopItemStatus.Skipped => Theme.Muted,
                _ => item.Banned ? Theme.Error : Theme.Text
            };
        }

        #endregion

        #region SteamCMD setup

        private void BrowseTargetDir(object sender, EventArgs e)
        {
            using var dialog = new FolderBrowserDialog
            {
                Description = "Select target directory for mods"
            };

            if (dialog.ShowDialog() == DialogResult.OK)
            {
                targetDirBox.Text = dialog.SelectedPath;
                RefreshInstalledStatus();
            }
        }

        #endregion

        #region Installation

        private bool ValidateInputs()
        {
            if (!Settings.ValidateSteamCmdPath(settings.SteamCmdPath))
            {
                // Offer the fix instead of just naming the problem: most people
                // hitting this have never heard of SteamCMD.
                var answer = ThemedMessage.Show(
                    "SteamCMD is needed to download mods from Steam, and it is not set up yet.\n\n" +
                    "Open the settings now? It can download and configure SteamCMD for you.",
                    "SteamCMD missing", MessageBoxButtons.YesNo, MessageBoxIcon.Information);

                if (answer == DialogResult.Yes) OpenSettings(this, EventArgs.Empty);
                return false;
            }

            if (string.IsNullOrWhiteSpace(targetDirBox.Text))
            {
                ThemedMessage.Show(
                    mode == AppMode.Archive ? "Please select an archive folder." : "Please select an install folder.",
                    "Validation Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }

            // The two modes write different layouts. Catch the folder of the
            // one being used in the other before anything is written.
            if (mode == AppMode.Archive && IsGameFolder(targetDirBox.Text))
            {
                if (ThemedMessage.Show(
                        "This looks like a folder mods are installed into for a game.\n\n" +
                        "Archive mode names folders by title and adds images and info files - " +
                        "a game may not load mods laid out like that.\n\n" +
                        "Archive into this folder anyway?",
                        "Archive into a game folder?", MessageBoxButtons.YesNo, MessageBoxIcon.Warning)
                    != DialogResult.Yes) return false;
            }
            else if (mode == AppMode.Install && SamePath(targetDirBox.Text, settings.ArchiveDirectory))
            {
                if (ThemedMessage.Show(
                        "This is your archive folder.\n\n" +
                        "Install mode lays mods out for a game, not for an archive. " +
                        "Install into this folder anyway?",
                        "Install into the archive?", MessageBoxButtons.YesNo, MessageBoxIcon.Warning)
                    != DialogResult.Yes) return false;
            }

            if (modItems.Count == 0)
            {
                ThemedMessage.Show(
                    "The mod list is empty. Add a collection or mod first (via the Workshop Browser, " +
                    "a URL, or a SteamCMD script file).",
                    "Validation Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }

            return true;
        }

        private async void InstallMods(object sender, EventArgs e)
        {
            if (!ValidateInputs()) return;

            SetControlsEnabled(false);
            cancelButton.Enabled = true;
            progressBar.Value = 0;

            cancellationTokenSource = new CancellationTokenSource();

            // The run adds the games it finds to need the Steam account
            var accountGames = new HashSet<string>(settings.GamesNeedingAccount ?? new List<string>());

            try
            {
                var progress = new Progress<InstallationProgress>(UpdateProgress);
                var options = new InstallationOptions
                {
                    CleanupWorkshopFiles = cleanupCheckBox.Checked,
                    SkipInstalledMods = skipInstalledCheckBox.Checked,
                    BatchSize = settings.BatchSize,
                    MaxRetries = settings.MaxRetries,
                    SteamAccount = settings.SteamAccount ?? "",
                    SteamAccountUse = settings.SteamAccountUse ?? SteamAccount.UseForFailed,
                    GamesNeedingAccount = accountGames
                };

                // Requirements first, so missing mods can still join this run.
                // Mods added with a check have one already; this catches
                // those that came in without, or whose check was cancelled.
                var notChecked = modItems.Where(m => !m.RequirementsChecked && !m.Banned && m.Status != WorkshopItemStatus.Removed).ToList();
                if (notChecked.Count > 0)
                {
                    await CheckAndOfferAsync(notChecked, cancellationTokenSource.Token);
                    ModListSelectionChanged(null, EventArgs.Empty);
                }

                cancelNeedsConfirmation = true;
                var installationService = new InstallationService(
                    logger, settings.SteamCmdPath, targetDirBox.Text, CurrentLayout);

                var result = await installationService.InstallModsAsync(
                    modItems.ToList(), options, progress, cancellationTokenSource.Token,
                    UpdateListViewItem);

                ArchiveInstalledMods();

                var icon = result.Failed == 0 && result.GalleryModsIncomplete == 0
                    ? MessageBoxIcon.Information
                    : MessageBoxIcon.Warning;
                var message =
                    $"{(mode == AppMode.Archive ? "Archiving" : "Installation")} finished.\n\n" +
                    $"{(mode == AppMode.Archive ? "Archived" : "Installed")}: {result.Installed}\n" +
                    $"Skipped (already installed): {result.Skipped}\nFailed: {result.Failed}" +
                    (result.Failed > 0 ? "\n\nSee the Log tab for details." : "") +
                    // A download that fails may need a login; a mod that could
                    // not be put in place needs its files free and writable
                    (result.FailedRemoved > 0
                        ? $" {result.FailedRemoved} mod(s) are no longer on the Workshop." : "") +
                    (result.AccountSignInFailed
                        ? " SteamCMD could not sign in to your Steam account - sign in again under Settings > Downloading." : "") +
                    (result.Failed > result.FailedAfterDownload + result.FailedRemoved && !result.AccountSignInFailed
                        ? (result.AccountUsed
                            ? " Some mods failed with your Steam account as well - it may not own the game."
                            : string.IsNullOrEmpty(settings.SteamAccount)
                                ? " Mods that could not be downloaded may need a Steam account: see Settings > Downloading."
                                : " Mods that could not be downloaded may require a Steam login.")
                        : "") +
                    (result.FailedAfterDownload > 0
                        ? $" {result.FailedAfterDownload} mod(s) were downloaded but could not be put in place - " +
                          "is the game running, or a file of the mod open? The previous version stays as it was."
                        : "");
                var title = mode == AppMode.Archive ? "Archiving finished" : "Installation finished";

                if (result.GalleryModsIncomplete == 0)
                {
                    ThemedMessage.Show(message, title, MessageBoxButtons.OK, icon);
                }
                else if (ThemedMessage.Show(message + "\n\n" + GalleryIncompleteText(result) + "\n\nTry again now?",
                    title, MessageBoxButtons.YesNo, icon) == DialogResult.Yes)
                {
                    await RetryMissingGalleryAsync(cancellationTokenSource.Token);
                }
            }
            catch (OperationCanceledException)
            {
                logger.Warning("Installation was cancelled");

                // Stopped during the requirement check, before anything was
                // installed: nothing to report beyond the status line.
                if (cancelNeedsConfirmation)
                {
                    ThemedMessage.Show(
                        "Installation was cancelled by user.",
                        "Cancelled", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (Exception ex)
            {
                logger.Error($"Installation failed: {ex.Message}");
                ThemedMessage.Show(
                    $"Installation failed: {ex.Message}",
                    "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                // Kept after a cancelled run as well
                if (accountGames.Count > (settings.GamesNeedingAccount?.Count ?? 0))
                {
                    settings.GamesNeedingAccount = accountGames.ToList();
                    settings.Save();
                }

                cancelNeedsConfirmation = false;
                SetControlsEnabled(true);
                cancelButton.Enabled = false;
                progressBar.Value = 0;
                UpdateStatus("Ready");

                // A stopped run leaves no row "Downloading"; the refresh below
                // then shows what is on disk.
                InstallationService.ResetUnfinished(modItems);
                RefreshInstalledStatus();
            }
        }

        /// <summary>What the gallery lacks after a run, and how it gets completed.</summary>
        private static string GalleryIncompleteText(InstallationResult result)
        {
            var images = result.GalleryImagesMissing;
            var text = images > 0
                ? $"Gallery: {images} image{(images == 1 ? "" : "s")} of {result.GalleryModsIncomplete} mod(s) could not be saved"
                : $"Gallery: the Workshop page of {result.GalleryModsIncomplete} mod(s) could not be read";

            if (result.PagesUnreadable)
            {
                return text + " - the Workshop pages are in a layout this version cannot read, so Steam has " +
                       "probably changed them. This is noted in each mod's info file; a later version fetches " +
                       "what is missing.";
            }

            return text + (result.SteamRefused ? " - Steam is limiting requests for now. " : ". ") +
                   "This is noted in each mod's info file, and pressing \"Archive Mods\" again " +
                   "later fetches only what is missing.";
        }

        /// <summary>
        /// Fetches the gallery images still missing from the installed mods
        /// of the list - only those, without installing anything again.
        /// </summary>
        private async Task RetryMissingGalleryAsync(CancellationToken token)
        {
            var installed = modItems.Where(m => m.Status is WorkshopItemStatus.Installed
                or WorkshopItemStatus.Skipped or WorkshopItemStatus.UpdateAvailable).ToList();
            if (installed.Count == 0) return;

            UpdateStatus("Fetching the missing gallery images...");
            var service = new InstallationService(logger, settings.SteamCmdPath, targetDirBox.Text, CurrentLayout);
            var result = await service.CompleteInstalledAsync(installed, token);

            if (result.GalleryModsIncomplete == 0)
            {
                ThemedMessage.Show("All gallery images are saved now.", "Gallery complete",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else
            {
                ThemedMessage.Show("Still incomplete.\n\n" + GalleryIncompleteText(result), "Gallery incomplete",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        /// <summary>
        /// Writes everything that is now on disk into the library. Recording
        /// is not optional: once an item disappears from the Workshop its
        /// metadata cannot be fetched again, so whatever is not stored here at
        /// install time is lost for good.
        /// </summary>
        private void ArchiveInstalledMods()
        {
            var archived = 0;

            foreach (var mod in modItems)
            {
                if (mod.Status is not (WorkshopItemStatus.Installed
                    or WorkshopItemStatus.UpdateAvailable
                    or WorkshopItemStatus.Skipped))
                {
                    continue;
                }

                library.Record(mod, InstallationService.ResolveTargetDir(CurrentLayout, targetDirBox.Text, mod.AppId));
                archived++;
            }

            if (archived == 0) return;

            if (library.Save())
            {
                logger.Info($"Library now holds {library.Count} mods ({library.FilePath})");
            }
            else
            {
                logger.Warning("Could not write the mod library file");
            }
        }

        /// <summary>
        /// True while mods are being downloaded and installed. Only then does
        /// Cancel ask first: stopping leaves a run half done. A requirement
        /// check is stopped at once - nothing it leaves unchecked is lost.
        /// </summary>
        private bool cancelNeedsConfirmation;

        private void CancelInstallation(object sender, EventArgs e)
        {
            if (cancelNeedsConfirmation &&
                ThemedMessage.Show(
                    "Are you sure you want to cancel the running operation?",
                    "Confirm Cancellation",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }

            // The run may have ended while the question was open: then there
            // is nothing left to stop, and "Cancelling..." would stay on screen
            if (!cancelButton.Enabled) return;

            // The status first: Cancel() can run the whole wind-down at once,
            // "Ready" included, before it returns. Set afterwards, "Cancelling..."
            // stayed on screen after the run had ended (seen with RC4).
            UpdateStatus("Cancelling...");
            cancellationTokenSource?.Cancel();
        }

        private void UpdateProgress(InstallationProgress progress)
        {
            if (InvokeRequired)
            {
                Invoke(new Action<InstallationProgress>(UpdateProgress), progress);
                return;
            }

            progressBar.Value = Math.Min(100, progress.ProgressPercentage);
            UpdateStatus(progress.CurrentOperation);
        }

        /// <summary>True while an installation or a check holds the controls.</summary>
        private bool operationRunning;

        private void SetControlsEnabled(bool enabled)
        {
            if (InvokeRequired)
            {
                Invoke(new Action<bool>(SetControlsEnabled), enabled);
                return;
            }

            operationRunning = !enabled;
            targetDirBox.Enabled = enabled;
            installModeButton.Enabled = enabled;
            archiveModeButton.Enabled = enabled;
            urlBox.Enabled = enabled;
            browseTargetButton.Enabled = enabled;
            addUrlButton.Enabled = enabled;
            loadScriptButton.Enabled = enabled;
            removeSelectedButton.Enabled = enabled;
            clearListButton.Enabled = enabled;
            checkInstalledButton.Enabled = enabled;
            loadInstalledButton.Enabled = enabled;
            checkRequirementsButton.Enabled = enabled;
            settingsButton.Enabled = enabled;
            installButton.Enabled = enabled;
            cleanupCheckBox.Enabled = enabled;
            skipInstalledCheckBox.Enabled = enabled;
            addFromBrowserButton.Enabled = enabled && currentBrowserAction != BrowserAction.None;

            // Enabling restyles buttons generically; put the segments back
            StyleModeBar();
        }

        private void UpdateStatus(string message)
        {
            if (InvokeRequired)
            {
                Invoke(new Action<string>(UpdateStatus), message);
                return;
            }
            statusLabel.Text = message;
        }

        #endregion

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                cancellationTokenSource?.Dispose();
                components?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
