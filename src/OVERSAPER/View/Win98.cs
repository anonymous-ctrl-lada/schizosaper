using System.Drawing;
using System.Drawing.Drawing2D;

namespace Oversaper.View;

/// <summary>
/// Стиль Windows 98: палитра, фаски, шрифты, семисегментные цифры,
/// смайлик, мина и флажок. Всё рисуется кодом (GDI+), без картинок.
/// </summary>
internal static class Win98
{
    // Мрачная палитра: тусклое серо-лиловое «серебро» вместо яркого, приглушённые фаски
    public static readonly Color Bg = Color.FromArgb(158, 154, 158);
    public static readonly Color Light = Color.FromArgb(210, 208, 210);
    public static readonly Color Shadow = Color.FromArgb(88, 86, 88);
    public static readonly Color Navy = Color.FromArgb(0, 0, 128);
    public static readonly Color Green = Color.FromArgb(0, 128, 0);

    /// <summary>Тёмно-кровавый акцент: заголовки панелей, выделение в меню.</summary>
    public static readonly Color Blood = Color.FromArgb(96, 12, 12);

    /// <summary>Классические цвета цифр сапёра: 1 синий … 8 серый.</summary>
    public static readonly Color[] NumberColors =
    {
        Color.Black,                   // 0 — не рисуется
        Color.FromArgb(0, 0, 255),     // 1
        Color.FromArgb(0, 128, 0),     // 2
        Color.FromArgb(255, 0, 0),     // 3
        Color.FromArgb(0, 0, 128),     // 4
        Color.FromArgb(128, 0, 0),     // 5
        Color.FromArgb(0, 128, 128),   // 6
        Color.FromArgb(0, 0, 0),       // 7
        Color.FromArgb(128, 128, 128),// 8
    };

    public static readonly SolidBrush BgBrush = new(Bg);
    public static readonly SolidBrush BlackBrush = new(Color.Black);
    public static readonly SolidBrush WhiteBrush = new(Color.White);
    public static readonly SolidBrush ShadowBrush = new(Shadow);
    public static readonly SolidBrush NavyBrush = new(Navy);
    public static readonly SolidBrush GreenBrush = new(Green);
    public static readonly SolidBrush BloodBrush = new(Blood);

    public static readonly StringFormat SfCenter = new()
    {
        Alignment = StringAlignment.Center,
        LineAlignment = StringAlignment.Center,
    };

    public static readonly StringFormat SfLeftCenter = new()
    {
        Alignment = StringAlignment.Near,
        LineAlignment = StringAlignment.Center,
    };

    private static readonly Dictionary<(float size, bool bold), Font> _fonts = new();

    /// <summary>Шрифт в духе MS Sans Serif.</summary>
    public static Font Font(float size = 8.25f, bool bold = false)
    {
        if (_fonts.TryGetValue((size, bold), out var f)) return f;
        f = new Font("Microsoft Sans Serif", size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Point);
        _fonts[(size, bold)] = f;
        return f;
    }

    /// <summary>Выпуклая фаска: сверху и слева светлые, снизу и справа тёмные.</summary>
    public static void DrawRaised(Graphics g, RectangleF r, int t = 2)
    {
        using (var b = new SolidBrush(Light))
        {
            g.FillRectangle(b, r.X, r.Y, r.Width - t, t);
            g.FillRectangle(b, r.X, r.Y + t, t, r.Height - t);
        }
        using (var b = new SolidBrush(Shadow))
        {
            g.FillRectangle(b, r.X + t, r.Y + r.Height - t, r.Width - t, t);
            g.FillRectangle(b, r.X + r.Width - t, r.Y + t, t, r.Height - t);
        }
    }

    /// <summary>Вдавленная фаска — наоборот.</summary>
    public static void DrawSunken(Graphics g, RectangleF r, int t = 2)
    {
        using (var b = new SolidBrush(Shadow))
        {
            g.FillRectangle(b, r.X, r.Y, r.Width - t, t);
            g.FillRectangle(b, r.X, r.Y + t, t, r.Height - t);
        }
        using (var b = new SolidBrush(Light))
        {
            g.FillRectangle(b, r.X + t, r.Y + r.Height - t, r.Width - t, t);
            g.FillRectangle(b, r.X + r.Width - t, r.Y + t, t, r.Height - t);
        }
    }

