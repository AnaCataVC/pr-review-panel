using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace PrReviewPanel.Core;

/// <summary>Draws the tray icon as a disc carrying the pending count, so the number is visible without opening the window.</summary>
internal static class TrayIconRenderer
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    /// <param name="count">Pending items; null while unknown (first load or error).</param>
    public static Icon Render(int? count, bool error)
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            var fill = error ? Color.FromArgb(194, 59, 107)
                : count is null ? Color.FromArgb(199, 184, 234)
                : count > 0 ? Color.FromArgb(143, 111, 255)
                : Color.FromArgb(200, 243, 224);
            var ink = error || count > 0 ? Color.White
                : count is null ? Color.FromArgb(58, 53, 80)
                : Color.FromArgb(15, 122, 92);
            using var brush = new SolidBrush(fill);
            g.FillEllipse(brush, 1, 1, 30, 30);
            var text = error ? "!" : count switch { null => "…", > 99 => "99", { } n => n.ToString() };
            using var font = new Font("Segoe UI", text.Length > 1 ? 13f : 16f, FontStyle.Bold, GraphicsUnit.Pixel);
            using var inkBrush = new SolidBrush(ink);
            var size = g.MeasureString(text, font);
            g.DrawString(text, font, inkBrush, (32 - size.Width) / 2, (32 - size.Height) / 2);
        }
        var handle = bmp.GetHicon();
        try
        {
            // Clone so the GDI handle can be released right away; Icon.FromHandle does not own it.
            return (Icon)Icon.FromHandle(handle).Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }
}
