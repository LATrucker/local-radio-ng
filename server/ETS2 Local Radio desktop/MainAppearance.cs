using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace ETS2_Local_Radio_server
{
    // The desktop palette is independent of the in-game overlay renderer.
    internal static class ServerWindowAppearance
    {
        internal static readonly Color Canvas = Color.FromArgb(241, 245, 249);
        internal static readonly Color Surface = Color.White;
        internal static readonly Color Ink = Color.FromArgb(23, 38, 58);
        internal static readonly Color Muted = Color.FromArgb(72, 90, 112);
        internal static readonly Color Line = Color.FromArgb(203, 213, 225);
        internal static readonly Color Accent = Color.FromArgb(36, 84, 170);
        internal static readonly Color Hover = Color.FromArgb(232, 239, 251);
        internal static readonly Color Pressed = Color.FromArgb(219, 231, 249);
        internal static Color WindowBackground { get { return SystemInformation.HighContrast ? SystemColors.Control : Canvas; } }
        internal static Color PlayerBackground { get { return SystemInformation.HighContrast ? SystemColors.Control : Surface; } }

        internal static string CssColor(Color color)
        {
            return String.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}", color.R, color.G, color.B);
        }

        internal static void StyleButton(Button button, bool primary = false, bool quiet = false)
        {
            if (SystemInformation.HighContrast) return;
            button.UseVisualStyleBackColor = false;
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = quiet ? 0 : 1;
            button.FlatAppearance.BorderColor = primary ? Accent : Line;
            button.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(28, 68, 139) : Hover;
            button.FlatAppearance.MouseDownBackColor = primary ? Color.FromArgb(22, 57, 116) : Pressed;
            button.BackColor = primary ? Accent : Surface;
            button.ForeColor = primary ? Color.White : Ink;
        }

        internal static void StyleLink(LinkLabel link)
        {
            link.LinkColor = Accent;
            link.ActiveLinkColor = Ink;
            link.VisitedLinkColor = Accent;
        }
    }

    // A paint-only GroupBox. Layout, child controls, tab order and accessible
    // section names remain those of the original native group.
    internal sealed class ServerSection : GroupBox
    {
        private Font headingFont;
        private readonly bool reserveFoldSpace;

        internal ServerSection(bool reserveFoldSpace = false)
        {
            this.reserveFoldSpace = reserveFoldSpace;
            if (SystemInformation.HighContrast) return;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = ServerWindowAppearance.Surface;
            ForeColor = ServerWindowAppearance.Ink;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (SystemInformation.HighContrast) { base.OnPaintBackground(e); return; }
            e.Graphics.Clear(Parent == null ? ServerWindowAppearance.Canvas : Parent.BackColor);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (SystemInformation.HighContrast) { base.OnPaint(e); return; }
            if (Width < 3 || Height < 3) return;
            float scale = DeviceDpi / 96f;
            int radius = Math.Min((int)Math.Round(9 * scale), Math.Min(Width - 1, Height - 1) / 2);
            if (radius < 1) return;
            int diameter = radius * 2;
            using (var shape = new GraphicsPath())
            using (var fill = new SolidBrush(ServerWindowAppearance.Surface))
            using (var edge = new Pen(ServerWindowAppearance.Line))
            {
                shape.AddArc(0, 0, diameter, diameter, 180, 90);
                shape.AddArc(Width - 1 - diameter, 0, diameter, diameter, 270, 90);
                shape.AddArc(Width - 1 - diameter, Height - 1 - diameter, diameter, diameter, 0, 90);
                shape.AddArc(0, Height - 1 - diameter, diameter, diameter, 90, 90);
                shape.CloseFigure();
                var state = e.Graphics.Save();
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.FillPath(fill, shape);
                e.Graphics.DrawPath(edge, shape);
                e.Graphics.Restore(state);
            }
            if (String.IsNullOrEmpty(Text)) return;
            if (headingFont == null) headingFont = new Font(Font, FontStyle.Bold);
            int inset = (int)Math.Ceiling(10 * scale);
            int top = (int)Math.Ceiling(3 * scale);
            int right = reserveFoldSpace ? (int)Math.Ceiling(39 * scale) : inset;
            var heading = new Rectangle(inset, top, Math.Max(0, Width - inset - right), Font.Height + top * 2);
            var flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter;
            if (RightToLeft == RightToLeft.Yes) flags |= TextFormatFlags.RightToLeft | TextFormatFlags.Right;
            TextRenderer.DrawText(e.Graphics, Text, headingFont, heading, Enabled ? ForeColor : ServerWindowAppearance.Muted, flags);
        }

        protected override void OnFontChanged(EventArgs e)
        {
            if (headingFont != null) { headingFont.Dispose(); headingFont = null; }
            base.OnFontChanged(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && headingFont != null) { headingFont.Dispose(); headingFont = null; }
            base.Dispose(disposing);
        }
    }

    public partial class Main
    {
        private void ApplyServerWindowAppearance()
        {
            if (SystemInformation.HighContrast) return;
            ForeColor = ServerWindowAppearance.Ink;
            foreach (var label in new[] { gameInfo, statusInfo, coordinatesInfo, URLInfo, (Label)editCredit, overlayPreviewLabel })
                label.ForeColor = ServerWindowAppearance.Muted;
            foreach (var link in new[] { URLLabel, radioMapLink, radioSettingsLink, updateLink, editCredit })
                ServerWindowAppearance.StyleLink(link);
            foreach (var button in new[] { controllerSelector, overlayInformationButton, overlaySizeReset })
                ServerWindowAppearance.StyleButton(button);
            ServerWindowAppearance.StyleButton(saveButton, primary: true);
            ServerWindowAppearance.StyleButton(bindingsFold, quiet: true);
            ServerWindowAppearance.StyleButton(pluginsFold, quiet: true);
        }
    }
}
