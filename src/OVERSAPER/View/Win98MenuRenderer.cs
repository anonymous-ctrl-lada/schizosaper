using System.Drawing;
using Oversaper.Core.Model;

namespace Oversaper.View;

/// <summary>Меню Windows 98: серый фон, синее выделение с белым текстом.</summary>
internal sealed class Win98MenuRenderer : ToolStripSystemRenderer
{
    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        var r = new Rectangle(Point.Empty, e.Item.Size);
        if (e.Item.Enabled && (e.Item.Pressed || e.Item.Selected))
            using (var b = new SolidBrush(Win98.Navy))
                e.Graphics.FillRectangle(b, r);
        else
            e.Graphics.FillRectangle(Win98.BgBrush, r);
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        bool selected = e.Item.Enabled && (e.Item.Pressed || e.Item.Selected);
        e.TextColor = selected ? Color.White : Color.Black;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        e.Graphics.FillRectangle(Win98.BgBrush, e.AffectedBounds);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        // без современных рамок
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        var g = e.Graphics;
        var r = e.Item.ContentRectangle;
        using (var p = new Pen(Win98.Shadow)) g.DrawLine(p, r.X, r.Y, r.Right, r.Y);
        using (var p = new Pen(Win98.Light)) g.DrawLine(p, r.X, r.Y + 1, r.Right, r.Y + 1);
    }
}
