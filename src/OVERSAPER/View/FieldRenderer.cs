using System.Drawing;
using System.Drawing.Drawing2D;
using Oversaper.Controller;
using Oversaper.Core.Model;

namespace Oversaper.View;

/// <summary>Анимации и всплывающие сообщения представления.</summary>
internal sealed class Effects
{
    public double Shake;   // тряска после взрыва
    public double Flash;   // красная вспышка
    public readonly List<(Cell Cell, double Age)> OpenFx = new(); // открытие клетки
    public readonly List<(Cell Cell, double Age)> ItemFx = new(); // применение предмета
    public readonly List<Toast> Toasts = new();

    public void OnFrame(double dt)
    {
        Shake = Math.Max(0, Shake - dt * 1.8);
        Flash = Math.Max(0, Flash - dt * 2.5);
        Age(OpenFx, dt, 0.22, 400);
        Age(ItemFx, dt, 0.9, 100);
        foreach (var t in Toasts) t.Life -= dt;
        Toasts.RemoveAll(t => t.Life <= 0);
    }

    private static void Age(List<(Cell Cell, double Age)> list, double dt, double limit, int cap)
    {
        for (int i = 0; i < list.Count; i++) list[i] = (list[i].Cell, list[i].Age + dt);
        list.RemoveAll(x => x.Age > limit);
        while (list.Count > cap) list.RemoveAt(0);
    }

    public void Clear()
    {
        Shake = Flash = 0;
        OpenFx.Clear();
        ItemFx.Clear();
        Toasts.Clear();
    }
}

internal sealed class Toast
{
    public string Text { get; }
    public double Life { get; set; }

    public Toast(string text, double life)
    {
        Text = text;
        Life = life;
    }
}

/// <summary>
/// Отрисовка бесконечного поля: рисуются только видимые клетки,
/// стиль — сапёр Windows 98 (выпуклые закрытые, плоские открытые).
/// </summary>
internal sealed class FieldRenderer
{
    private readonly Dictionary<int, Font> _numFonts = new();

    public void Draw(Graphics g, GameModel m, Camera cam, Rectangle rect, Effects fx,
        Cell? hover, float shakeX, float shakeY)
    {
        g.SetClip(rect);
        using (var b = new SolidBrush(Color.FromArgb(70, 68, 70))) g.FillRectangle(b, rect);
        g.TranslateTransform(shakeX, shakeY);

        float cs = cam.CellSize;
        int x0 = (int)Math.Floor(cam.CenterX - rect.Width / 2f / cs) - 1;
        int y0 = (int)Math.Floor(cam.CenterY - rect.Height / 2f / cs) - 1;
        int x1 = (int)Math.Ceiling(cam.CenterX + rect.Width / 2f / cs) + 1;
        int y1 = (int)Math.Ceiling(cam.CenterY + rect.Height / 2f / cs) + 1;

        var openFx = new Dictionary<Cell, double>();
        foreach (var (cell, age) in fx.OpenFx) openFx[cell] = age;
        var itemFx = new Dictionary<Cell, double>();
        foreach (var (cell, age) in fx.ItemFx) itemFx[cell] = age;
        bool seismo = m.SeismographActive;

        g.SmoothingMode = SmoothingMode.None; // пиксельный вид

        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                float px = rect.X + (float)((x - cam.CenterX) * cs + rect.Width / 2f);
                float py = rect.Y + (float)((y - cam.CenterY) * cs + rect.Height / 2f);
                var r = new RectangleF(px, py, cs, cs);
                var cell = new Cell(x, y);

                if (m.IsOpened(x, y))
                    DrawOpened(g, m, x, y, r, openFx);
                else
                    DrawClosed(g, m, x, y, r, seismo);

                // зелёная вспышка применения предмета
                if (itemFx.TryGetValue(cell, out double iAge))
                {
                    int a = (int)(180 * (1 - iAge / 0.9));
                    using var b = new SolidBrush(Color.FromArgb(Math.Max(0, a), 0, 200, 0));
                    g.FillRectangle(b, r);
                }
            }

