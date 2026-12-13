using System.Drawing;
using Oversaper.Core.Model;

namespace Oversaper.View;

/// <summary>
/// Заглушки-картинки предметов: пиксель-арт 32×32 в палитре Windows 98,
/// нарисованный кодом. Названия и картинки легко заменить на свои —
/// замена не затрагивает модель (иконки живут только в представлении).
/// </summary>
internal static class ItemIcons
{
    private static readonly Dictionary<ItemType, Bitmap> _cache = new();

    public static Bitmap Get(ItemType type)
    {
        if (_cache.TryGetValue(type, out var bmp)) return bmp;
        bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        switch (type)
        {
            case ItemType.Scanner: DrawScanner(g); break;
            case ItemType.Shield: DrawShield(g); break;
            case ItemType.SafeStep: DrawSafeStep(g); break;
            case ItemType.MineDetector: DrawMineDetector(g); break;
            case ItemType.Defuser: DrawDefuser(g); break;
            case ItemType.Seismograph: DrawSeismograph(g); break;
        }
        _cache[type] = bmp;
        return bmp;
    }

    /// <summary>Пиксель: логическая сетка 16×16, каждый логический пиксель — 2×2.</summary>
    private static void P(Graphics g, int x, int y, int w, int h, Color c)
    {
        using var b = new SolidBrush(c);
        g.FillRectangle(b, x * 2, y * 2, w * 2, h * 2);
    }

    private static void DrawScanner(Graphics g)
    {
        // радар: круг, развёртка, красная точка
        using (var p = new Pen(Color.Black, 2))
            g.DrawEllipse(p, 2, 2, 28, 28);
        P(g, 7, 7, 2, 2, Color.Black);
        using (var p = new Pen(Color.FromArgb(0, 128, 0), 3))
        {
            g.DrawLine(p, 16, 16, 26, 9);
            g.DrawArc(p, 5, 5, 22, 22, -90, 80);
        }
        P(g, 11, 6, 2, 2, Color.FromArgb(255, 0, 0));
        P(g, 15, 14, 1, 1, Color.FromArgb(0, 128, 0));
    }

    private static void DrawShield(Graphics g)
    {
        // щит: тёмно-синий с синей серединой и белым бликом
        var pts = new[]
        {
            new PointF(16, 2), new PointF(27, 7), new PointF(27, 17),
            new PointF(16, 30), new PointF(5, 17), new PointF(5, 7),
        };
        using (var b = new SolidBrush(Color.FromArgb(0, 0, 128)))
            g.FillPolygon(b, pts);
        var inner = new[]
        {
            new PointF(16, 6), new PointF(23, 9), new PointF(23, 16),
            new PointF(16, 26), new PointF(9, 16), new PointF(9, 9),
        };
        using (var b = new SolidBrush(Color.FromArgb(0, 0, 255)))
            g.FillPolygon(b, inner);
        P(g, 7, 5, 2, 3, Color.White);
    }

    private static void DrawSafeStep(Graphics g)
    {
        // зелёный след-ботинок
        P(g, 6, 3, 6, 7, Color.FromArgb(0, 128, 0));
        P(g, 5, 8, 8, 2, Color.FromArgb(0, 160, 0));
        P(g, 5, 10, 3, 2, Color.FromArgb(0, 128, 0));
        P(g, 10, 10, 3, 2, Color.FromArgb(0, 128, 0));
        P(g, 4, 14, 10, 2, Color.FromArgb(0, 96, 0));
        P(g, 8, 5, 1, 3, Color.FromArgb(0, 220, 0));
    }

    private static void DrawMineDetector(Graphics g)
    {
        // красный магнит-подкова с белыми наконечниками
        using (var b = new SolidBrush(Color.FromArgb(255, 0, 0)))
        {
            g.FillRectangle(b, 6, 4, 6, 14);
            g.FillRectangle(b, 20, 4, 6, 14);
        }
        using (var p = new Pen(Color.FromArgb(255, 0, 0), 6))
            g.DrawArc(p, 6, 8, 20, 16, 180, 180);
        P(g, 6, 18, 6, 4, Color.White);
        P(g, 20, 18, 6, 4, Color.White);
        P(g, 14, 1, 4, 2, Color.FromArgb(128, 0, 0));
    }

    private static void DrawDefuser(Graphics g)
    {
        // серый ключ с красной ручкой
        using (var p = new Pen(Color.FromArgb(96, 96, 96), 5))
            g.DrawLine(p, 8, 24, 20, 12);
        using (var b = new SolidBrush(Color.FromArgb(255, 0, 0)))
            g.FillEllipse(b, 18, 3, 11, 11);
        using (var b = new SolidBrush(Color.FromArgb(192, 192, 192)))
            g.FillEllipse(b, 21, 6, 5, 5);
        using (var b = new SolidBrush(Color.Black))
            g.FillRectangle(b, 5, 22, 5, 5);
    }

    private static void DrawSeismograph(Graphics g)
    {
        // коричневый прибор с экраном и оранжевой спиралью
        P(g, 1, 7, 14, 8, Color.FromArgb(128, 64, 0));
        P(g, 2, 8, 12, 5, Color.Black);
        using (var p = new Pen(Color.FromArgb(255, 165, 0), 2))
        {
            g.DrawLine(p, 5, 17, 9, 11);
            g.DrawLine(p, 9, 11, 13, 17);
            g.DrawLine(p, 13, 17, 17, 11);
            g.DrawLine(p, 17, 11, 21, 17);
            g.DrawLine(p, 21, 17, 25, 11);
        }
        P(g, 2, 15, 2, 2, Color.FromArgb(0, 255, 0));
        P(g, 5, 13, 2, 1, Color.FromArgb(160, 82, 45));
    }
}
