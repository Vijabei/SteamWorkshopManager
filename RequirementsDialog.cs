using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace WorkshopManager
{
    /// <summary>
    /// Lists the mods that need other mods missing from the list - each mod
    /// on the left, what it requires on the right - and asks which of the
    /// missing ones to add. Built like the linked collections dialog.
    ///
    /// A mod required by several others appears beside each of them, and
    /// its boxes move together. Required DLC is shown but cannot be added:
    /// it has to be owned on Steam.
    /// </summary>
    public class RequirementsDialog : Form
    {
        /// <summary>
        /// What the check can and cannot find. Shown here and wherever
        /// requirements are reported, so nobody takes "none declared" for
        /// "needs nothing".
        /// </summary>
        public const string ScopeNote =
            "Only requirements the author linked under \"Required items\" on the Workshop page " +
            "can be found. Many authors name them only in the description. To add one of those, " +
            "open the mod in the Workshop browser (right-click it in the list), follow the link " +
            "in its description and press \"Add this collection / mod to list\".";

        private readonly Dictionary<string, List<CheckBox>> boxesById = new();
        private bool syncing;

        /// <summary>Workshop ids of the required mods the user kept checked.</summary>
        public IReadOnlyCollection<string> SelectedIds =>
            boxesById.Where(p => p.Value.Count > 0 && p.Value[0].Checked).Select(p => p.Key).ToList();

        /// <param name="needs">Each mod with the requirements it lacks, mods and DLC.</param>
        public RequirementsDialog(
            IReadOnlyList<(WorkshopItem Mod, List<ModRequirement> Mods, List<ModRequirement> Dlc)> needs)
        {
            // Written for 96 DPI and scaled on ResumeLayout, as in MainForm
            SuspendLayout();
            AutoScaleDimensions = Theme.LayoutBase;
            AutoScaleMode = AutoScaleMode.Dpi;

            Text = "Missing requirements";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(680, 480);

            var missingMods = needs.SelectMany(n => n.Mods).Select(r => r.Id).Distinct().Count();
            var missingDlc = needs.SelectMany(n => n.Dlc).Select(r => r.Id).Distinct().Count();

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                Padding = new Padding(14)
            };
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var intro = new Label
            {
                UseMnemonic = false, // Steam titles may hold "&"
                Text = $"{Count(needs.Count, "mod")} in your list require" + (needs.Count == 1 ? "s" : "") +
                       " something that is not in it" +
                       (missingMods > 0 ? $": {Count(missingMods, "mod")}" : "") +
                       (missingDlc > 0 ? (missingMods > 0 ? " and " : ": ") + Count(missingDlc, "DLC", "") : "") +
                       ". Without them the mods may not work in the game." +
                       (missingMods > 0 ? " Which of the missing mods should be added?" : ""),
                AutoSize = true,
                MaximumSize = new Size(650, 0),
                Margin = new Padding(0, 0, 0, 10)
            };
            layout.Controls.Add(intro, 0, 0);

            var table = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                AutoScroll = true,
                Margin = new Padding(0),
                GrowStyle = TableLayoutPanelGrowStyle.AddRows
            };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));

            foreach (var (mod, mods, dlc) in needs)
            {
                var row = table.RowCount++;
                table.RowStyles.Add(new RowStyle(SizeType.AutoSize));

                table.Controls.Add(new Label
                {
                    UseMnemonic = false, // Steam titles may hold "&"
                    Text = string.IsNullOrWhiteSpace(mod.Title) ? $"Mod {mod.ModId}" : mod.Title,
                    AutoSize = true,
                    MaximumSize = new Size(280, 0),
                    Margin = new Padding(3, 6, 3, 6)
                }, 0, row);

                table.Controls.Add(new Label
                {
                    UseMnemonic = false, // Steam titles may hold "&"
                    Text = "requires",
                    AutoSize = true,
                    Font = Theme.SmallFont,
                    ForeColor = Theme.TextDim,
                    Margin = new Padding(3, 7, 3, 6)
                }, 1, row);

                var right = new FlowLayoutPanel
                {
                    FlowDirection = FlowDirection.TopDown,
                    WrapContents = false,
                    AutoSize = true,
                    Margin = new Padding(0, 2, 0, 6)
                };

                foreach (var requirement in mods)
                {
                    var box = new CheckBox
                    {
                        UseMnemonic = false, // Steam titles may hold "&"
                        Text = Describe(requirement),
                        Checked = true,
                        AutoSize = true,
                        Margin = new Padding(3, 1, 3, 1)
                    };

                    if (!boxesById.TryGetValue(requirement.Id, out var boxes))
                    {
                        boxes = new List<CheckBox>();
                        boxesById[requirement.Id] = boxes;
                    }
                    boxes.Add(box);

                    var id = requirement.Id;
                    box.CheckedChanged += (s, e) => Sync(id, box.Checked);
                    right.Controls.Add(box);
                }

                foreach (var requirement in dlc)
                {
                    right.Controls.Add(new Label
                    {
                        UseMnemonic = false, // Steam titles may hold "&"
                        Text = $"DLC: {Describe(requirement)} - must be owned on Steam",
                        AutoSize = true,
                        Margin = new Padding(21, 3, 3, 3)
                    });
                }

                table.Controls.Add(right, 2, row);
            }

            // A last row that takes the slack, so the rows stay at the top
            table.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            table.RowCount++;

            layout.Controls.Add(table, 0, 1);

            var note = new Label
            {
                UseMnemonic = false, // Steam titles may hold "&"
                Text = ScopeNote,
                Font = Theme.SmallFont,
                AutoSize = true,
                MaximumSize = new Size(650, 0),
                Margin = new Padding(0, 10, 0, 0)
            };
            layout.Controls.Add(note, 0, 2);

            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                FlowDirection = FlowDirection.RightToLeft,
                Height = 46,
                Padding = new Padding(10)
            };

            var cancel = new Button { Text = missingMods > 0 ? "Don't add" : "Close", AutoSize = true, MinimumSize = new Size(100, 26), DialogResult = DialogResult.Cancel };
            buttons.Controls.Add(cancel);

            Button ok = null;
            if (missingMods > 0)
            {
                ok = new Button { Text = "Add checked", AutoSize = true, MinimumSize = new Size(100, 26), DialogResult = DialogResult.OK };
                var none = new Button { Text = "None", Size = new Size(80, 26) };
                var all = new Button { Text = "All", Size = new Size(80, 26) };
                none.Click += (s, e) => SetAll(false);
                all.Click += (s, e) => SetAll(true);

                buttons.Controls.Add(ok);
                buttons.Controls.Add(none);
                buttons.Controls.Add(all);
            }

            Controls.Add(layout);
            Controls.Add(buttons);
            AcceptButton = (IButtonControl)ok ?? cancel;
            CancelButton = cancel;

            Theme.Apply(this);
            if (ok != null) Theme.StylePrimary(ok);
            Theme.ApplyTitleBar(this);

            ResumeLayout(false);
            PerformLayout();
            Theme.FitToScreen(this);
        }

        /// <summary>
        /// The requirements of the given mods that are not in the list, per
        /// mod. Empty if nothing is missing. A mod that only needs DLC is
        /// listed only with includeDlcOnly: DLC is mostly owned already, and
        /// a dialog after every such mod would teach people to click it away.
        /// </summary>
        public static List<(WorkshopItem Mod, List<ModRequirement> Mods, List<ModRequirement> Dlc)> MissingFor(
            IEnumerable<WorkshopItem> mods, ICollection<string> idsInList, bool includeDlcOnly)
        {
            var result = new List<(WorkshopItem, List<ModRequirement>, List<ModRequirement>)>();

            foreach (var mod in mods)
            {
                if (!mod.RequirementsChecked) continue;

                var missing = mod.RequiredMods.Where(r => !idsInList.Contains(r.Id)).ToList();
                var dlc = mod.RequiredDlc.ToList();
                if (missing.Count > 0 || (includeDlcOnly && dlc.Count > 0)) result.Add((mod, missing, dlc));
            }

            return result;
        }

        private void Sync(string id, bool value)
        {
            if (syncing) return;
            syncing = true;
            foreach (var box in boxesById[id]) box.Checked = value;
            syncing = false;
        }

        private void SetAll(bool value)
        {
            foreach (var boxes in boxesById.Values)
            {
                foreach (var box in boxes) box.Checked = value;
            }
        }

        private static string Describe(ModRequirement requirement) =>
            string.IsNullOrWhiteSpace(requirement.Name) ? requirement.Id : requirement.Name;

        private static string Count(int n, string noun, string plural = "s") =>
            n == 1 ? $"1 {noun}" : $"{n} {noun}{plural}";
    }
}