        // подсветка клетки под курсором
        if (hover is { } h && cs >= 8)
        {
            float hx = rect.X + (float)((h.X - cam.CenterX) * cs + rect.Width / 2f);
            float hy = rect.Y + (float)((h.Y - cam.CenterY) * cs + rect.Height / 2f);
            using var p = new Pen(Color.Black, 1) { DashStyle = DashStyle.Dot };
            g.DrawRectangle(p, hx + 0.5f, hy + 0.5f, cs - 1, cs - 1);
        }

        g.ResetTransform();
        g.ResetClip();
    }

    private void DrawOpened(Graphics g, GameModel m, int x, int y, RectangleF r, Dictionary<Cell, double> openFx)
    {
        if (m.IsExplodedMine(x, y))
        {
            // клетка, на которой взорвались, заливается тёмной кровью
            using var b = new SolidBrush(Color.FromArgb(176, 20, 20));
            g.FillRectangle(b, r);
            if (r.Width >= 13) Win98.DrawMine(g, r);
            return;
        }

        g.FillRectangle(Win98.BgBrush, r);
        // плоская клетка с тонкой серой рамкой сверху и слева
        using (var p = new Pen(Win98.Shadow))
        {
            g.DrawLine(p, r.X, r.Y, r.Right - 1, r.Y);
            g.DrawLine(p, r.X, r.Y, r.X, r.Bottom - 1);
        }

        if (m.IsDefused(x, y))
        {
            // обезвреженная мина: чёрный шар с зелёным крестом
            if (r.Width >= 13)
            {
                Win98.DrawMine(g, r);
                using var p = new Pen(Color.FromArgb(0, 160, 0), Math.Max(2, r.Width / 8f));
                g.DrawLine(p, r.X + r.Width * 0.2f, r.Y + r.Height * 0.2f, r.Right - r.Width * 0.2f, r.Bottom - r.Height * 0.2f);
                g.DrawLine(p, r.Right - r.Width * 0.2f, r.Y + r.Height * 0.2f, r.X + r.Width * 0.2f, r.Bottom - r.Height * 0.2f);
            }
        }
        else
        {
            int n = m.AdjacentMines(x, y);
            if (n > 0 && r.Width >= 12)
                using (var b = new SolidBrush(Win98.NumberColors[n]))
                {
                    g.DrawString(n.ToString(), NumFont(r.Width), b, r, Win98.SfCenter);
                }
        }

        // анимация открытия: белая вспышка
        if (openFx.TryGetValue(new Cell(x, y), out double age) && age < 0.22)
        {
            int a = (int)(150 * (1 - age / 0.22));
            using var b = new SolidBrush(Color.FromArgb(Math.Max(0, a), 255, 255, 255));
            g.FillRectangle(b, r);
        }
    }

    private void DrawClosed(Graphics g, GameModel m, int x, int y, RectangleF r, bool seismo)
    {
        g.FillRectangle(Win98.BgBrush, r);
        Win98.DrawRaised(g, r, r.Width >= 20 ? 2 : 1);
        if (r.Width < 13) return; // при сильном отдалении без деталей

        if (m.IsFlagged(x, y))
        {
            Win98.DrawFlag(g, r);
            return;
        }
        if (m.IsRevealedMine(x, y))
        {
            Win98.DrawMine(g, r);
            using var p = new Pen(Color.FromArgb(255, 255, 0), 2); // жёлтая отметка сканера
            g.DrawRectangle(p, r.X + 2.5f, r.Y + 2.5f, r.Width - 5, r.Height - 5);
            return;
        }
        if (seismo)
        {
            // сейсмограф: подсветка клеток с большим числом мин рядом
            int risk = m.AdjacentMines(x, y);
            if (risk >= 4)
            {
                var color = risk >= 6 ? Color.FromArgb(255, 0, 0) : Color.FromArgb(255, 165, 0);
                using var b = new SolidBrush(Color.FromArgb(100, color));
                g.FillRectangle(b, r.X + 3, r.Y + 3, r.Width - 6, r.Height - 6);
            }
        }
    }

    private Font NumFont(float cellSize)
    {
        int px = Math.Max(8, (int)Math.Round(cellSize * 0.6));
        if (_numFonts.TryGetValue(px, out var f)) return f;
        f = new Font("Microsoft Sans Serif", px, FontStyle.Bold, GraphicsUnit.Pixel);
        _numFonts[px] = f;
        return f;
    }
}
