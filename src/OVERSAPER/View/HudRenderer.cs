using System.Drawing;
using System.Drawing.Drawing2D;
using Oversaper.Controller;
using Oversaper.Core.Model;

namespace Oversaper.View;

/// <summary>
/// Верхняя панель в стиле сапёра Windows 98: вдавленная рамка,
/// счётчик очков и жизней красными семисегментными цифрами на чёрном,
/// между ними жёлтый смайлик, справа слоты предметов.
/// Каждый элемент занимает свою зону с запасом — наложений нет.
/// </summary>
internal sealed class HudRenderer
{
    /// <summary>Прямоугольник смайлика (по нему кликают «заново»).</summary>
    public Rectangle SmileyRect;

    /// <summary>Прямоугольники слотов предметов (по ним кликают и наводят подсказку).</summary>
    public Rectangle[] SlotRects = Array.Empty<Rectangle>();

    /// <summary>Область всей панели (клики по ней не идут полю).</summary>
    public Rectangle PanelRect;

    public bool Hit(Point p) => PanelRect.Contains(p);

    public void Draw(Graphics g, GameModel m, Rectangle area, Win98.Face face, Camera cam)
    {
        var panel = new Rectangle(area.X + 6, area.Y + 6, area.Width - 12, area.Height - 12);
        PanelRect = area;
        g.FillRectangle(Win98.BgBrush, panel);
        Win98.DrawSunken(g, panel, 2);

        // счётчик очков — красные семисегментные цифры на чёрном,
        // под ним строка серии и статус ДЕМО/ЩИТ
        var scoreRect = new Rectangle(panel.X + 16, panel.Y + 18, 92, 32);
        Win98.DrawCounter(g, scoreRect, m.Score, 5);
        g.DrawString($"Серия: {m.Streak}", Win98.Font(8.25f), Win98.BlackBrush,
            new Rectangle(scoreRect.X, panel.Y + 54, 160, 16), Win98.SfLeftCenter);
        string status = m.Invulnerable ? "ДЕМО" : m.ShieldActive ? "ЩИТ" : "";
        if (status.Length > 0)
        {
            using var b = new SolidBrush(m.Invulnerable ? Color.FromArgb(255, 0, 0) : Color.FromArgb(150, 24, 24));
            g.DrawString(status, Win98.Font(8.25f, true), b,
                new Rectangle(scoreRect.X + 170, panel.Y + 54, 70, 16), Win98.SfLeftCenter);
        }

        // жёлтый смайлик точно по центру: обычный, «ой» при клике, грустный при проигрыше
        int sw = 44;
        SmileyRect = new Rectangle(panel.X + (panel.Width - sw) / 2, panel.Y + 14, sw, sw);
        Win98.DrawSmiley(g, SmileyRect, face);

        // счётчик жизней, под ним масштаб
        var livesRect = new Rectangle(SmileyRect.Right + 24, panel.Y + 18, 32, 32);
        Win98.DrawCounter(g, livesRect, m.Lives, 1);
        g.DrawString($"Масштаб {Math.Round(cam.ZoomPercent)}%", Win98.Font(8.25f), Win98.BlackBrush,
            new Rectangle(livesRect.X, panel.Y + 54, 160, 16), Win98.SfLeftCenter);

        // слоты предметов с зарядами — выровнены по правому краю
        int slot = 50, gap = 8;
        int total = m.Items.Count * slot + Math.Max(0, m.Items.Count - 1) * gap;
        int sx = panel.Right - 14 - total;
        SlotRects = new Rectangle[m.Items.Count];
        for (int i = 0; i < m.Items.Count; i++)
        {
            var r = new Rectangle(sx + i * (slot + gap), panel.Y + 11, slot, slot);
            SlotRects[i] = r;
            var item = m.Items[i];

            g.FillRectangle(Win98.BgBrush, r);
            Win98.DrawRaised(g, r, 2);
            if (m.ShieldActive && item.Type == ItemType.Shield)
                using (var p = new Pen(Win98.Blood, 3))
                    g.DrawRectangle(p, r.X + 1.5f, r.Y + 1.5f, r.Width - 3, r.Height - 3);

            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.DrawImage(ItemIcons.Get(item.Type), r.X + 8, r.Y + 8, 34, 34);
            g.InterpolationMode = InterpolationMode.Default;

            // номер слота — клавиша 1–3, маленькая пометка в левом верхнем углу
            g.DrawString((i + 1).ToString(), Win98.Font(6.75f), Win98.ShadowBrush,
                r.X + 4, r.Y + 3);

            // заряды — маленький чёрный квадрат с цифрой, внутри слота
            var cr = new Rectangle(r.Right - 17, r.Bottom - 17, 15, 15);
            g.FillRectangle(Win98.BlackBrush, cr);
            using (var b = new SolidBrush(item.Charges > 0 ? Color.White : Color.FromArgb(128, 128, 128)))
                g.DrawString(item.Charges.ToString(), Win98.Font(8.25f, true), b, cr, Win98.SfCenter);
        }
    }
}