    /// <summary>Кнопка Windows 98 с фаской и фокусом (пунктирная рамка).</summary>
    public static void DrawButton(Graphics g, RectangleF r, string text, bool pressed, bool focused, bool bruised = false)
    {
        g.FillRectangle(BgBrush, r);
        if (pressed) DrawSunken(g, r, 1);
        else DrawRaised(g, r, 2);
        if (bruised) DrawBruises(g, r, ((int)r.X * 31 + (int)r.Y * 17) ^ text.GetHashCode());

        var textRect = pressed ? new RectangleF(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2) : r;
        g.DrawString(text, Font(8.25f), BlackBrush, textRect, SfCenter);

        if (focused)
        {
            using var p = new Pen(Color.Black, 1) { DashStyle = DashStyle.Dot };
            g.DrawRectangle(p, r.X + 3, r.Y + 3, r.Width - 7, r.Height - 7);
        }
    }

    // ---- Кровоподтёки на кнопках (мрачный стиль меню и экрана смерти) ----

    private static readonly Color[] BruisePalette =
    {
        Color.FromArgb(96, 48, 96),   // лиловый
        Color.FromArgb(64, 72, 128),  // синяк
        Color.FromArgb(128, 32, 40),  // багровый
        Color.FromArgb(110, 96, 48),  // жёлто-бурый край
    };

    /// <summary>Несколько кровоподтёков по краям кнопки — центр с текстом остаётся чистым.</summary>
    public static void DrawBruises(Graphics g, RectangleF r, int seed)
    {
        var rnd = new Random(seed);
        for (int i = 0; i < 5; i++)
        {
            float t = (float)rnd.NextDouble();
            float cx, cy;
            switch (rnd.Next(4))
            {
                case 0: cx = r.Left + t * r.Width; cy = r.Top + 5 + rnd.Next(4); break;
                case 1: cx = r.Left + t * r.Width; cy = r.Bottom - 5 - rnd.Next(4); break;
                case 2: cx = r.Left + 5 + rnd.Next(5); cy = r.Top + t * r.Height; break;
                default: cx = r.Right - 5 - rnd.Next(5); cy = r.Top + t * r.Height; break;
            }
            BruiseBlot(g, cx, cy, 11 + rnd.Next(13), 7 + rnd.Next(9), BruisePalette[rnd.Next(BruisePalette.Length)]);
        }
    }

    /// <summary>Одно мягкое неровное пятно — размытый край через градиент по пути.</summary>
    private static void BruiseBlot(Graphics g, float cx, float cy, float rx, float ry, Color core)
    {
        var path = new GraphicsPath();
        path.AddEllipse(cx - rx, cy - ry, rx * 2, ry * 2);
        using (var brush = new PathGradientBrush(path)
        {
            CenterColor = Color.FromArgb(150, core),
            SurroundColors = new[] { Color.FromArgb(0, core) },
        })
        {
            g.FillPath(brush, path);
        }
        path.Dispose();
    }

    /// <summary>
    /// Слайдер громкости: тёмная вдавленная дорожка и выпуклый бегунок.
    /// pos — положение 0..1. r — вся зона слайдера высотой от 20px.
    /// </summary>
    public static void DrawSlider(Graphics g, RectangleF r, float pos, bool focused)
    {
        float cy = r.Y + r.Height / 2f;
        var track = new RectangleF(r.X, cy - 2, r.Width, 4);
        g.FillRectangle(ShadowBrush, track);
        g.DrawRectangle(new Pen(Shadow, 1), track.X + 0.5f, track.Y + 0.5f, track.Width - 1, track.Height - 1);

        float tx = r.X + Math.Clamp(pos, 0f, 1f) * (r.Width - 12);
        var thumb = new RectangleF(tx, cy - 8, 12, 16);
        g.FillRectangle(BgBrush, thumb);
        DrawRaised(g, thumb, 1);
        if (focused)
        {
            using var p = new Pen(Color.Black, 1) { DashStyle = DashStyle.Dot };
            g.DrawRectangle(p, thumb.X + 2, thumb.Y + 2, thumb.Width - 5, thumb.Height - 5);
        }
    }

