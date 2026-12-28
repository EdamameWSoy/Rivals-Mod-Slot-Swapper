using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static class Theme {
    public static readonly Color Back = Color.FromArgb(14, 14, 16), Card = Color.FromArgb(21, 21, 24),
        Field = Color.FromArgb(32, 32, 36), Accent = Color.FromArgb(139, 92, 246), Fore = Color.FromArgb(236, 233, 245);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string id);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);

    public static GraphicsPath Round(Rectangle r, int d) {
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }

    static void Dark(Control c, string name) {
        if (c.IsHandleCreated) SetWindowTheme(c.Handle, name, null);
        c.HandleCreated += (s, e) => SetWindowTheme(c.Handle, name, null);
    }

    public static void Apply(Form f) {
        f.BackColor = Back; f.ForeColor = Fore; f.Padding = new Padding(10);
        f.HandleCreated += (s, e) => {
            int on = 1, caption = ColorTranslator.ToWin32(Back);
            DwmSetWindowAttribute(f.Handle, 20, ref on, 4);      // dark title bar
            DwmSetWindowAttribute(f.Handle, 35, ref caption, 4); // title bar color (Windows 11)
        };
        float scale; using (var g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiY / 96f;
        foreach (Control c in f.Controls) Style(c, scale);
    }

    static void Style(Control c, float scale) {
        var panel = c as FlowLayoutPanel; var grid = c as DataGridView; var combo = c as ComboBox; var text = c as TextBox;
        if (panel != null) {
            panel.Padding = new Padding(0, 4, 0, 4);
            panel.BackColor = Back;
            foreach (Control child in panel.Controls) Style(child, scale);
        } else if (grid != null) {
            grid.BorderStyle = BorderStyle.None; grid.BackgroundColor = Card; grid.GridColor = Field;
            grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            grid.EnableHeadersVisualStyles = false;
            grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            grid.ColumnHeadersHeight = (int)(36 * scale);
            var head = grid.ColumnHeadersDefaultCellStyle;
            head.BackColor = head.SelectionBackColor = Field; head.ForeColor = Color.FromArgb(150, 150, 158);
            var cell = grid.DefaultCellStyle;
            cell.BackColor = Card; cell.ForeColor = Fore; cell.SelectionBackColor = Color.FromArgb(62, 48, 96);
            cell.SelectionForeColor = Color.White; cell.Padding = new Padding(6, 4, 6, 4);
            foreach (Control bar in grid.Controls) Dark(bar, "DarkMode_Explorer");
            grid.Resize += (s, e) => {
                if (grid.Width < 30 || grid.Height < 30) return;
                using (var p = Round(new Rectangle(0, 0, grid.Width, grid.Height), (int)(8 * scale))) grid.Region = new Region(p);
            };
        } else if (combo != null) {
            combo.FlatStyle = FlatStyle.Standard; combo.BackColor = Field; combo.ForeColor = Fore;
            combo.Margin = new Padding(6, 8, 6, 3); Dark(combo, "DarkMode_CFD");
        } else if (text != null) {
            text.BorderStyle = BorderStyle.FixedSingle; text.BackColor = Field; text.ForeColor = Fore;
            if (text.Parent is FlowLayoutPanel) { text.Margin = new Padding(4, 8, 4, 3); text.Width = (int)(115 * scale); }
        } else if (c is Label || c is CheckBox) {
            c.BackColor = Color.Transparent;
            if (c.Parent is FlowLayoutPanel) c.Margin = new Padding(8, 11, 3, 3);
        }
    }
}

class RoundButton : Button {
    bool hover;
    public RoundButton() { BackColor = Color.Transparent; FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; Cursor = Cursors.Hand; Padding = new Padding(2, 1, 2, 1); }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnPaint(PaintEventArgs e) {
        OnPaintBackground(e);
        var r = new Rectangle(1, 1, Width - 3, Height - 3);
        if (r.Width < 2 || r.Height < 2) return;
        bool main = Text == "Swap skins" || Text == "Save";
        var fill = main ? Theme.Accent : Theme.Field;
        if (hover) fill = ControlPaint.Light(fill, 0.2f);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var p = Theme.Round(r, Math.Max(2, r.Height / 4)))
        using (var b = new SolidBrush(fill))
        using (var pen = new Pen(Focused ? Theme.Accent : fill)) {
            e.Graphics.FillPath(b, p); e.Graphics.DrawPath(pen, p);
        }
        TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Theme.Fore, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}
