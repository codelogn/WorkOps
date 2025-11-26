using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WinWork.Core.Utils
{
    /// <summary>
    /// Custom ToolStrip renderer that applies dark theme styling matching the main app's appearance
    /// Background: #CC000000 (80% opacity black)
    /// Border: #33FFFFFF (20% opacity white)
    /// Text: White with hover highlighting
    /// </summary>
    public class DarkToolStripRenderer : ToolStripProfessionalRenderer
    {
        // Using darker solid colors for better WinForms compatibility
        private static readonly Color BackgroundColor = Color.FromArgb(30, 30, 30); // Dark gray background
        private static readonly Color BorderColor = Color.FromArgb(60, 60, 60); // Medium gray border
        private static readonly Color HighlightColor = Color.FromArgb(50, 50, 50); // Lighter gray for hover
        private static readonly Color TextColor = Color.White;
        private static readonly Color DisabledTextColor = Color.FromArgb(120, 120, 120); // Gray for disabled
        private static readonly Color SeparatorColor = Color.FromArgb(60, 60, 60); // Medium gray

        public DarkToolStripRenderer() : base(new DarkColorTable())
        {
            RoundedEdges = false;
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            var bounds = new Rectangle(Point.Empty, e.Item.Size);
            
            if (e.Item.Selected || e.Item.Pressed)
            {
                // Draw highlighted background
                using (var brush = new SolidBrush(HighlightColor))
                {
                    e.Graphics.FillRectangle(brush, bounds);
                }
            }
            else
            {
                // Draw normal background
                using (var brush = new SolidBrush(BackgroundColor))
                {
                    e.Graphics.FillRectangle(brush, bounds);
                }
            }
        }

        protected override void OnRenderItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (e.Item.Selected || e.Item.Pressed)
            {
                // Draw highlighted background
                using (var brush = new SolidBrush(HighlightColor))
                {
                    e.Graphics.FillRectangle(brush, e.Item.ContentRectangle);
                }
            }
            else
            {
                // Draw normal background
                using (var brush = new SolidBrush(BackgroundColor))
                {
                    e.Graphics.FillRectangle(brush, e.Item.ContentRectangle);
                }
            }
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            // Fill background
            using (var brush = new SolidBrush(BackgroundColor))
            {
                e.Graphics.FillRectangle(brush, e.AffectedBounds);
            }
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            // Draw border
            using (var pen = new Pen(BorderColor, 1))
            {
                var bounds = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
                e.Graphics.DrawRectangle(pen, bounds);
            }
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
        {
            // Fill image margin with dark background
            using (var brush = new SolidBrush(BackgroundColor))
            {
                e.Graphics.FillRectangle(brush, e.AffectedBounds);
            }
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            // Draw horizontal separator line
            using (var pen = new Pen(SeparatorColor))
            {
                var bounds = e.Item.ContentRectangle;
                var y = bounds.Top + bounds.Height / 2;
                e.Graphics.DrawLine(pen, bounds.Left + 2, y, bounds.Right - 2, y);
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            // Set text color based on enabled state
            e.TextColor = e.Item.Enabled ? TextColor : DisabledTextColor;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            // Render submenu arrow in white
            if (e.Item != null)
            {
                e.ArrowColor = e.Item.Enabled ? TextColor : DisabledTextColor;
            }
            base.OnRenderArrow(e);
        }

        /// <summary>
        /// Custom color table for professional renderer
        /// </summary>
        private class DarkColorTable : ProfessionalColorTable
        {
            private static readonly Color DarkBackground = Color.FromArgb(30, 30, 30);
            private static readonly Color DarkHighlight = Color.FromArgb(50, 50, 50);
            private static readonly Color DarkBorder = Color.FromArgb(60, 60, 60);
            
            public override Color MenuItemSelected => DarkHighlight;
            public override Color MenuItemSelectedGradientBegin => DarkHighlight;
            public override Color MenuItemSelectedGradientEnd => DarkHighlight;
            public override Color MenuItemPressedGradientBegin => DarkHighlight;
            public override Color MenuItemPressedGradientEnd => DarkHighlight;
            public override Color MenuItemBorder => DarkBorder;
            public override Color MenuBorder => DarkBorder;
            public override Color ToolStripDropDownBackground => DarkBackground;
            public override Color ImageMarginGradientBegin => DarkBackground;
            public override Color ImageMarginGradientMiddle => DarkBackground;
            public override Color ImageMarginGradientEnd => DarkBackground;
            public override Color SeparatorDark => DarkBorder;
            public override Color SeparatorLight => DarkBorder;
            public override Color MenuStripGradientBegin => DarkBackground;
            public override Color MenuStripGradientEnd => DarkBackground;
            public override Color ToolStripGradientBegin => DarkBackground;
            public override Color ToolStripGradientMiddle => DarkBackground;
            public override Color ToolStripGradientEnd => DarkBackground;
            public override Color ToolStripBorder => DarkBorder;
            public override Color ToolStripContentPanelGradientBegin => DarkBackground;
            public override Color ToolStripContentPanelGradientEnd => DarkBackground;
            public override Color ToolStripPanelGradientBegin => DarkBackground;
            public override Color ToolStripPanelGradientEnd => DarkBackground;
        }
    }
}
