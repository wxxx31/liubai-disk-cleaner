using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace DiskCleaner
{
    internal static class FileGridSizing
    {
        public static int Apply(DataGridView grid)
        {
            using (Graphics graphics = grid.CreateGraphics())
            {
                float scale = graphics.DpiX / 96f;
                string sizeSample = "8888" + CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator + "88 MiB";
                int width = SetMinimum(grid.Columns[0], graphics, "勾选", 49, scale);
                width += SetMinimum(grid.Columns[1], graphics, "下载大文件", 97, scale);
                width += SetMinimum(grid.Columns[2], graphics, sizeSample, 106, scale);
                width += SetMinimum(grid.Columns[3], graphics, "8888-88-88", 105, scale);
                width += SetMinimum(grid.Columns[4], graphics, "示例文件名", 124, scale);
                return width + Math.Max(SystemInformation.VerticalScrollBarWidth, Scale(17, scale)) + Scale(4, scale);
            }
        }

        private static int SetMinimum(DataGridViewColumn column, Graphics graphics, string sample, int baseline, float scale)
        {
            DataGridViewCellStyle header = column.HeaderCell.InheritedStyle;
            DataGridViewCellStyle body = column.InheritedStyle;
            int headerMargins = column.SortMode == DataGridViewColumnSortMode.NotSortable ? 12 : 27;
            int headerWidth = Measure(graphics, column.HeaderText, header.Font) + header.Padding.Horizontal + Scale(headerMargins, scale);
            int bodyWidth = Measure(graphics, sample, body.Font) + body.Padding.Horizontal + Scale(12, scale);
            int result = Math.Max(Math.Max(headerWidth, bodyWidth), Scale(baseline, scale));
            column.MinimumWidth = result;
            return result;
        }

        private static int Measure(Graphics graphics, string text, Font font)
        {
            return TextRenderer.MeasureText(graphics, text, font, new Size(Int32.MaxValue, Int32.MaxValue),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
        }

        private static int Scale(int width, float scale)
        {
            return (int)Math.Ceiling(width * scale);
        }
    }
}
