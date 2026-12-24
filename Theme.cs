using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WorkshopManager
{
    public enum ThemeMode
    {
        Dark,
        Light
    }

    /// <summary>
    /// Central palette and control styling, kept in one place so the look can
    /// be changed without touching the forms. Both palettes mirror the themes
    /// of the softknight.de website and are chosen in the app - the system's
    /// own dark mode setting is deliberately not consulted, so the app looks
    /// the same everywhere.
    ///
    /// No colour here comes from SystemColors: those are fixed to the light
    /// theme and would lose all contrast on a dark surface.
    /// </summary>
    public static class Theme
    {
        public static ThemeMode Mode { get; private set; } = ThemeMode.Dark;

        /// <summary>
        /// True in archive mode. The accent turns from the SoftKnight green to
        /// blue there, so the whole window says which mode it is in - the
        /// selected tab, the main button, list selection and the mode bar.
        /// </summary>
        public static bool ArchiveAccent { get; private set; }

        // Surfaces
        public static Color Background { get; private set; }
        public static Color Surface { get; private set; }
        public static Color SurfaceAlt { get; private set; }
        public static Color SurfaceHover { get; private set; }
        public static Color Border { get; private set; }

        // Text
        public static Color Text { get; private set; }
        public static Color TextDim { get; private set; }
        public static Color TextOnAccent { get; private set; }

        // Accent and states - the SoftKnight green in both modes
        public static Color Accent { get; private set; }
        public static Color AccentHover { get; private set; }
        public static Color Success { get; private set; }
        public static Color Warning { get; private set; }
        public static Color Error { get; private set; }
        public static Color Muted { get; private set; }

        // Set by SetTextScale before any window is built
        public static Font BaseFont { get; private set; }
        public static Font BoldFont { get; private set; }
        public static Font TitleFont { get; private set; }
        public static Font SmallFont { get; private set; }

        /// <summary>
        /// The text sizes offered in the settings, in percent of the normal
        /// size, with their names.
        /// </summary>
        public static readonly (int Percent, string Name)[] TextSizes =
        {
            (90, "Small"), (100, "Normal"), (115, "Large"), (130, "Larger"), (150, "Largest")
        };

        /// <summary>The chosen text size as a factor, 1 for normal.</summary>
        public static float TextScale { get; private set; } = 1f;

        /// <summary>
        /// Sets the text size for every window built from now on. The whole
        /// layout grows with it - rows, columns, margins - since windows are
        /// laid out against <see cref="LayoutBase"/>. Windows that already
        /// exist keep their size; the main window is rebuilt by a restart.
        /// </summary>
        public static void SetTextScale(int percent)
        {
            var known = Array.Exists(TextSizes, t => t.Percent == percent);
            TextScale = (known ? percent : 100) / 100f;

            BaseFont = new Font("Segoe UI", 9.75F * TextScale);
            BoldFont = new Font("Segoe UI", 9.75F * TextScale, FontStyle.Bold);
            TitleFont = new Font("Segoe UI Semibold", 13F * TextScale);
            SmallFont = new Font("Segoe UI", 9F * TextScale);
        }

        /// <summary>
        /// The AutoScaleDimensions every window is built against. Its sizes
        /// are written for 96 DPI at normal text size; claiming a smaller base
        /// than 96 makes WinForms scale them by DPI and text size in one go.
        /// </summary>
        public static SizeF LayoutBase => new(96F / TextScale, 96F / TextScale);

        /// <summary>
        /// Keeps a window on its screen. Large text on a small screen can make
        /// the scaled layout bigger than the screen itself.
        /// </summary>
        public static void FitToScreen(Form form)
        {
            var area = Screen.FromControl(form).WorkingArea;

            form.MinimumSize = new Size(
                Math.Min(form.MinimumSize.Width, area.Width),
                Math.Min(form.MinimumSize.Height, area.Height));

            form.Size = new Size(
                Math.Min(form.Width, area.Width),
                Math.Min(form.Height, area.Height));
        }

        /// <summary>
        /// Controls whose owner-draw handlers are already attached. Applying a
        /// theme twice must not subscribe the handlers twice.
        /// </summary>
        private static readonly HashSet<Control> hooked = new();

        // A primary button has to be remembered: Apply() re-styles the whole
        // control tree, and the EnabledChanged handler below repaints buttons
        // from the palette. Without this the accent colour is lost the first
        // time the button is disabled and re-enabled.
        private static readonly HashSet<Button> primaryButtons = new();

        static Theme()
        {
            SetTextScale(100);
            SetMode(ThemeMode.Dark);
        }

        /// <summary>Switches the accent between install (green) and archive (blue).</summary>
        public static void SetArchiveAccent(bool archive)
        {
            ArchiveAccent = archive;
            SetMode(Mode);
        }

        public static void SetMode(ThemeMode mode)
        {
            Mode = mode;

            if (mode == ThemeMode.Dark)
            {
                // Neutral dark greys so the brand green stays the only strong colour
                Background = Color.FromArgb(24, 24, 27);      // #18181B
                Surface = Color.FromArgb(35, 35, 39);         // #232327
                SurfaceAlt = Color.FromArgb(30, 30, 34);      // #1E1E22
                SurfaceHover = Color.FromArgb(46, 46, 52);    // #2E2E34
                Border = Color.FromArgb(63, 63, 70);          // #3F3F46

                Text = Color.FromArgb(228, 228, 231);         // #E4E4E7
                TextDim = Color.FromArgb(161, 161, 170);      // #A1A1AA
                TextOnAccent = Color.FromArgb(16, 32, 18);

                Accent = Color.FromArgb(92, 191, 96);         // #5CBF60
                AccentHover = Color.FromArgb(111, 204, 115);  // #6FCC73
                Success = Color.FromArgb(52, 211, 153);       // #34D399
                Warning = Color.FromArgb(232, 197, 107);      // #E8C56B
                Error = Color.FromArgb(248, 113, 113);        // #F87171
                Muted = Color.FromArgb(140, 140, 150);
            }
            else
            {
                Background = Color.FromArgb(241, 241, 243);   // #F1F1F3
                Surface = Color.FromArgb(250, 250, 251);      // #FAFAFB
                SurfaceAlt = Color.FromArgb(255, 255, 255);   // #FFFFFF
                SurfaceHover = Color.FromArgb(224, 238, 225); // #E0EEE1
                Border = Color.FromArgb(206, 206, 212);       // #CECED4

                Text = Color.FromArgb(31, 32, 35);            // #1F2023
                TextDim = Color.FromArgb(90, 95, 102);        // #5A5F66
                TextOnAccent = Color.White;

                Accent = Color.FromArgb(76, 175, 80);         // #4CAF50
                AccentHover = Color.FromArgb(69, 160, 73);    // #45A049
                Success = Color.FromArgb(30, 126, 66);        // #1E7E42
                Warning = Color.FromArgb(140, 105, 10);       // #8C690A
                Error = Color.FromArgb(190, 40, 40);          // #BE2828
                Muted = Color.FromArgb(122, 128, 136);
            }

            if (ArchiveAccent)
            {
                if (mode == ThemeMode.Dark)
                {
                    Accent = Color.FromArgb(96, 165, 250);        // #60A5FA
                    AccentHover = Color.FromArgb(125, 183, 252);  // #7DB7FC
                    TextOnAccent = Color.FromArgb(12, 24, 42);
                }
                else
                {
                    Accent = Color.FromArgb(37, 99, 235);         // #2563EB
                    AccentHover = Color.FromArgb(29, 78, 216);    // #1D4ED8
                    TextOnAccent = Color.White;
                }
            }
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ShowScrollBar(IntPtr hwnd, int bar, bool show);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr hwnd, string appName, string idList);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

        // SWP_NOSIZE | SWP_NOMOVE | SWP_NOZORDER | SWP_FRAMECHANGED
        private const uint RedrawFrameOnly = 0x0001 | 0x0002 | 0x0004 | 0x0020;

        private static readonly HashSet<Control> scrollThemed = new();

        /// <summary>
        /// Gives a control's scroll bars the colours of the mode. Windows draws
        /// them itself, in light grey, even on a dark list; from Windows 10
        /// 1809 on its dark variant can be asked for. Older systems ignore
        /// it and keep the light ones. Applied again when the handle is
        /// recreated, and on every theme switch through Apply.
        /// </summary>
        public static void ThemeScrollBars(Control control)
        {
            void Set()
            {
                try
                {
                    // null restores the system's own look in light mode
                    SetWindowTheme(control.Handle, Mode == ThemeMode.Dark ? "DarkMode_Explorer" : null, null);

                    // A rich text box draws its scroll bars into its frame and
                    // keeps the old ones until the frame is redrawn (tested on
                    // Windows 11: without this its bar stayed light)
                    SetWindowPos(control.Handle, IntPtr.Zero, 0, 0, 0, 0, RedrawFrameOnly);
                }
                catch
                {
                    // Cosmetic only
                }
            }

            if (control.IsHandleCreated) Set();
            if (scrollThemed.Add(control)) control.HandleCreated += (s, e) => Set();
        }

        private const int DwmwaUseImmersiveDarkMode = 20;
        private const int SbHorz = 0;

        /// <summary>
        /// The app's icon, with all its sizes, for the title bar of every
        /// window - the main window and each dialog. Null if the resource is
        /// missing, which leaves Windows' default icon.
        /// </summary>
        public static Icon AppIcon { get; } = LoadAppIcon();

        private static Icon LoadAppIcon()
        {
            try
            {
                using var stream = typeof(Theme).Assembly.GetManifestResourceStream("WorkshopManager.app.ico");
                return stream == null ? null : new Icon(stream);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Matches the window chrome to the current mode. Supported from
        /// Windows 10 1809 on; silently ignored elsewhere, which only leaves
        /// the title bar in the system's own colour.
        /// </summary>
        public static void ApplyTitleBar(Form form)
        {
            try
            {
                int dark = Mode == ThemeMode.Dark ? 1 : 0;
                DwmSetWindowAttribute(form.Handle, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int));
            }
            catch
            {
                // Cosmetic only - never let this break startup
            }
        }

        /// <summary>
        /// Styles a control and everything below it. Safe to call again after
        /// a mode change: everything it sets is overwritten, and the owner-draw
        /// handlers are only attached once.
        /// </summary>
        public static void Apply(Control control)
        {
            switch (control)
            {
                // Styles itself, including per-state label colours that the
                // generic rules below would flatten.
                case ModDetailPanel:
                    return;

                case Form form:
                    form.BackColor = Background;
                    form.ForeColor = Text;
                    form.Font = BaseFont;
                    if (AppIcon != null) form.Icon = AppIcon;
                    break;

                case Button button:
                    StyleButton(button);
                    return; // no children worth styling

                case TextBox textBox:
                    textBox.BackColor = SurfaceAlt;
                    textBox.ForeColor = Text;
                    textBox.BorderStyle = BorderStyle.FixedSingle;
                    if (textBox is HintTextBox hint) hint.HintColor = TextDim;
                    if (textBox.Multiline) ThemeScrollBars(textBox);
                    break;

                // Deliberately left at the system FlatStyle: a flat check box
                // renders its tick in the fore colour and becomes invisible
                // on a dark surface.
                case CheckBox checkBox:
                    checkBox.ForeColor = Text;
                    checkBox.BackColor = Color.Transparent;
                    break;

                case Label label:
                    label.ForeColor = label.Font.Bold ? Text : TextDim;
                    label.BackColor = Color.Transparent;
                    break;

                // No border: WinForms draws FixedSingle in a system colour,
                // which shows up as a light frame on the dark surface.
                case ListView listView:
                    listView.BackColor = SurfaceAlt;
                    listView.ForeColor = Text;
                    listView.BorderStyle = BorderStyle.None;
                    ThemeScrollBars(listView);
                    break;

                case ComboBox combo:
                    combo.FlatStyle = FlatStyle.Flat;
                    combo.BackColor = SurfaceAlt;
                    combo.ForeColor = Text;
                    StyleComboItems(combo);
                    break;

                case NumericUpDown numeric:
                    numeric.BackColor = SurfaceAlt;
                    numeric.ForeColor = Text;
                    numeric.BorderStyle = BorderStyle.FixedSingle;
                    break;

                case ProgressBar progressBar:
                    progressBar.BackColor = SurfaceAlt;
                    progressBar.ForeColor = Accent;
                    break;

                case TabControl tabControl:
                    StyleTabControl(tabControl);
                    break;

                case TabPage tabPage:
                    tabPage.BackColor = Background;
                    tabPage.ForeColor = Text;
                    break;

                // Must come before Panel: the halves keep the colours the
                // SplitContainer case gives them, but still get styled inside.
                case SplitterPanel:
                    break;

                // Covers TableLayoutPanel and FlowLayoutPanel as well, both
                // derive from Panel.
                case Panel panel:
                    panel.BackColor = Color.Transparent;
                    break;

                case SplitContainer split:
                    split.BackColor = Border;
                    split.Panel1.BackColor = Background;
                    split.Panel2.BackColor = Surface;
                    break;
            }

            foreach (Control child in control.Controls)
            {
                Apply(child);
            }
        }

        /// <summary>
        /// Draws the entries of a drop-down list from the palette. Otherwise
        /// the chosen entry sits in the system's bright highlight colour,
        /// which glares in the dark window.
        /// </summary>
        private static void StyleComboItems(ComboBox combo)
        {
            combo.DrawMode = DrawMode.OwnerDrawFixed;
            combo.ItemHeight = combo.Font.Height + 4;

            if (!hooked.Add(combo)) return;

            combo.DrawItem += (s, e) =>
            {
                if (e.Index < 0) return;

                var box = (ComboBox)s;
                bool inList = (e.State & DrawItemState.ComboBoxEdit) == 0;
                bool highlighted = inList && (e.State & DrawItemState.Selected) != 0;

                using (var background = new SolidBrush(highlighted ? SurfaceHover : SurfaceAlt))
                {
                    e.Graphics.FillRectangle(background, e.Bounds);
                }

                if (highlighted)
                {
                    using var marker = new SolidBrush(Accent);
                    e.Graphics.FillRectangle(marker, e.Bounds.Left, e.Bounds.Top, 3, e.Bounds.Height);
                }

                var bounds = Rectangle.Inflate(e.Bounds, -4, 0);
                bounds.X += 2;
                TextRenderer.DrawText(e.Graphics, box.GetItemText(box.Items[e.Index]), box.Font, bounds,
                    box.Enabled ? Text : Muted,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            };
        }

        /// <summary>Flat accent button used for the main action.</summary>
        public static void StylePrimary(Button button)
        {
            primaryButtons.Add(button);

            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 0;
            button.Font = BoldFont;
            button.Cursor = Cursors.Hand;
            button.FlatAppearance.MouseOverBackColor = AccentHover;
            button.FlatAppearance.MouseDownBackColor = AccentHover;

            ApplyButtonState(button);
            HookButtonState(button);
        }

        private static void StyleButton(Button button)
        {
            // Apply() reaches every button, the primary one included. Painting
            // it like an ordinary button would turn the call to action grey.
            if (primaryButtons.Contains(button))
            {
                StylePrimary(button);
                return;
            }

            button.FlatStyle = FlatStyle.Flat;
            button.Font = BaseFont;
            button.Cursor = Cursors.Hand;
            button.FlatAppearance.BorderColor = Border;
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.MouseOverBackColor = SurfaceHover;
            button.FlatAppearance.MouseDownBackColor = SurfaceAlt;

            ApplyButtonState(button);
            HookButtonState(button);
        }

        /// <summary>
        /// A disabled flat button is drawn in a washed out system grey that
        /// all but disappears on a dark surface, so the states are painted
        /// from the palette instead.
        ///
        /// Colours alone do not reach the text: Windows draws the label of a
        /// disabled button in its own fixed grey whatever ForeColor says -
        /// "Cancel" was barely visible on the dark surface. So the label of a
        /// disabled button is painted over once more, in the palette's colour.
        /// </summary>
        private static void HookButtonState(Button button)
        {
            if (hooked.Add(button))
            {
                button.EnabledChanged += (s, e) => ApplyButtonState((Button)s);
                button.Paint += (s, e) =>
                {
                    var b = (Button)s;
                    if (b.Enabled) return;

                    var inner = Rectangle.Inflate(b.ClientRectangle, -2, -2);
                    using (var fill = new SolidBrush(b.BackColor))
                    {
                        e.Graphics.FillRectangle(fill, inner);
                    }

                    TextRenderer.DrawText(e.Graphics, b.Text, b.Font, inner, Muted, b.BackColor,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                        TextFormatFlags.EndEllipsis);
                };
            }
        }

        private static void ApplyButtonState(Button button)
        {
            var primary = primaryButtons.Contains(button);

            button.BackColor = button.Enabled ? (primary ? Accent : Surface) : Background;
            button.ForeColor = button.Enabled ? (primary ? TextOnAccent : Text) : Muted;
        }

        /// <summary>
        /// Colours a context menu. Menus render in system colours otherwise,
        /// which means a bright popup over the dark window.
        /// </summary>
        public static void StyleMenu(ToolStripDropDown menu)
        {
            menu.BackColor = Surface;
            menu.ForeColor = Text;
            menu.Renderer = new ToolStripProfessionalRenderer(new MenuColours());
        }

        private sealed class MenuColours : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground => Surface;
            public override Color MenuItemSelected => SurfaceHover;
            public override Color MenuItemSelectedGradientBegin => SurfaceHover;
            public override Color MenuItemSelectedGradientEnd => SurfaceHover;
            public override Color MenuItemBorder => Accent;
            public override Color MenuBorder => Border;
            public override Color ImageMarginGradientBegin => Surface;
            public override Color ImageMarginGradientMiddle => Surface;
            public override Color ImageMarginGradientEnd => Surface;
            public override Color SeparatorDark => Border;
            public override Color SeparatorLight => Border;
        }

        /// <summary>
        /// Widens the last column to the right edge. The header strip beyond
        /// the last column is drawn by the native header control in system
        /// colours and cannot be painted over, so it is removed instead.
        /// Call again after filling the list: the vertical scroll bar only
        /// appears then, and it takes width away from the client area.
        /// </summary>
        public static void StretchLastColumn(ListView listView)
        {
            if (listView.Columns.Count == 0) return;

            var used = 0;
            for (int i = 0; i < listView.Columns.Count - 1; i++)
            {
                used += listView.Columns[i].Width;
            }

            var last = listView.Columns[listView.Columns.Count - 1];

            // A few pixels short of the client area: filling it exactly makes
            // the control add a horizontal scroll bar.
            var width = listView.ClientSize.Width - used - 4;

            // The equality check also breaks the recursion through
            // ColumnWidthChanged that setting the width would otherwise cause.
            if (width >= 60 && width != last.Width) last.Width = width;

            // The last column always fills the remaining space, so horizontal
            // scrolling is never needed - but the control still shows the bar
            // in system colours while it settles. Hide it outright.
            if (listView.IsHandleCreated) ShowScrollBar(listView.Handle, SbHorz, false);
        }

        /// <summary>
        /// Sizes the tabs. The painting itself is done by ThemedTabControl:
        /// a plain TabControl draws the strip beside the tabs and the frame
        /// around the page natively, in system colours.
        /// </summary>
        public static void StyleTabControl(TabControl tabs)
        {
            tabs.DrawMode = TabDrawMode.OwnerDrawFixed;
            tabs.SizeMode = TabSizeMode.Fixed;
            // Set again on every theme switch, after the form has been
            // scaled, so it is scaled here rather than by the form.
            tabs.ItemSize = tabs.LogicalToDeviceUnits(
                new Size((int)Math.Round(150 * TextScale), (int)Math.Round(30 * TextScale)));
            tabs.BackColor = Background;
            tabs.Invalidate();
        }

        /// <summary>Tags of a column header the list is sorted by, so the header draws its arrow.</summary>
        public const string SortedAscending = "sorted-ascending", SortedDescending = "sorted-descending";

        /// <summary>Size of the sort arrow in a header: as wide as two of these, as high as one.</summary>
        private static int ArrowSize => Math.Max(5, BoldFont.Height / 3);

        /// <summary>The width a column needs to show its whole name with the sort arrow beside it.</summary>
        public static int HeaderWidthWithArrow(string name) =>
            TextRenderer.MeasureText(name, BoldFont).Width + 16 + ArrowSize * 2 + 6;

        /// <summary>
        /// Hooks owner drawing on a details ListView so header and rows follow
        /// the palette. WinForms draws both in system colours otherwise, which
        /// leaves a bright header on a dark list.
        /// </summary>
        public static void StyleListView(ListView listView)
        {
            listView.OwnerDraw = true;
            listView.FullRowSelect = true;
            listView.GridLines = false;

            if (!hooked.Add(listView)) return;

            listView.DrawColumnHeader += (s, e) =>
            {
                using var background = new SolidBrush(Surface);
                e.Graphics.FillRectangle(background, e.Bounds);

                using var separator = new Pen(Border);
                e.Graphics.DrawLine(separator, e.Bounds.Right - 1, e.Bounds.Top + 4,
                    e.Bounds.Right - 1, e.Bounds.Bottom - 4);
                e.Graphics.DrawLine(separator, e.Bounds.Left, e.Bounds.Bottom - 1,
                    e.Bounds.Right, e.Bounds.Bottom - 1);

                // A sorted column shows a small arrow at its right end; the
                // name gives up that much room rather than being overdrawn
                var textBounds = Rectangle.Inflate(e.Bounds, -8, 0);
                var sorted = e.Header.Tag as string;
                if (sorted == SortedAscending || sorted == SortedDescending)
                {
                    var size = ArrowSize;
                    var x = e.Bounds.Right - 8 - size * 2;
                    var y = e.Bounds.Top + (e.Bounds.Height - size) / 2;
                    var arrow = sorted == SortedAscending
                        ? new[] { new Point(x, y + size), new Point(x + size * 2, y + size), new Point(x + size, y) }
                        : new[] { new Point(x, y), new Point(x + size * 2, y), new Point(x + size, y + size) };
                    using var fill = new SolidBrush(Accent);
                    var smoothing = e.Graphics.SmoothingMode;
                    e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    e.Graphics.FillPolygon(fill, arrow);
                    e.Graphics.SmoothingMode = smoothing;
                    textBounds.Width -= size * 2 + 6;
                }

                TextRenderer.DrawText(e.Graphics, e.Header.Text, BoldFont,
                    textBounds, TextDim,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            };

            listView.DrawSubItem += (s, e) =>
            {
                bool selected = e.Item.Selected;
                var rowColor = selected
                    ? SurfaceHover
                    : (e.ItemIndex % 2 == 0 ? SurfaceAlt : Background);

                using var background = new SolidBrush(rowColor);
                e.Graphics.FillRectangle(background, e.Bounds);

                if (selected && e.ColumnIndex == 0)
                {
                    using var marker = new SolidBrush(Accent);
                    e.Graphics.FillRectangle(marker, e.Bounds.Left, e.Bounds.Top, 3, e.Bounds.Height);
                }

                var text = e.ColumnIndex == 0 ? e.Item.Text : e.SubItem.Text;
                var color = e.Item.ForeColor.IsEmpty ? Text : e.Item.ForeColor;

                var bounds = Rectangle.Inflate(e.Bounds, -8, 0);
                if (selected && e.ColumnIndex == 0) bounds.X += 3;

                TextRenderer.DrawText(e.Graphics, text, BaseFont, bounds, color,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            };

            // Nothing extra to paint per item; sub item drawing covers the row.
            listView.DrawItem += (s, e) => { };

            // The header is a native child window, so painting over the strip
            // right of the last column does not work - it gets redrawn in
            // system colours. Stretching the last column to the edge removes
            // the strip altogether.
            // ClientSizeChanged, not SizeChanged: the usable width also shrinks
            // when the vertical scroll bar appears, without the control resizing.
            listView.ClientSizeChanged += (s, e) => StretchLastColumn(listView);
            listView.ColumnWidthChanged += (s, e) => StretchLastColumn(listView);

            // Stretching leaves a few pixels free, and while a column is being
            // dragged the free part grows; Windows paints it in its own bright
            // colour. The header is a window of its own, so it is painted over
            // from there, every time after Windows has painted it.
            if (listView.IsHandleCreated) HeaderFiller.Attach(listView);
            listView.HandleCreated += (s, e) => HeaderFiller.Attach(listView);

            // The dark theme that darkens the scroll bars also draws column
            // lines in the empty part below the last row; that part is
            // painted over in the list's own colour (Vijabei, RC3: "passen
            // nicht zum cleanen Setup")
            if (listView.IsHandleCreated) EmptyAreaFiller.Attach(listView);
            listView.HandleCreated += (s, e) => EmptyAreaFiller.Attach(listView);
        }

        /// <summary>
        /// Paints the part of a list below its last row in the list's
        /// background colour, after every repaint by Windows. Tested on
        /// Windows 11 against DarkMode_Explorer: its column lines in the empty
        /// part are gone, the dark scroll bar stays, an empty list is clean.
        /// </summary>
        private sealed class EmptyAreaFiller : NativeWindow
        {
            private const int WmPaint = 0x000F, WmEraseBkgnd = 0x0014, LvmGetHeader = 0x101F;

            [StructLayout(LayoutKind.Sequential)]
            private struct WindowRect { public int Left, Top, Right, Bottom; }

            [DllImport("user32.dll")]
            private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

            [DllImport("user32.dll")]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool GetWindowRect(IntPtr hwnd, out WindowRect rect);

            private readonly ListView list;

            private EmptyAreaFiller(ListView list) => this.list = list;

            public static void Attach(ListView listView)
            {
                try
                {
                    var filler = new EmptyAreaFiller(listView);
                    filler.AssignHandle(listView.Handle);
                    listView.HandleDestroyed += (s, e) => filler.ReleaseHandle();
                }
                catch
                {
                    // Cosmetic only
                }
            }

            protected override void WndProc(ref Message m)
            {
                base.WndProc(ref m);
                if (m.Msg is WmPaint or WmEraseBkgnd) PaintEmpty();
            }

            private int HeaderBottom()
            {
                var header = SendMessage(list.Handle, LvmGetHeader, IntPtr.Zero, IntPtr.Zero);
                if (header == IntPtr.Zero || !GetWindowRect(header, out var r)) return 0;
                return list.PointToClient(new Point(r.Left, r.Bottom)).Y;
            }

            private void PaintEmpty()
            {
                try
                {
                    var headerBottom = HeaderBottom();
                    var top = list.Items.Count > 0 ? list.GetItemRect(list.Items.Count - 1).Bottom : headerBottom;
                    top = Math.Max(top, headerBottom);
                    var client = list.ClientRectangle;
                    if (top >= client.Bottom) return;

                    using var g = Graphics.FromHwnd(list.Handle);
                    using var brush = new SolidBrush(list.BackColor);
                    g.FillRectangle(brush, new Rectangle(client.Left, top, client.Width, client.Bottom - top));
                }
                catch
                {
                    // Cosmetic only
                }
            }
        }

        /// <summary>
        /// Paints the part of a list's header right of the last column in the
        /// palette's colours. Listens to the header window itself: drawing
        /// from the list was overwritten each time the header repainted.
        /// </summary>
        private sealed class HeaderFiller : NativeWindow
        {
            private const int LvmGetHeader = 0x101F;
            private const int HdmGetItemCount = 0x1200;
            private const int HdmGetItemRect = 0x1207;
            private const int WmPaint = 0x000F;
            private const int WmEraseBkgnd = 0x0014;

            [StructLayout(LayoutKind.Sequential)]
            private struct NativeRect { public int Left, Top, Right, Bottom; }

            [DllImport("user32.dll")]
            private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

            [DllImport("user32.dll")]
            private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, ref NativeRect lParam);

            private readonly ListView owner;

            private HeaderFiller(ListView owner) => this.owner = owner;

            public static void Attach(ListView listView)
            {
                try
                {
                    var header = SendMessage(listView.Handle, LvmGetHeader, IntPtr.Zero, IntPtr.Zero);
                    if (header == IntPtr.Zero) return;
                    var filler = new HeaderFiller(listView);
                    filler.AssignHandle(header);
                    listView.HandleDestroyed += (s, e) => filler.ReleaseHandle();
                }
                catch
                {
                    // Cosmetic only - a bright strip is no reason to fail
                }
            }

            protected override void WndProc(ref Message m)
            {
                base.WndProc(ref m);
                if (m.Msg is WmPaint or WmEraseBkgnd) PaintFree();
            }

            private void PaintFree()
            {
                try
                {
                    var count = (int)SendMessage(Handle, HdmGetItemCount, IntPtr.Zero, IntPtr.Zero);
                    var right = 0;
                    if (count > 0)
                    {
                        var last = new NativeRect();
                        // The last column on screen; columns are never reordered here
                        SendMessage(Handle, HdmGetItemRect, (IntPtr)(count - 1), ref last);
                        right = last.Right;
                    }

                    using var g = Graphics.FromHwnd(Handle);
                    var bounds = Rectangle.Truncate(g.VisibleClipBounds);
                    if (right >= bounds.Right) return;

                    var free = new Rectangle(right, 0, bounds.Right - right, bounds.Height);
                    using var background = new SolidBrush(Surface);
                    g.FillRectangle(background, free);
                    using var line = new Pen(Border);
                    g.DrawLine(line, free.Left, free.Bottom - 1, free.Right, free.Bottom - 1);
                }
                catch
                {
                    // Cosmetic only
                }
            }
        }
    }
}
