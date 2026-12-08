using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ModbusPoll
{
    /// <summary>界面统一配色与控件样式。</summary>
    internal static class UiTheme
    {
        public static readonly Color Background = Color.FromArgb(243, 246, 251);
        public static readonly Color Card = Color.White;
        public static readonly Color HeaderStart = Color.FromArgb(9, 32, 74);
        public static readonly Color HeaderEnd = Color.FromArgb(37, 99, 235);
        public static readonly Color Accent = Color.FromArgb(37, 99, 235);
        public static readonly Color AccentHover = Color.FromArgb(29, 78, 216);
        public static readonly Color AccentSoft = Color.FromArgb(239, 246, 255);
        public static readonly Color TextStrong = Color.FromArgb(15, 23, 42);
        public static readonly Color TextNormal = Color.FromArgb(51, 65, 85);
        public static readonly Color TextMuted = Color.FromArgb(100, 116, 139);
        public static readonly Color TextFaint = Color.FromArgb(148, 163, 184);
        public static readonly Color Border = Color.FromArgb(226, 232, 240);
        public static readonly Color Success = Color.FromArgb(22, 163, 74);
        public static readonly Color Warning = Color.FromArgb(180, 83, 9);
        public static readonly Color Danger = Color.FromArgb(220, 38, 38);

        public static readonly Font FontBase = new Font("Microsoft YaHei UI", 9F);
        public static readonly Font FontBold = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
        public static readonly Font FontSmall = new Font("Microsoft YaHei UI", 8F);
        public static readonly Font FontTitle = new Font("Microsoft YaHei UI", 14F, FontStyle.Bold);
        public static readonly Font FontBigTitle = new Font("Microsoft YaHei UI", 18F, FontStyle.Bold);

        public static Label MakeLabel(string text, Font font, Color color)
        {
            Label label = new Label();
            label.Text = text;
            label.Font = font;
            label.ForeColor = color;
            label.AutoSize = true;
            label.BackColor = Color.Transparent;
            return label;
        }

        public static TextBox StyleTextBox(TextBox box, string text, int width)
        {
            if (box == null) box = new TextBox();
            box.Text = text ?? "";
            box.Width = width;
            box.Font = FontBase;
            box.BorderStyle = BorderStyle.FixedSingle;
            box.ForeColor = TextStrong;
            box.BackColor = Color.White;
            return box;
        }

        public static NumericUpDown MakeNumeric(decimal value, decimal minimum, decimal maximum, int width)
        {
            NumericUpDown numeric = new NumericUpDown();
            numeric.Font = FontBase;
            numeric.BorderStyle = BorderStyle.FixedSingle;
            numeric.ForeColor = TextStrong;
            numeric.BackColor = Color.White;
            numeric.Minimum = minimum;
            numeric.Maximum = maximum;
            numeric.Value = Math.Min(Math.Max(value, minimum), maximum);
            numeric.Width = width;
            numeric.TextAlign = HorizontalAlignment.Left;
            return numeric;
        }

        public static ComboBox MakeCombo(int width)
        {
            ComboBox combo = new ComboBox();
            combo.Font = FontBase;
            combo.FlatStyle = FlatStyle.Standard;
            combo.DropDownStyle = ComboBoxStyle.DropDownList;
            combo.ForeColor = TextStrong;
            combo.BackColor = Color.White;
            combo.Width = width;
            return combo;
        }

        public static Button MakeButton(string text, bool primary, int width, int height)
        {
            Button button = new Button();
            button.Text = text;
            button.Width = width;
            button.Height = height;
            button.Font = FontBase;
            button.FlatStyle = FlatStyle.Flat;
            button.UseVisualStyleBackColor = false;
            button.Cursor = Cursors.Hand;
            button.FlatAppearance.BorderSize = 1;
            if (primary)
            {
                button.BackColor = Accent;
                button.ForeColor = Color.White;
                button.FlatAppearance.BorderColor = Accent;
                button.FlatAppearance.MouseOverBackColor = AccentHover;
                button.FlatAppearance.MouseDownBackColor = Color.FromArgb(30, 64, 175);
            }
            else
            {
                button.BackColor = Color.White;
                button.ForeColor = TextNormal;
                button.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
                button.FlatAppearance.MouseOverBackColor = AccentSoft;
                button.FlatAppearance.MouseDownBackColor = Color.FromArgb(219, 234, 254);
            }
            return button;
        }

        public static void StyleGrid(DataGridView grid, bool readOnly)
        {
            grid.BorderStyle = BorderStyle.None;
            grid.BackgroundColor = Color.White;
            grid.Font = FontBase;
            grid.GridColor = Color.FromArgb(238, 242, 247);
            grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            grid.RowHeadersVisible = false;
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.AllowUserToResizeRows = false;
            grid.AllowUserToOrderColumns = false;
            grid.MultiSelect = false;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.EnableHeadersVisualStyles = false;
            grid.ColumnHeadersHeight = 34;
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            grid.RowTemplate.Height = 28;
            grid.ReadOnly = readOnly;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;

            DataGridViewCellStyle header = new DataGridViewCellStyle();
            header.BackColor = Color.FromArgb(248, 250, 252);
            header.ForeColor = Color.FromArgb(71, 85, 105);
            header.Font = FontBold;
            header.Padding = new Padding(8, 0, 0, 0);
            header.Alignment = DataGridViewContentAlignment.MiddleLeft;
            header.SelectionBackColor = Color.FromArgb(248, 250, 252);
            header.SelectionForeColor = Color.FromArgb(71, 85, 105);
            grid.ColumnHeadersDefaultCellStyle = header;

            DataGridViewCellStyle cell = new DataGridViewCellStyle();
            cell.BackColor = Color.White;
            cell.ForeColor = TextStrong;
            cell.Padding = new Padding(8, 0, 0, 0);
            cell.SelectionBackColor = Color.FromArgb(219, 234, 254);
            cell.SelectionForeColor = TextStrong;
            grid.DefaultCellStyle = cell;
            grid.AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Color.FromArgb(250, 251, 253),
                SelectionBackColor = Color.FromArgb(219, 234, 254),
                SelectionForeColor = TextStrong
            };
        }

        public static Panel MakeCard()
        {
            Panel card = new Panel();
            card.BackColor = Card;
            card.Padding = new Padding(1);
            card.Paint += delegate (object sender, PaintEventArgs e)
            {
                Panel panel = (Panel)sender;
                using (Pen pen = new Pen(Border))
                {
                    e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    e.Graphics.DrawPath(pen, RoundedPath(new Rectangle(0, 0, panel.Width - 1, panel.Height - 1), 10));
                }
            };
            card.Resize += delegate (object sender, EventArgs e)
            {
                using (GraphicsPath path = RoundedPath(new Rectangle(0, 0, card.Width, card.Height), 10))
                {
                    card.Region = new Region(path);
                }
            };
            return card;
        }

        public static GraphicsPath RoundedPath(Rectangle bounds, int radius)
        {
            int diameter = radius * 2;
            GraphicsPath path = new GraphicsPath();
            if (bounds.Width < diameter || bounds.Height < diameter)
            {
                path.AddRectangle(bounds);
                return path;
            }
            path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static Panel MakeSectionHeader(string title, string subtitle, int height)
        {
            Panel panel = new Panel();
            panel.Dock = DockStyle.Top;
            panel.Height = height;
            panel.BackColor = Color.White;

            Label caption = MakeLabel(title, FontBold, TextStrong);
            caption.Location = new Point(16, 14);
            panel.Controls.Add(caption);

            if (!string.IsNullOrEmpty(subtitle))
            {
                Label sub = MakeLabel(subtitle, FontSmall, TextMuted);
                sub.Location = new Point(16, 36);
                panel.Controls.Add(sub);
            }
            return panel;
        }

        public static void DrawPill(Graphics graphics, Rectangle bounds, Color fill, Color text, string caption, Font font)
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath path = RoundedPath(bounds, bounds.Height / 2))
            using (SolidBrush brush = new SolidBrush(fill))
            {
                graphics.FillPath(brush, path);
            }
            TextRenderer.DrawText(graphics, caption, font, bounds, text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }
}
