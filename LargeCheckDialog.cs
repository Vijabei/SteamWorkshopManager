using System;
using System.Drawing;
using System.Windows.Forms;

namespace WorkshopManager
{
    /// <summary>How a requirement check of many Workshop pages proceeds.</summary>
    public enum LargeCheckPace
    {
        /// <summary>Not now: the mods stay unchecked and are checked before installing.</summary>
        NotNow,

        /// <summary>One page after another; every refusal by Steam is waited out.</summary>
        AllAtOnce,

        /// <summary>15 pages, then a pause, to stay under Steam's limit.</summary>
        InSteps
    }

    /// <summary>
    /// Asked before a requirement check that needs more than 20 Workshop
    /// pages: Steam answers about 20 in a row and then refuses for a while,
    /// longer the more it is pushed.
    /// The answer can be remembered; Settings → Downloading changes it.
    /// </summary>
    public class LargeCheckDialog : Form
    {
        /// <summary>More pages than this ask first.</summary>
        public const int Threshold = 20;

        public LargeCheckPace Choice { get; private set; } = LargeCheckPace.NotNow;

        /// <summary>True if the choice should be kept for next time.</summary>
        public bool Remember => rememberBox.Checked;

        private readonly CheckBox rememberBox;

        /// <param name="pages">Workshop pages the check needs.</param>
        /// <param name="stepSize">Mods per step, from the settings.</param>
        /// <param name="pauseMinutes">Pause between steps, from the settings.</param>
        public LargeCheckDialog(int pages, int stepSize, int pauseMinutes)
        {
            // Written for 96 DPI and scaled on ResumeLayout, as in MainForm
            SuspendLayout();
            AutoScaleDimensions = Theme.LayoutBase;
            AutoScaleMode = AutoScaleMode.Dpi;

            Text = "Checking many mods";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(600, 330);

            var steps = (pages + stepSize - 1) / stepSize;
            var stepMinutes = (steps - 1) * pauseMinutes;

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                Padding = new Padding(14)
            };
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            layout.Controls.Add(new Label
            {
                UseMnemonic = false, // Steam titles may hold "&"
                Text = $"The requirements of {pages} mods have to be read from their Workshop pages. " +
                       "Steam answers about 20 pages in a row and then refuses further requests for a " +
                       "while - longer the more it is pushed.",
                AutoSize = true,
                MaximumSize = new Size(570, 0),
                Margin = new Padding(0, 0, 0, 12)
            }, 0, 0);

            layout.Controls.Add(new Label
            {
                UseMnemonic = false, // Steam titles may hold "&"
                Text = "All at once: one page after another. When Steam refuses, the app waits and " +
                       "continues - after the first 20 pages, about 20 more per quarter of an hour.\n\n" +
                       $"In steps of {stepSize}: a pause of {pauseMinutes} minute{(pauseMinutes == 1 ? "" : "s")} after every " +
                       $"{stepSize} mods, to stay under the limit - about {stepMinutes} minutes of pauses " +
                       $"for these {pages} mods.\n\n" +
                       "Not now: the mods stay unchecked and are checked before they are installed. " +
                       "Cancel stops a running check at any time.",
                AutoSize = true,
                MaximumSize = new Size(570, 0),
                Margin = new Padding(0)
            }, 0, 1);

            rememberBox = new CheckBox
            {
                UseMnemonic = false, // Steam titles may hold "&"
                Text = "Remember my choice (change it under Settings → Downloading)",
                AutoSize = true,
                Margin = new Padding(0, 10, 0, 0)
            };
            layout.Controls.Add(rememberBox, 0, 2);

            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                FlowDirection = FlowDirection.RightToLeft,
                Height = 46,
                Padding = new Padding(10)
            };

            Button Make(string text, LargeCheckPace pace)
            {
                var button = new Button { Text = text, AutoSize = true, MinimumSize = new Size(110, 26) };
                button.Click += (s, e) =>
                {
                    Choice = pace;
                    DialogResult = pace == LargeCheckPace.NotNow ? DialogResult.Cancel : DialogResult.OK;
                };
                return button;
            }

            var notNow = Make("Not now", LargeCheckPace.NotNow);
            var inSteps = Make($"In steps of {stepSize}", LargeCheckPace.InSteps);
            var allAtOnce = Make("All at once", LargeCheckPace.AllAtOnce);

            buttons.Controls.Add(notNow);
            buttons.Controls.Add(inSteps);
            buttons.Controls.Add(allAtOnce);

            Controls.Add(layout);
            Controls.Add(buttons);
            AcceptButton = inSteps;
            CancelButton = notNow;

            Theme.Apply(this);
            Theme.StylePrimary(inSteps);
            Theme.ApplyTitleBar(this);

            ResumeLayout(false);
            PerformLayout();
            Theme.FitToScreen(this);
        }

        /// <summary>The remembered choice from the settings, null for "ask".</summary>
        public static LargeCheckPace? Remembered(string setting) => setting switch
        {
            "AllAtOnce" => LargeCheckPace.AllAtOnce,
            "InSteps" => LargeCheckPace.InSteps,
            _ => null
        };

        /// <summary>The settings value for a choice to remember.</summary>
        public static string ToSetting(LargeCheckPace pace) => pace switch
        {
            LargeCheckPace.AllAtOnce => "AllAtOnce",
            LargeCheckPace.InSteps => "InSteps",
            _ => "Ask"
        };
    }
}
