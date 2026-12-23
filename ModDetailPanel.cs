using System;
using System.Diagnostics;
using System.Drawing;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using WorkshopManager.BBCode;

namespace WorkshopManager
{
    /// <summary>
    /// Shows everything known about the selected mod: preview image,
    /// metadata, declared requirements and the archived description.
    /// Reads only from the WorkshopItem plus the image cache, so it stays
    /// useful offline and for mods that vanished from the Workshop.
    /// </summary>
    public class ModDetailPanel : Panel
    {
        private readonly PictureBox preview;
        private readonly Label titleLabel;
        private readonly Label metaLabel;
        private readonly Label statusLabel;
        private readonly LinkLabel requirementsLabel;

        /// <summary>True while the requirements line is a caution rather than a list.</summary>
        private bool requirementsCaution;
        private readonly RichTextBox descriptionBox;
        private readonly Button openOnSteamButton;
        private readonly Label emptyHint;

        private WorkshopItem current;
        private CancellationTokenSource imageCts;

        /// <summary>
        /// Raised when the user clicks a requirement. The form decides where
        /// to show it - currently the built-in workshop browser.
        /// </summary>
        public event Action<string> OpenUrlRequested;

        public ModDetailPanel()
        {
            Padding = new Padding(12);
            BackColor = Theme.Surface;

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 7,
                BackColor = Color.Transparent
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 110));  // preview
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));   // title
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));   // meta
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));   // status
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));   // requirements
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));   // description
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));   // action

            preview = new PictureBox
            {
                Dock = DockStyle.Fill,
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Theme.SurfaceAlt,
                Margin = new Padding(0, 0, 0, 8)
            };

            titleLabel = new Label
            {
                UseMnemonic = false, // Steam titles may hold "&"
                Dock = DockStyle.Fill,
                Font = Theme.TitleFont,
                ForeColor = Theme.Text,
                Margin = new Padding(0)
            };

            metaLabel = new Label
            {
                UseMnemonic = false, // Steam titles may hold "&"
                Dock = DockStyle.Fill,
                Font = Theme.SmallFont,
                ForeColor = Theme.TextDim,
                Margin = new Padding(0)
            };

            statusLabel = new Label
            {
                UseMnemonic = false, // Steam titles may hold "&"
                Dock = DockStyle.Fill,
                Font = Theme.BoldFont,
                ForeColor = Theme.Accent,
                Margin = new Padding(0, 0, 0, 4)
            };

            // A LinkLabel so each required mod can be clicked straight through
            // to its workshop page.
            requirementsLabel = new LinkLabel
            {
                UseMnemonic = false, // Steam titles may hold "&"
                Dock = DockStyle.Fill,
                Font = Theme.SmallFont,
                ForeColor = Theme.TextDim,
                Margin = new Padding(0, 0, 0, 6),
                LinkBehavior = LinkBehavior.HoverUnderline
            };
            requirementsLabel.LinkClicked += (s, e) =>
            {
                if (e.Link?.LinkData is string url) OpenUrlRequested?.Invoke(url);
            };

            // Rich text rather than plain: workshop descriptions are written
            // in Steam's BBCode, and showing the raw [b] and [list] markup was
            // worse than showing nothing.
            descriptionBox = new RichTextBox
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                ScrollBars = RichTextBoxScrollBars.Vertical,
                BackColor = Theme.SurfaceAlt,
                ForeColor = Theme.Text,
                BorderStyle = BorderStyle.FixedSingle,
                Margin = new Padding(0, 0, 0, 8),
                DetectUrls = false   // the renderer produces the links itself
            };
            descriptionBox.LinkClicked += (s, e) =>
            {
                if (!string.IsNullOrWhiteSpace(e.LinkText)) OpenUrlRequested?.Invoke(e.LinkText);
            };

            openOnSteamButton = new Button
            {
                Text = "Open on Steam",
                Dock = DockStyle.Fill,
                Margin = new Padding(0),
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.SurfaceAlt,
                ForeColor = Theme.Accent,
                Cursor = Cursors.Hand
            };
            openOnSteamButton.FlatAppearance.BorderColor = Theme.Border;
            openOnSteamButton.FlatAppearance.MouseOverBackColor = Theme.SurfaceHover;
            openOnSteamButton.Click += OpenOnSteam;

            layout.Controls.Add(preview, 0, 0);
            layout.Controls.Add(titleLabel, 0, 1);
            layout.Controls.Add(metaLabel, 0, 2);
            layout.Controls.Add(statusLabel, 0, 3);
            layout.Controls.Add(requirementsLabel, 0, 4);
            layout.Controls.Add(descriptionBox, 0, 5);
            layout.Controls.Add(openOnSteamButton, 0, 6);

            emptyHint = new Label
            {
                UseMnemonic = false, // Steam titles may hold "&"
                Dock = DockStyle.Fill,
                Text = "Select a mod to see its preview, description and requirements.",
                ForeColor = Theme.TextDim,
                TextAlign = ContentAlignment.MiddleCenter
            };

            Controls.Add(layout);
            Controls.Add(emptyHint);
            emptyHint.BringToFront();

            RestyleFromTheme();
            ShowItem(null);
        }

        /// <summary>
        /// Re-reads every colour from the theme. Called after the user
        /// switches between light and dark; Theme.Apply deliberately skips
        /// this panel because it manages per-state colours itself.
        /// </summary>
        public void RestyleFromTheme()
        {
            BackColor = Theme.Surface;
            preview.BackColor = Theme.SurfaceAlt;
            Theme.ThemeScrollBars(descriptionBox);
            titleLabel.ForeColor = Theme.Text;
            metaLabel.ForeColor = Theme.TextDim;
            requirementsLabel.ForeColor = requirementsCaution ? Theme.Warning : Theme.TextDim;
            requirementsLabel.LinkColor = Theme.Accent;
            requirementsLabel.ActiveLinkColor = Theme.AccentHover;
            requirementsLabel.VisitedLinkColor = Theme.Accent;
            emptyHint.ForeColor = Theme.TextDim;

            descriptionBox.BackColor = Theme.SurfaceAlt;
            descriptionBox.ForeColor = Theme.Text;

            openOnSteamButton.BackColor = Theme.SurfaceAlt;
            openOnSteamButton.ForeColor = Theme.Accent;
            openOnSteamButton.FlatAppearance.BorderColor = Theme.Border;
            openOnSteamButton.FlatAppearance.MouseOverBackColor = Theme.SurfaceHover;

            // The status colour depends on the item, so let it redo itself
            if (current != null) ShowItem(current);
        }

        /// <summary>Displays a mod, or the placeholder when null.</summary>
        public void ShowItem(WorkshopItem item)
        {
            current = item;
            emptyHint.Visible = item == null;
            if (item == null) return;

            titleLabel.Text = item.Title;

            var meta = $"Mod {item.ModId}  ·  Game {item.AppId}";
            if (!string.IsNullOrEmpty(item.FileSizeText)) meta += $"  ·  {item.FileSizeText}";
            if (!string.IsNullOrEmpty(item.TimeUpdatedText)) meta += $"  ·  updated {item.TimeUpdatedText}";
            if (!string.IsNullOrEmpty(item.Tags)) meta += $"\n{item.Tags}";
            metaLabel.Text = meta;

            statusLabel.Text = item.StatusText;
            statusLabel.ForeColor = item.Status switch
            {
                WorkshopItemStatus.Installed => item.Banned ? Theme.Warning : Theme.Success,
                WorkshopItemStatus.UpdateAvailable => Theme.Warning,
                WorkshopItemStatus.Failed => Theme.Error,
                WorkshopItemStatus.Removed => Theme.Error,
                WorkshopItemStatus.Skipped => Theme.Muted,
                // Neutral: the accent is green now and would read as "done"
                _ => Theme.TextDim
            };

            ShowRequirements(item);

            ShowDescription(item);

            LoadPreview(item);
        }

        /// <summary>
        /// Writes the requirements and turns every entry into a link. The link
        /// ranges are computed while the text is assembled, which is why this
        /// cannot just return a string.
        /// </summary>
        private void ShowRequirements(WorkshopItem item)
        {
            requirementsLabel.Links.Clear();

            // "None" and "not yet" are where a missing requirement hides, so
            // they stand out; a list of requirements reads as usual.
            requirementsCaution = !item.RequirementsChecked ||
                                  (item.RequiredMods.Count == 0 && item.RequiredDlc.Count == 0);
            requirementsLabel.ForeColor = requirementsCaution ? Theme.Warning : Theme.TextDim;

            if (!item.RequirementsChecked)
            {
                requirementsLabel.Text = "Requirements: not checked yet. They are checked before installing, " +
                                         "or now with \"Check requirements\".";
                return;
            }

            if (item.RequiredMods.Count == 0 && item.RequiredDlc.Count == 0)
            {
                // Only the linked "Required items" can be found - say so, or
                // "none" reads as "needs nothing".
                requirementsLabel.Text = "Requirements: none linked on the Workshop page. " +
                                         "Some authors name them only in the description below.";
                return;
            }

            var text = "";
            var links = new List<(int Start, int Length, string Url)>();

            void AppendGroup(string caption, List<ModRequirement> entries, Func<ModRequirement, string> toUrl)
            {
                if (entries.Count == 0) return;
                if (text.Length > 0) text += Environment.NewLine;

                text += caption;
                for (int i = 0; i < entries.Count; i++)
                {
                    if (i > 0) text += ", ";
                    var name = string.IsNullOrEmpty(entries[i].Name) ? entries[i].Id : entries[i].Name;
                    links.Add((text.Length, name.Length, toUrl(entries[i])));
                    text += name;
                }
            }

            AppendGroup("Requires: ", item.RequiredMods,
                r => $"https://steamcommunity.com/sharedfiles/filedetails/?id={r.Id}");
            AppendGroup("Requires DLC: ", item.RequiredDlc,
                r => $"https://store.steampowered.com/app/{r.Id}");

            requirementsLabel.Text = text;
            foreach (var link in links)
            {
                requirementsLabel.Links.Add(link.Start, link.Length, link.Url);
            }
        }

        /// <summary>
        /// Renders the description. A broken renderer must never cost the user
        /// the text itself, so anything unexpected falls back to plain output.
        /// </summary>
        private void ShowDescription(WorkshopItem item)
        {
            if (string.IsNullOrWhiteSpace(item.Description))
            {
                descriptionBox.Clear();
                descriptionBox.Text = "(no description archived - it is stored when the mod is installed)";
                descriptionBox.ForeColor = Theme.TextDim;
                return;
            }

            descriptionBox.ForeColor = Theme.Text;

            try
            {
                descriptionBox.Rtf = BBCodeRenderer.ToRtf(
                    item.Description, Theme.Text, Theme.Accent, Theme.TextDim);
            }
            catch
            {
                descriptionBox.Clear();
                descriptionBox.Text = BBCodeRenderer.ToPlainText(item.Description);
            }

            // Assigning Rtf makes the control fall back to the document's own
            // white page, so the theme colours have to be restored afterwards.
            descriptionBox.BackColor = Theme.SurfaceAlt;
            descriptionBox.ForeColor = Theme.Text;

            // The document carries fixed point sizes; the zoom applies the
            // chosen text size. New content resets the zoom inside the control
            // without the property noticing, hence the detour through 1.
            descriptionBox.ZoomFactor = 1f;
            descriptionBox.ZoomFactor = Theme.TextScale;

            descriptionBox.Select(0, 0);
            descriptionBox.ScrollToCaret();
        }

        private async void LoadPreview(WorkshopItem item)
        {
            preview.Image = null;

            // Abandon a pending download when the selection moved on, so a
            // slow response cannot overwrite a newer selection's image.
            imageCts?.Cancel();
            imageCts = new CancellationTokenSource();
            var token = imageCts.Token;

            if (string.IsNullOrEmpty(item.PreviewUrl)) return;

            try
            {
                var image = await ImageCache.GetAsync(item.ModId, item.PreviewUrl, token);
                if (!token.IsCancellationRequested && current == item)
                {
                    preview.Image = image;
                }
            }
            catch (OperationCanceledException)
            {
                // Selection changed - nothing to do
            }
        }

        private void OpenOnSteam(object sender, EventArgs e)
        {
            if (current == null) return;

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = $"https://steamcommunity.com/sharedfiles/filedetails/?id={current.ModId}",
                    UseShellExecute = true
                });
            }
            catch
            {
                // No browser available - not worth interrupting the user
            }
        }
    }
}