    // ---- Семисегментные цифры (красные на чёрном, как в сапёре Win98) ----

    private static readonly byte[] SegDigits = { 63, 6, 91, 79, 102, 109, 125, 7, 127, 111 };

    public static void DrawCounter(Graphics g, RectangleF r, int value, int digits)
    {
        g.FillRectangle(BlackBrush, r);
        int max = (int)Math.Pow(10, digits) - 1;
        string s = Math.Clamp(value, 0, max).ToString(new string('0', digits));
        float dw = r.Width / digits;
        for (int i = 0; i < digits; i++)
            DrawDigit(g, r.X + i * dw, r.Y, dw, r.Height, s[i] - '0');
    }

    private static void DrawDigit(Graphics g, float x, float y, float w, float h, int d)
    {
        float t = Math.Max(2, w / 6f);
        float mid = h / 2f;
        byte seg = SegDigits[d];
        void Seg(float sx, float sy, float sw, float sh, int bit)
        {
            using var b = new SolidBrush((seg & bit) != 0 ? Color.FromArgb(255, 0, 0) : Color.FromArgb(32, 0, 0));
            g.FillRectangle(b, sx, sy, sw, sh);
        }
        Seg(x + t, y, w - 2 * t, t, 1);              // A
        Seg(x + w - t, y, t, mid, 2);                // B
        Seg(x + w - t, y + mid, t, mid, 4);          // C
        Seg(x + t, y + h - t, w - 2 * t, t, 8);      // D
        Seg(x, y + mid, t, mid, 16);                 // E
        Seg(x, y, t, mid, 32);                       // F
        Seg(x + t, y + mid - t / 2, w - 2 * t, t, 64); // G
    }

    // ---- Смайлик ----

    /// <summary>Радиокнопка Windows 98: кружок с точкой и подпись справа.</summary>
    public static void DrawRadioButton(Graphics g, RectangleF r, string text, bool isChecked, bool focused)
    {
        float d = 12;
        var circle = new RectangleF(r.X + 2, r.Y + (r.Height - d) / 2, d, d);
        g.FillEllipse(WhiteBrush, circle);
        using (var p = new Pen(Color.Black, 1.5f)) g.DrawEllipse(p, circle);
        if (isChecked)
        {
            var dot = new RectangleF(circle.X + 4, circle.Y + 4, d - 8, d - 8);
            g.FillEllipse(BlackBrush, dot);
        }
        g.DrawString(text, Font(8.25f), BlackBrush,
            new RectangleF(r.X + d + 6, r.Y, r.Width - d - 6, r.Height), SfLeftCenter);
        if (focused)
        {
            using var p = new Pen(Color.Black, 1) { DashStyle = DashStyle.Dot };
            g.DrawRectangle(p, r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1);
        }
    }

