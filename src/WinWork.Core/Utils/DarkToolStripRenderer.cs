using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WinWork.Core.Utils
{
    /// <summary>
    /// Modern dark theme renderer with rounded corners, gradients, and VS Code-inspired colors
    /// - Background: #1E1E1E (VS Code dark) or custom color
    /// - Border: #3F3F46 (Subtle gray)
    /// - Hover: Linear gradient with accent
    /// - Accent: #0078D4 (Modern blue)
    /// </summary>
    public class DarkToolStripRenderer : ToolStripProfessionalRenderer
    {
        // Default color palette inspired by VS Code, Discord, and Windows 11
        private static readonly Color DefaultBackgroundColor = Color.FromArgb(30, 30, 30); // Dark charcoal #1E1E1E
        private static readonly Color BorderColor = Color.FromArgb(63, 63, 70); // Subtle border #3F3F46
        private static readonly Color HighlightColor = Color.FromArgb(45, 45, 48); // Hover state #2D2D30
        private static readonly Color AccentColor = Color.FromArgb(0, 120, 212); // Modern blue #0078D4
        private static readonly Color AccentHoverColor = Color.FromArgb(26, 140, 255); // Lighter blue #1A8CFF
        private static readonly Color TextColor = Color.FromArgb(240, 240, 240); // Off-white #F0F0F0
        private static readonly Color DisabledTextColor = Color.FromArgb(133, 133, 133); // Muted gray #858585
        private static readonly Color SeparatorColor = Color.FromArgb(63, 63, 70); // #3F3F46
        private static readonly Color HeaderTextColor = Color.FromArgb(96, 165, 250); // Blue accent for headers #60A5FA

        private const int CornerRadius = 8; // Rounded corners
        private const int ItemPadding = 8; // Extra padding for modern look
        
        // Instance background color (can be customized)
        private readonly Color _backgroundColor;

        public DarkToolStripRenderer() : base(new DarkColorTable(DefaultBackgroundColor))
        {
            RoundedEdges = true; // Enable modern rounded style
            _backgroundColor = DefaultBackgroundColor;
        }
        
        public DarkToolStripRenderer(Color backgroundColor) : base(new DarkColorTable(backgroundColor))
        {
            RoundedEdges = true;
            _backgroundColor = backgroundColor;
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Enabled)
            {
                using (var brush = new SolidBrush(_backgroundColor))
                {
                    e.Graphics.FillRectangle(brush, e.Item.ContentRectangle);
                }
                return;
            }

            var bounds = new Rectangle(Point.Empty, e.Item.Size);
            
            // Add padding for modern spacing
            bounds.Inflate(-2, -1);

            // Enable anti-aliasing for smooth rendering
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            
            if (e.Item.Selected || e.Item.Pressed)
            {
                // Modern gradient hover effect with accent color
                using (var path = GetRoundedRectPath(bounds, 4))
                using (var brush = new LinearGradientBrush(
                    bounds, 
                    Color.FromArgb(20, AccentColor.R, AccentColor.G, AccentColor.B), // Subtle accent tint
                    HighlightColor,
                    LinearGradientMode.Vertical))
                {
                    e.Graphics.FillPath(brush, path);
                }
                
                // Add subtle left accent border
                using (var accentPen = new Pen(AccentColor, 2))
                {
                    e.Graphics.DrawLine(accentPen, 
                        bounds.Left, bounds.Top + 2, 
                        bounds.Left, bounds.Bottom - 2);
                }
            }
            else
            {
                // Normal background
                using (var brush = new SolidBrush(_backgroundColor))
                {
                    e.Graphics.FillRectangle(brush, bounds);
                }
            }
            
            e.Graphics.SmoothingMode = SmoothingMode.Default;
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
                using (var brush = new SolidBrush(_backgroundColor))
                {
                    e.Graphics.FillRectangle(brush, e.Item.ContentRectangle);
                }
            }
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            // Modern gradient background using custom color
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            
            // Create a slightly lighter version for gradient top
            Color lighterColor = Color.FromArgb(
                _backgroundColor.A,
                Math.Min(255, _backgroundColor.R + 5),
                Math.Min(255, _backgroundColor.G + 5),
                Math.Min(255, _backgroundColor.B + 5));
            
            using (var brush = new LinearGradientBrush(
                e.AffectedBounds, 
                lighterColor,
                _backgroundColor, 
                LinearGradientMode.Vertical))
            {
                e.Graphics.FillRectangle(brush, e.AffectedBounds);
            }
            
            e.Graphics.SmoothingMode = SmoothingMode.Default;
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            // Rounded border with modern styling
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            
            var bounds = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            
            using (var path = GetRoundedRectPath(bounds, CornerRadius))
            using (var pen = new Pen(BorderColor, 1))
            {
                e.Graphics.DrawPath(pen, path);
            }
            
            // Add subtle inner glow for depth
            using (var path = GetRoundedRectPath(new Rectangle(1, 1, bounds.Width - 2, bounds.Height - 2), CornerRadius - 1))
            using (var pen = new Pen(Color.FromArgb(15, 255, 255, 255), 1)) // 15% white
            {
                e.Graphics.DrawPath(pen, path);
            }
            
            e.Graphics.SmoothingMode = SmoothingMode.Default;
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
        {
            // Fill image margin with custom background
            using (var brush = new SolidBrush(_backgroundColor))
            {
                e.Graphics.FillRectangle(brush, e.AffectedBounds);
            }
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            // Modern thin separator with gradient effect
            var bounds = e.Item.ContentRectangle;
            var y = bounds.Top + bounds.Height / 2;
            
            // Draw gradient line for depth
            using (var pen = new Pen(SeparatorColor))
            {
                e.Graphics.DrawLine(pen, bounds.Left + 8, y, bounds.Right - 8, y);
            }
            
            // Add subtle highlight below
            using (var pen = new Pen(Color.FromArgb(10, 255, 255, 255)))
            {
                e.Graphics.DrawLine(pen, bounds.Left + 8, y + 1, bounds.Right - 8, y + 1);
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            // Modern text rendering with proper spacing
            e.TextColor = e.Item.Enabled ? TextColor : DisabledTextColor;
            
            // Apply accent color to header/bold items
            if (e.Item.Font != null && e.Item.Font.Bold)
            {
                e.TextColor = HeaderTextColor;
            }
            
            // Add padding for better spacing
            var textRect = e.TextRectangle;
            textRect.Offset(ItemPadding / 2, 0);
            e.TextRectangle = textRect;
            
            // Enable text anti-aliasing
            e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            // Modern arrow with accent color
            if (e.Item != null)
            {
                e.ArrowColor = e.Item.Enabled ? 
                    (e.Item.Selected ? AccentHoverColor : HeaderTextColor) : 
                    DisabledTextColor;
            }
            base.OnRenderArrow(e);
        }

        /// <summary>
        /// Create a rounded rectangle path for modern UI
        /// </summary>
        private GraphicsPath GetRoundedRectPath(Rectangle rect, int radius)
        {
            var path = new GraphicsPath();
            int diameter = radius * 2;
            
            // Adjust for small rectangles
            if (diameter > rect.Width) diameter = rect.Width;
            if (diameter > rect.Height) diameter = rect.Height;
            
            var arc = new Rectangle(rect.Location, new Size(diameter, diameter));
            
            // Top left
            path.AddArc(arc, 180, 90);
            
            // Top right
            arc.X = rect.Right - diameter;
            path.AddArc(arc, 270, 90);
            
            // Bottom right
            arc.Y = rect.Bottom - diameter;
            path.AddArc(arc, 0, 90);
            
            // Bottom left
            arc.X = rect.Left;
            path.AddArc(arc, 90, 90);
            
            path.CloseFigure();
            return path;
        }

        /// <summary>
        /// Custom color table for professional renderer
        /// </summary>
        private class DarkColorTable : ProfessionalColorTable
        {
            private readonly Color _bg;
            private readonly Color _highlight;
            private readonly Color _border;
            
            public DarkColorTable(Color backgroundColor)
            {
                _bg = backgroundColor;
                _highlight = Color.FromArgb(
                    backgroundColor.A,
                    Math.Min(255, backgroundColor.R + 20),
                    Math.Min(255, backgroundColor.G + 20),
                    Math.Min(255, backgroundColor.B + 20));
                _border = Color.FromArgb(
                    backgroundColor.A,
                    Math.Min(255, backgroundColor.R + 30),
                    Math.Min(255, backgroundColor.G + 30),
                    Math.Min(255, backgroundColor.B + 30));
            }
            
            public override Color MenuItemSelected => _highlight;
            public override Color MenuItemSelectedGradientBegin => _highlight;
            public override Color MenuItemSelectedGradientEnd => _highlight;
            public override Color MenuItemPressedGradientBegin => _highlight;
            public override Color MenuItemPressedGradientEnd => _highlight;
            public override Color MenuItemBorder => _border;
            public override Color MenuBorder => _border;
            public override Color ToolStripDropDownBackground => _bg;
            public override Color ImageMarginGradientBegin => _bg;
            public override Color ImageMarginGradientMiddle => _bg;
            public override Color ImageMarginGradientEnd => _bg;
            public override Color SeparatorDark => _border;
            public override Color SeparatorLight => _border;
            public override Color MenuStripGradientBegin => _bg;
            public override Color MenuStripGradientEnd => _bg;
            public override Color ToolStripGradientBegin => _bg;
            public override Color ToolStripGradientMiddle => _bg;
            public override Color ToolStripGradientEnd => _bg;
            public override Color ToolStripBorder => _border;
            public override Color ToolStripContentPanelGradientBegin => _bg;
            public override Color ToolStripContentPanelGradientEnd => _bg;
            public override Color ToolStripPanelGradientBegin => _bg;
            public override Color ToolStripPanelGradientEnd => _bg;
        }
    }
}
