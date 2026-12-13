using System.Drawing;
using Oversaper.Core.Model;
using Oversaper.View;
using Timer = System.Windows.Forms.Timer;

namespace Oversaper.Controller;

/// <summary>
/// Контроллер: связывает мышь, клавиатуру и таймер с методами модели,
/// после чего вызывает Invalidate(). Игровыми клавишами управляет,
/// только когда идёт игра (меню и панели — дело представления).
/// </summary>
public sealed class InputController
{
    private const double PanSpeed = 22; // клеток в секунду

    private readonly GameModel _model;
    private readonly GameForm _view;
    private readonly Timer _timer;
    private readonly HashSet<Keys> _held = new();
    private bool _panning;
    private Point _panLast;
    private DateTime _lastFrame = DateTime.UtcNow;

    /// <summary>Клетка под курсором (или null).</summary>
    public Cell? HoverCell { get; private set; }

    /// <summary>Зажата ли левая кнопка на поле (для «ой»-смайлика).</summary>
    public bool LeftDown { get; private set; }

    public InputController(GameModel model, GameForm view)
    {
        _model = model;
        _view = view;
        view.MouseDown += OnMouseDown;
        view.MouseUp += OnMouseUp;
        view.MouseMove += OnMouseMove;
        view.MouseWheel += OnMouseWheel;
        view.KeyDown += OnKeyDown;
        view.KeyUp += OnKeyUp;
        _timer = new Timer { Interval = 30 };
        _timer.Tick += OnTick;
        _timer.Start();
    }

    private Cell? CellAt(Point p)
    {
        var f = _view.FieldRect;
        if (f.Width <= 0 || !f.Contains(p)) return null;
        var (x, y) = _view.Camera.ScreenToCell(p.X - f.X, p.Y - f.Y, f.Width, f.Height);
        return new Cell(x, y);
    }

    private void OnMouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Middle)
        {
            _panning = true; // сдвиг поля зажатой средней кнопкой
            _panLast = e.Location;
            return;
        }
        if (!_view.IsGameInput(e.Location)) return;
        var c = CellAt(e.Location);
        if (c is null) return;
        if (e.Button == MouseButtons.Left)
        {
            LeftDown = true;
            if (_model.IsOpened(c.Value.X, c.Value.Y))
                _model.Chord(c.Value.X, c.Value.Y); // аккорд: цифра + флажки совпали — соседи открываются
            else
                _model.OpenCell(c.Value.X, c.Value.Y);
            _view.PlaySound("open");
        }
        else if (e.Button == MouseButtons.Right)
        {
            _model.ToggleFlag(c.Value.X, c.Value.Y);
            _view.PlaySound("click");
        }
        _view.Invalidate();
    }

    private void OnMouseUp(object? sender, MouseEventArgs e)
    {
        _panning = false;
        if (e.Button == MouseButtons.Left) LeftDown = false;
        _view.Invalidate();
    }

    private void OnMouseMove(object? sender, MouseEventArgs e)
    {
        var c = CellAt(e.Location);
        if (c != HoverCell)
        {
            HoverCell = c;
            _view.Invalidate();
        }

        bool spacePan = _held.Contains(Keys.Space); // Пробел + движение мыши
        if (_panning || spacePan)
        {
            float cs = _view.Camera.CellSize;
            _view.Camera.Pan(-(e.X - _panLast.X) / cs, -(e.Y - _panLast.Y) / cs);
            _view.Invalidate();
        }
        _panLast = e.Location;
    }

    private void OnMouseWheel(object? sender, MouseEventArgs e)
    {
        if (!_view.IsGameInput(e.Location)) return;
        var f = _view.FieldRect;
        _view.Camera.ZoomAt(e.X - f.X, e.Y - f.Y, e.Delta > 0 ? 1.25f : 0.8f, f.Width, f.Height);
        _view.Invalidate();
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (_view.CurrentScreen != GameForm.Screen.Playing || _view.HintsVisible) return;

        switch (e.KeyCode)
        {
            case Keys.Enter:
                if (HoverCell is { } h)
                {
                    if (_model.IsOpened(h.X, h.Y))
                        _model.Chord(h.X, h.Y);
                    else
                        _model.OpenCell(h.X, h.Y);
                    _view.PlaySound("open");
                }
                break;
            case Keys.F:
                if (HoverCell is { } h2)
                {
                    _model.ToggleFlag(h2.X, h2.Y);
                    _view.PlaySound("click");
                }
                break;
            case Keys.D1: UseItemAtCursor(0); break;
            case Keys.D2: UseItemAtCursor(1); break;
            case Keys.D3: UseItemAtCursor(2); break;
            case Keys.Oemplus:
            case Keys.Add:
                _view.Camera.ZoomCenter(1.25f, _view.FieldRect.Width, _view.FieldRect.Height);
                break;
            case Keys.OemMinus:
            case Keys.Subtract:
                _view.Camera.ZoomCenter(0.8f, _view.FieldRect.Width, _view.FieldRect.Height);
                break;
            default:
                _held.Add(e.KeyCode); // WASD, стрелки, Пробел
                break;
        }
        _view.Invalidate();
    }

    private void OnKeyUp(object? sender, KeyEventArgs e) => _held.Remove(e.KeyCode);

    /// <summary>Использовать предмет слота на клетке под курсором (или в центре экрана).</summary>
    public void UseItemAtCursor(int slot)
    {
        if (_view.CurrentScreen != GameForm.Screen.Playing) return;
        var target = HoverCell ?? CenterCell();
        _view.GetVisibleArea(out int ax, out int ay, out int aw, out int ah);
        if (!_model.UseItem(slot, target.X, target.Y, ax, ay, aw, ah))
            _view.Toast("Предмет сейчас не подходит");
        _view.Invalidate();
    }

    private Cell CenterCell()
    {
        var f = _view.FieldRect;
        var (x, y) = _view.Camera.ScreenToCell(f.Width / 2f, f.Height / 2f, f.Width, f.Height);
        return new Cell(x, y);
    }

    private void OnTick(object? sender, EventArgs e)
    {
        var now = DateTime.UtcNow;
        double dt = (now - _lastFrame).TotalSeconds;
        _lastFrame = now;
        if (dt <= 0 || dt > 0.5) dt = 0.03;

        _view.OnFrame(dt); // анимации представления

        if (_view.CurrentScreen == GameForm.Screen.Playing && _model.State == GameState.Playing)
        {
            _model.Tick(dt);
            if (_model.PendingCount > 0)
                _model.ProcessPendingOpens(400); // волна раскрытия — порциями за тик

            // сдвиг поля с клавиатуры
            double dx = 0, dy = 0;
            if (_held.Contains(Keys.A) || _held.Contains(Keys.Left)) dx -= 1;
            if (_held.Contains(Keys.D) || _held.Contains(Keys.Right)) dx += 1;
            if (_held.Contains(Keys.W) || _held.Contains(Keys.Up)) dy -= 1;
            if (_held.Contains(Keys.S) || _held.Contains(Keys.Down)) dy += 1;
            if (dx != 0 || dy != 0)
            {
                double k = dx != 0 && dy != 0 ? 0.7071 : 1;
                _view.Camera.Pan(dx * PanSpeed * dt * k, dy * PanSpeed * dt * k);
            }
        }
        _view.Invalidate();
    }
}
