using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WorkshopManager
{
    /// <summary>
    /// A small "i" in a circle beside a setting. Hovering shows the help as a
    /// tooltip; a click - or Enter or Space when it has the focus - opens it
    /// in a message, where it can be read at leisure. Drawn rather than made
    /// from a button, so it stays sharp at every scale and is not given the
    /// border and grey of ordinary buttons by the theme.
    /// </summary>
    public class HelpIcon : Control
    {
        private static readonly ToolTip tips = new()
        {
            AutoPopDelay = 30000,
            InitialDelay = 250,
            ReshowDelay = 100
        };

        private readonly string title;
        private readonly string text;
        private bool hovered;

        public HelpIcon(string title, string text)
        {
            this.title = title;
            this.text = text;

            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable, true);

            BackColor = Color.Transparent;
            Cursor = Cursors.Help;
            TabStop = true;
            Margin = new Padding(4, 0, 4, 0);
            AccessibleRole = AccessibleRole.PushButton;
            AccessibleName = $"Help: {title}";
            AccessibleDescription = text;

            // A little smaller than the text line (Vijabei, beta.15: a touch
            // too big) - a hint beside the setting, not a button of its own
            var side = (int)Math.Round(Theme.BaseFont.Height * 0.8);
            Size = new Size(side, side);

            // Windows does not wrap tooltips on its own
            tips.SetToolTip(this, SettingsHelp.Wrap(text, 70));
        }

        /// <summary>Help for a row: anchored to the right of its cell, centred in height.</summary>
        public static HelpIcon For(string topic)
        {
            var (title, text) = SettingsHelp.Get(topic);
            return new HelpIcon(title, text) { Anchor = AnchorStyles.Right };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;

            var color = hovered || Focused ? Theme.AccentHover : Theme.Accent;
            var stroke = Math.Max(1f, Height / 12f);
            var circle = new RectangleF(stroke / 2, stroke / 2, Width - stroke - 1, Height - stroke - 1);

            using (var pen = new Pen(color, stroke)) g.DrawEllipse(pen, circle);

            using var font = new Font("Segoe UI", Height * 0.55f, FontStyle.Bold, GraphicsUnit.Pixel);
            using var brush = new SolidBrush(color);
            using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("i", font, brush, circle, format);

            if (Focused && ShowFocusCues)
            {
                using var focusPen = new Pen(color) { DashStyle = DashStyle.Dot };
                g.DrawRectangle(focusPen, 0, 0, Width - 1, Height - 1);
            }
        }

        protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hovered = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            ShowHelp();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode is Keys.Enter or Keys.Space)
            {
                e.Handled = true;
                ShowHelp();
                return;
            }
            base.OnKeyDown(e);
        }

        protected override bool IsInputKey(Keys keyData) =>
            keyData is Keys.Enter or Keys.Space || base.IsInputKey(keyData);

        private void ShowHelp() =>
            ThemedMessage.Show(text, title, MessageBoxButtons.OK, MessageBoxIcon.Information);
    }
}