    /// <summary>Всплывающая подсказка Windows 98: жёлтый фон и тонкая рамка.</summary>
    public static void DrawTooltip(Graphics g, RectangleF r, IReadOnlyList<(string Text, bool Bold)> lines)
    {
        using (var b = new SolidBrush(Color.FromArgb(255, 255, 225)))
            g.FillRectangle(b, r);
        using var p = new Pen(Color.Black, 1);
        g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height);
        float y = r.Y + 4;
        foreach (var (text, bold) in lines)
        {
            g.DrawString(text, Font(8.25f, bold), BlackBrush, r.X + 5, y);
            y += 14;
        }
    }

    public enum Face { Smile, Oops, Sad, Cool }

    public static void DrawSmiley(Graphics g, RectangleF r, Face face)
    {
        g.FillRectangle(BgBrush, r);
        DrawRaised(g, r, 2);
        float d = Math.Min(r.Width, r.Height) - 10;
        float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
        using (var b = new SolidBrush(Color.FromArgb(255, 255, 0)))
            g.FillEllipse(b, cx - d / 2, cy - d / 2, d, d);
        using (var p = new Pen(Color.Black, 2))
            g.DrawEllipse(p, cx - d / 2, cy - d / 2, d, d);

        if (face == Face.Cool)
        {
            using var b = new SolidBrush(Color.Black);
            g.FillRectangle(b, cx - d * 0.34f, cy - d * 0.20f, d * 0.68f, d * 0.14f);
            g.FillRectangle(b, cx - d * 0.36f, cy - d * 0.16f, d * 0.22f, d * 0.22f);
            g.FillRectangle(b, cx + d * 0.14f, cy - d * 0.16f, d * 0.22f, d * 0.22f);
        }
        else
        {
            float eye = face == Face.Oops ? d * 0.15f : d * 0.10f;
            using var b = new SolidBrush(Color.Black);
            g.FillEllipse(b, cx - d * 0.24f - eye / 2, cy - d * 0.18f - eye / 2, eye, eye);
            g.FillEllipse(b, cx + d * 0.24f - eye / 2, cy - d * 0.18f - eye / 2, eye, eye);
        }

        using (var p = new Pen(Color.Black, 2))
        {
            float mw = d * 0.5f, mh = d * 0.28f;
            if (face == Face.Smile)
                g.DrawArc(p, cx - mw / 2, cy - mh / 2, mw, mh, 20, 140);
            else if (face == Face.Sad)
                g.DrawArc(p, cx - mw / 2, cy - mh, mw, mh, 200, 140);
            else if (face == Face.Oops)
            {
                using var bb = new SolidBrush(Color.Black);
                g.FillEllipse(bb, cx - d * 0.09f, cy + d * 0.04f, d * 0.18f, d * 0.24f);
            }
        }
    }

    // ---- Мина и флажок ----

    /// <summary>Чёрный шар с шипами и белым бликом.</summary>
    public static void DrawMine(Graphics g, RectangleF cell)
    {
        float u = Math.Min(cell.Width, cell.Height);
        float cx = cell.X + cell.Width / 2f, cy = cell.Y + cell.Height / 2f;
        float r = u * 0.28f;
        using (var p = new Pen(Color.Black, Math.Max(1, u * 0.09f)))
        {
            for (int i = 0; i < 4; i++)
            {
                double a = Math.PI * i / 4;
                float dx = (float)Math.Cos(a) * u * 0.46f, dy = (float)Math.Sin(a) * u * 0.46f;
                g.DrawLine(p, cx - dx, cy - dy, cx + dx, cy + dy);
            }
        }
        using (var b = new SolidBrush(Color.Black)) g.FillEllipse(b, cx - r, cy - r, r * 2, r * 2);
        using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, cx - r * 0.55f, cy - r * 0.55f, r * 0.4f, r * 0.4f);
    }

    /// <summary>Красный флажок на чёрной подставке.</summary>
    public static void DrawFlag(Graphics g, RectangleF cell)
    {
        float u = Math.Min(cell.Width, cell.Height);
        using (var b = new SolidBrush(Color.Black))
        {
            g.FillRectangle(b, cell.X + u * 0.30f, cell.Y + u * 0.16f, u * 0.08f, u * 0.60f);
            g.FillRectangle(b, cell.X + u * 0.18f, cell.Y + u * 0.74f, u * 0.56f, u * 0.10f);
        }
        using (var b = new SolidBrush(Color.Red))
            g.FillPolygon(b, new[]
            {
                new PointF(cell.X + u * 0.38f, cell.Y + u * 0.14f),
                new PointF(cell.X + u * 0.38f, cell.Y + u * 0.46f),
                new PointF(cell.X + u * 0.76f, cell.Y + u * 0.30f),
            });
    }
}
