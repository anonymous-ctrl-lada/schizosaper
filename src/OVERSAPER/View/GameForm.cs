using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using Oversaper.Controller;
using Oversaper.Core.Model;

namespace Oversaper.View;

/// <summary>
/// Представление: только рисует состояние модели.
/// Двойная буферизация включена; строка меню, экраны (меню, выбор предметов,
/// пауза, финал, подсказки) и всплывающие подсказки рисуются кодом
/// в стиле Windows 98 — без стандартных контролов.
/// </summary>
public sealed class GameForm : Form
{
    public enum Screen { MainMenu, ItemSelect, Help, Settings, Statistics, Playing, Paused, GameOver }

    private sealed record UiButton(Rectangle Rect, string Title, Action Action);

    private sealed record UiSlider(Rectangle Rect, Func<int> Get, Action<int> Set);

    private sealed class MenuItemDef
    {
        public readonly string Title;
        public readonly List<MenuEntryDef> Entries;
        public MenuItemDef(string title, List<MenuEntryDef> entries) { Title = title; Entries = entries; }
    }

    private sealed class MenuEntryDef
    {
        public readonly string Title;
        public readonly Action? Action;
        public readonly string? Shortcut;
        public readonly bool Separator;

        private MenuEntryDef(string title, Action? action, string? shortcut, bool separator)
        {
            Title = title;
            Action = action;
            Shortcut = shortcut;
            Separator = separator;
        }

        public static MenuEntryDef Item(string title, Action? action, string? shortcut = null)
            => new(title, action, shortcut, false);

        public static MenuEntryDef Sep => new("", null, null, true);
    }

    /// <summary>Высота строки меню Windows 98.</summary>
    public const int MenuBarHeight = 28;

    private const int HudHeight = 84;

    private readonly GameModel _model;
    private readonly HighScoreStore _store;
    private readonly SoundFx _sound = new();
    private readonly MusicPlayer _music = new();
    private readonly Effects _fx = new();
    private readonly FieldRenderer _field = new();
    private readonly HudRenderer _hud = new();
    private readonly List<UiButton> _buttons = new();
    private readonly List<UiSlider> _sliders = new();
    private int _dragSlider = -1; // индекс слайдера, который тащат мышью
    private readonly List<ItemType> _chosen;
    private readonly List<MenuItemDef> _menus;

    private Screen _screen = Screen.MainMenu;
    private int _buttonFocus;
    private Rectangle _fieldRect;
    private bool _hintsVisible;
    private bool _lastNewBest;
    private DifficultyLevel _difficulty = DifficultyLevel.Pro;
    private Point _mousePos;

    // ---- состояние меню ----
    private readonly List<Rectangle> _menuBarRects = new();
    private readonly List<Rectangle> _entryRects = new();
    private Rectangle _dropDownBounds;
    private int _openMenu = -1;
    private int _hoverTop = -1;
    private int _hoverEntry = -1;
    private int _keyEntry = -1;
    private bool _tooltipOn;

    internal Camera Camera { get; } = new();
    internal InputController Input { get; }
    internal Screen CurrentScreen => _screen;
    internal bool HintsVisible => _hintsVisible;
    internal Rectangle FieldRect => _fieldRect;

    public GameForm(GameModel model, HighScoreStore store)
    {
        _model = model;
        _store = store;
        _chosen = new List<ItemType>(ItemCatalog.DefaultItems);
        _difficulty = (DifficultyLevel)Math.Clamp(store.Record.Difficulty, 0, 3);
        ClampChosen(); // лимит предметов зависит от сложности
        _menus = BuildMenus();

        Text = "OVERSAPER";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1024, 720);
        MinimumSize = new Size(800, 600);
        BackColor = Win98.Bg;
        DoubleBuffered = true;
        KeyPreview = true;
        Icon = AppIcon; // иконка окна из встроенных ресурсов

        Input = new InputController(model, this);

        // реакция представления на события модели
        _model.CellOpened += c => { if (_fx.OpenFx.Count < 400) _fx.OpenFx.Add((c, 0.0)); };
        _model.MineExploded += OnMineExploded;
        _model.ItemApplied += (type, target) => { _sound.Play("item"); _fx.ItemFx.Add((target, 0.0)); };
        _model.ItemGranted += OnItemGranted;
        _model.StreakChargeGranted += t => Toast($"+1 заряд: {ItemCatalog.Name(t)}");
        _model.GameEnded += OnGameEnded;

        ApplyAudioSettings(); // музыка и звуки по сохранённым настройкам
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _music.Stop();
        base.OnFormClosing(e);
    }

    // ===================== Определение меню =====================

    private List<MenuItemDef> BuildMenus() => new()
    {
        new MenuItemDef("Игра", new()
        {
            MenuEntryDef.Item("Новая игра", () => StartGame(null), "Ctrl+N"),
            MenuEntryDef.Item("Новая игра с сидом…", StartSeededGame),
            MenuEntryDef.Sep,
            MenuEntryDef.Item("Пауза", TogglePause, "Esc"),
            MenuEntryDef.Item("Выйти в меню…", ExitToMenuWithConfirm),
            MenuEntryDef.Sep,
            MenuEntryDef.Item("Настройки…", () => ShowScreen(Screen.Settings)),
            MenuEntryDef.Sep,
            MenuEntryDef.Item("Выход", Close),
        }),
        new MenuItemDef("Предметы", new()
        {
            MenuEntryDef.Item("Выбор предметов…", () => ShowScreen(Screen.ItemSelect)),
        }),
        new MenuItemDef("Справка", new()
        {
            MenuEntryDef.Item("Управление", () => ShowScreen(Screen.Help)),
            MenuEntryDef.Item("Статистика", () => ShowScreen(Screen.Statistics)),
            MenuEntryDef.Item("О программе", ShowAbout),
        }),
    };

    // ===================== Смена экранов и забег =====================

    internal void ShowScreen(Screen s)
    {
        _screen = s;
        _buttonFocus = 0;
        UpdateMusic(); // на экране смерти — свой трек, на остальных — общий
        Invalidate();
    }

    internal void StartGame(int? seed)
    {
        ClampChosen();
        _model.StartNewGame(seed, _chosen, _difficulty);
        Camera.CenterOnStart();
        _fx.Clear();
        _hintsVisible = !_store.Record.HintsShown;
        ShowScreen(Screen.Playing);
        _sound.Play("click");
        Toast($"Уровень: {DifficultyCatalog.Name(_difficulty)} · Предметов: {_model.Items.Count}");
    }

    private void StartSeededGame()
    {
        using var prompt = new PromptForm("Новая игра с сидом", "Сид (целое число):");
        if (prompt.ShowDialog(this) == DialogResult.OK && int.TryParse(prompt.Value, out int seed))
            StartGame(seed);
    }

    internal void TogglePause()
    {
        if (_screen == Screen.Playing) { _model.Pause(); ShowScreen(Screen.Paused); }
        else if (_screen == Screen.Paused) { _model.Resume(); ShowScreen(Screen.Playing); }
    }

    private void CloseHints()
    {
        _hintsVisible = false;
        var rec = _store.Record;
        rec.HintsShown = true;
        SaveSettings();
        Invalidate();
    }

    private void SetDifficulty(DifficultyLevel level)
    {
        _difficulty = level;
        int removed = ClampChosen(); // сложнее — меньше предметов
        if (removed > 0)
            Toast($"Уровень «{DifficultyCatalog.Name(level)}»: лимит {MaxItems}, лишние убраны из набора");
        _sound.Play("click");
        _store.Record.Difficulty = (int)level;
        SaveSettings();
        Invalidate();
    }

    // ---- Настройки: музыка и звуки ----

    private void ToggleMusicSetting()
    {
        _store.Record.MusicOn = !_store.Record.MusicOn;
        ApplyAudioSettings();
        SaveSettings();
        _sound.Play("click");
        Invalidate();
    }

    private void ToggleSoundsSetting()
    {
        _store.Record.SoundsOn = !_store.Record.SoundsOn;
        ApplyAudioSettings();
        SaveSettings();
        _sound.Play("click");
        Invalidate();
    }

    /// <summary>Применяет сохранённые настройки звука к плееру и эффектам.</summary>
    private void ApplyAudioSettings()
    {
        _music.Enabled = _store.Record.MusicOn;
        _sound.Enabled = _store.Record.SoundsOn;
        _music.VolumePercent = _store.Record.MusicVolume;
        _sound.VolumePercent = _store.Record.SoundsVolume;
        if (_music.Enabled) UpdateMusic();
        else _music.Stop();
    }

    /// <summary>Трек для текущего экрана: смерть — свой, остальное — общий (меню и игра).</summary>
    private void UpdateMusic() => _music.Play(
        _screen == Screen.GameOver ? MusicPlayer.Track.Death : MusicPlayer.Track.Menu);

    /// <summary>Сохраняет настройки, не теряя ни одного поля.</summary>
    private void SaveSettings()
    {
        var rec = _store.Record;
        _store.Save(new HighScoreRecord
        {
            BestScore = rec.BestScore,
            HintsShown = rec.HintsShown,
            Difficulty = (int)_difficulty,
            MusicOn = rec.MusicOn,
            SoundsOn = rec.SoundsOn,
            MusicVolume = rec.MusicVolume,
            SoundsVolume = rec.SoundsVolume,
        });
    }

    private void ShowAbout()
    {
        MessageBox.Show(this,
            "OVERSAPER v1.6 — учебная 2D-игра «бесконечный сапёр».\n\n" +
            "Windows Forms, .NET 8, MVC.\n" +
            "Плотность мин (как в классическом сапёре):\n" +
            "Нуб ~12% · Про ~16% · Хакер ~21% · Бог 25%.\n" +
            "Предметов в забеге: Нуб 3 · Про 2 · Хакер 1 · Бог 0.\n" +
            "Демо-режим для защиты проекта: F1 — неуязвимость.",
            "О программе", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    // ===================== События модели =====================

    private void OnMineExploded(Cell cell, bool lifeLost, bool shielded)
    {
        _fx.Shake = 1;
        _fx.Flash = shielded ? 0.35 : 0.8;
        if (shielded)
        {
            _sound.Play("item");
            Toast("Щит погасил взрыв");
        }
        else if (lifeLost)
        {
            _sound.Play("boom");
            Toast($"Мина! Осталось жизней: {_model.Lives}");
        }
        else
        {
            _sound.Play("boom");
            Toast("Демо-режим: взрыв без потерь");
        }
    }

    private void OnItemGranted(ItemType type, ItemSource source)
    {
        _sound.Play("pickup");
        Toast(source switch
        {
            ItemSource.Crate => "Найден предмет: " + ItemCatalog.Name(type),
            ItemSource.Streak => "За серию: " + ItemCatalog.Name(type),
            _ => "Ящик с припасами: +15 очков",
        });
    }

    private void OnGameEnded(int score, int distance, bool newBest)
    {
        _lastNewBest = newBest;
        _sound.Play("over");
        ShowScreen(Screen.GameOver);
    }

    // ===================== Отрисовка =====================

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.TextRenderingHint = TextRenderingHint.SingleBitPerPixel; // без сглаживания
        g.Clear(Win98.Bg);
        _buttons.Clear();
        _sliders.Clear();
        _menuBarRects.Clear();

        DrawMenuBar(g);

        var area = new Rectangle(0, MenuBarHeight, ClientSize.Width, ClientSize.Height - MenuBarHeight);
        switch (_screen)
        {
            case Screen.MainMenu: DrawMainMenu(g, area); break;
            case Screen.ItemSelect: DrawItemSelect(g, area); break;
            case Screen.Help: DrawHelp(g, area); break;
            case Screen.Settings: DrawSettings(g, area); break;
            case Screen.Statistics: DrawStatistics(g, area); break;
            default: DrawGameScreen(g, area); break;
        }
        if (_openMenu >= 0)
            DrawDropDown(g); // выпадающее меню поверх всего, иначе его закрывает поле
        DrawToasts(g);
        DrawTooltip(g);
        base.OnPaint(e);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        Invalidate();
    }

    // ===================== Строка меню Windows 98 =====================

    private void DrawMenuBar(Graphics g)
    {
        g.FillRectangle(Win98.BgBrush, 0, 0, ClientSize.Width, MenuBarHeight);
        using (var p = new Pen(Win98.Shadow))
            g.DrawLine(p, 0, MenuBarHeight - 1, ClientSize.Width, MenuBarHeight - 1);

        var font = Win98.Font(9f);
        int x = 10;
        for (int i = 0; i < _menus.Count; i++)
        {
            var size = g.MeasureString(_menus[i].Title, font);
            var r = new Rectangle(x, 4, (int)size.Width + 22, 20);
            bool active = i == _openMenu || (i == _hoverTop && _openMenu >= 0);
            if (active)
            {
                g.FillRectangle(Win98.BloodBrush, r); // кровавый акцент вместо синего
                g.DrawString(_menus[i].Title, font, Win98.WhiteBrush, r, Win98.SfCenter);
            }
            else
            {
                g.DrawString(_menus[i].Title, font, Win98.BlackBrush, r, Win98.SfCenter);
            }
            _menuBarRects.Add(r);
            x += r.Width + 6;
        }
    }

    private void DrawDropDown(Graphics g)
    {
        var menu = _menus[_openMenu];
        var font = Win98.Font(9f);
        int width = 170;
        foreach (var entry in menu.Entries)
            if (!entry.Separator)
                width = Math.Max(width, (int)g.MeasureString(entry.Title, font).Width +
                    (entry.Shortcut is null ? 44 : 110));
        int height = menu.Entries.Count * 26 + 8;

        var r = new Rectangle(_menuBarRects[_openMenu].X, MenuBarHeight, width, height);
        _dropDownBounds = r;
        g.FillRectangle(Win98.BgBrush, r);
        Win98.DrawRaised(g, r, 1);
        _entryRects.Clear();

        int highlight = _hoverEntry >= 0 ? _hoverEntry : _keyEntry;
        int y = r.Y + 4;
        for (int i = 0; i < menu.Entries.Count; i++)
        {
            var entry = menu.Entries[i];
            if (entry.Separator)
            {
                using (var p = new Pen(Win98.Shadow)) g.DrawLine(p, r.X + 3, y + 12, r.Right - 3, y + 12);
                using (var p = new Pen(Win98.Light)) g.DrawLine(p, r.X + 3, y + 13, r.Right - 3, y + 13);
                _entryRects.Add(Rectangle.Empty);
                y += 26;
                continue;
            }
            var er = new Rectangle(r.X + 2, y, width - 4, 24);
            if (i == highlight)
            {
                g.FillRectangle(Win98.BloodBrush, er);
                g.DrawString(entry.Title, font, Win98.WhiteBrush, er.X + 12, er.Y + 4);
            }
            else
            {
                g.DrawString(entry.Title, font, Win98.BlackBrush, er.X + 12, er.Y + 4);
            }
            if (entry.Shortcut is not null)
                g.DrawString(entry.Shortcut, font, Win98.ShadowBrush,
                    new Rectangle(er.X, er.Y + 4, er.Width - 12, 18),
                    new StringFormat { Alignment = StringAlignment.Far });
            _entryRects.Add(er);
            y += 26;
        }
    }

    private void OpenMenu(int index, bool byKeyboard)
    {
        _openMenu = index;
        _hoverEntry = -1;
        _keyEntry = byKeyboard ? NextEntry(index, -1) : -1;
        Invalidate();
    }

    private void CloseMenu()
    {
        _openMenu = -1;
        _hoverEntry = -1;
        _keyEntry = -1;
        Invalidate();
    }

    private int NextEntry(int menu, int from) => StepEntry(menu, from, +1);
    private int PrevEntry(int menu, int from) => StepEntry(menu, from, -1);

    private int StepEntry(int menu, int from, int dir)
    {
        var entries = _menus[menu].Entries;
        for (int step = 1; step <= entries.Count; step++)
        {
            int i = ((from + dir * step) % entries.Count + entries.Count) % entries.Count;
            if (!entries[i].Separator) return i;
        }
        return -1;
    }

    // ===================== Экран игры =====================

    private void DrawGameScreen(Graphics g, Rectangle area)
    {
        var hudRect = new Rectangle(area.X, area.Y, area.Width, HudHeight);
        _fieldRect = new Rectangle(area.X, area.Y + HudHeight, area.Width, area.Height - HudHeight);

        // тряска после взрыва
        float sx = 0, sy = 0;
        if (_fx.Shake > 0.01)
        {
            sx = (float)(Random.Shared.NextDouble() * 2 - 1) * 7 * (float)_fx.Shake;
            sy = (float)(Random.Shared.NextDouble() * 2 - 1) * 7 * (float)_fx.Shake;
        }

        _field.Draw(g, _model, Camera, _fieldRect, _fx, Input.HoverCell, sx, sy);
        _hud.Draw(g, _model, hudRect, CurrentFace, Camera);

        // красная вспышка взрыва
        if (_fx.Flash > 0)
            using (var b = new SolidBrush(Color.FromArgb((int)(110 * _fx.Flash), 255, 0, 0)))
                g.FillRectangle(b, _fieldRect);

        if (_hintsVisible && _screen == Screen.Playing) DrawHints(g, _fieldRect);
        if (_screen == Screen.Paused) DrawPausePanel(g, area);
        if (_screen == Screen.GameOver) DrawGameOverPanel(g, area);
    }

    private Win98.Face CurrentFace => _model.State == GameState.GameOver
        ? Win98.Face.Sad
        : (Input.LeftDown && _screen == Screen.Playing ? Win98.Face.Oops
            : (_model.Invulnerable ? Win98.Face.Cool : Win98.Face.Smile));

    // ===================== Главное меню =====================

    private void DrawMainMenu(Graphics g, Rectangle area)
    {
        // мрачное меню: чёрный фон, обложка — часть фона (без рамки, края растворяются в черноте)
        using (var black = new SolidBrush(Color.Black)) g.FillRectangle(black, area);

        float y = area.Y + 8;
        if (CoverImage is { } img)
        {
            float maxW = Math.Min(area.Width - 24, 780);
            float maxH = area.Height - 316; // снизу — статистика и кнопки
            float scale = Math.Min(maxW / img.Width, maxH / img.Height);
            if (scale > 0)
            {
                float w = img.Width * scale, h = img.Height * scale;
                g.DrawImage(img, area.X + (area.Width - w) / 2f, y, w, h);
                y += h + 10;
            }
        }

        var names = new (string Title, Action Action)[]
        {
            ("Играть", () => ShowScreen(Screen.ItemSelect)),
            ("Статистика", () => ShowScreen(Screen.Statistics)),
            ("Управление", () => ShowScreen(Screen.Help)),
            ("Настройки", () => ShowScreen(Screen.Settings)),
            ("Выход", Close),
        };
        foreach (var (title, action) in names)
        {
            AddButton(g, new Rectangle(area.Width / 2 - 140, (int)y, 280, 38), title, action, bruised: true);
            y += 48;
        }
    }

    /// <summary>Обложка из ресурсов сборки (грузится один раз).</summary>
    private static Bitmap? _coverImage;

    private static Bitmap? CoverImage => LoadArt("cover.png", ref _coverImage);

    /// <summary>Арт экрана смерти из ресурсов сборки.</summary>
    private static Bitmap? _deathImage;

    private static Bitmap? DeathImage => LoadArt("death.png", ref _deathImage);

    /// <summary>Иконка окна из ресурсов сборки (грузится один раз).</summary>
    private static Icon? _appIcon;

    private static Icon? AppIcon
    {
        get
        {
            if (_appIcon is not null) return _appIcon;
            try
            {
                var asm = typeof(GameForm).Assembly;
                var name = Array.Find(asm.GetManifestResourceNames(), n => n.EndsWith("oversaper.ico"));
                if (name is null) return null;
                using var s = asm.GetManifestResourceStream(name);
                if (s is null) return null;
                _appIcon = new Icon(s);
            }
            catch { return null; } // без иконки игра всё равно запустится
            return _appIcon;
        }
    }

    private static Bitmap? LoadArt(string suffix, ref Bitmap? cache)
    {
        if (cache is not null) return cache;
        var asm = typeof(GameForm).Assembly;
        var name = Array.Find(asm.GetManifestResourceNames(), n => n.EndsWith(suffix));
        if (name is null) return null;
        using var s = asm.GetManifestResourceStream(name);
        if (s is null) return null;
        cache = new Bitmap(s);
        return cache;
    }

    // ===================== Экран подготовки к забегу =====================

    private void DrawItemSelect(Graphics g, Rectangle area)
    {
        int cardGap = 8;
        int cardW = Math.Min(280, Math.Max(190, (area.Width - 76) / 3));
        // фиксированные строки: шапка, плотность (радио + описание), наборы, набор, кнопки
        int fixedRows = 62 + 52 + 40 + 54 + 46;
        int cardH = Math.Clamp((area.Height - fixedRows - cardGap) / 2, 90, 150);
        int shift = Math.Max(0, (area.Height - (fixedRows + 2 * cardH + cardGap)) / 3);
        int startX = Math.Max(16, area.Width / 2 - (3 * cardW + 2 * cardGap) / 2);

        g.DrawString("Подготовка к забегу", Win98.Font(15, true), Win98.BlackBrush,
            new RectangleF(0, area.Y + 4 + shift, area.Width, 32), Win98.SfCenter);
        g.DrawString(MaxItems == 0
                ? "Уровень «Бог» — этот забег совсем без предметов"
                : $"Выберите до {MaxItems} предмета(ов) — или снимите все, чтобы играть без предметов",
            Win98.Font(9f), Win98.BlackBrush,
            new RectangleF(0, area.Y + 40 + shift, area.Width, 18), Win98.SfCenter);

        int y1 = area.Y + 62 + shift;
        for (int i = 0; i < ItemCatalog.All.Count; i++)
            DrawItemCard(g, i, new Rectangle(
                startX + (i % 3) * (cardW + cardGap),
                y1 + (i / 3) * (cardH + cardGap), cardW, cardH), cardH);

        // плотность мин: Нуб → Про → Хакер → Бог (как в классическом сапёре)
        int y2 = y1 + 2 * cardH + cardGap + 10;
        g.DrawString("Плотность мин:", Win98.Font(9f, true), Win98.BlackBrush,
            new Rectangle(startX, y2, 104, 26), Win98.SfLeftCenter);
        int rx = startX + 110;
        for (int i = 0; i < DifficultyCatalog.All.Count; i++)
        {
            var info = DifficultyCatalog.All[i];
            var r = new Rectangle(rx, y2, 116, 26);
            Win98.DrawRadioButton(g, r, $"{info.Name} — {DifficultyCatalog.PercentText(info.Level)}",
                _difficulty == info.Level, _buttons.Count == _buttonFocus);
            _buttons.Add(new UiButton(r, info.Name, () => SetDifficulty(info.Level)));
            rx += 118;
        }
        g.DrawString(DifficultyCatalog.Get(_difficulty).Description,
            Win98.Font(8.25f), Win98.ShadowBrush,
            new Rectangle(startX + 110, y2 + 28, 560, 16), Win98.SfLeftCenter);

        // готовые наборы
        int y3 = y2 + 52;
        g.DrawString("Наборы:", Win98.Font(8.25f, true), Win98.BlackBrush,
            new Rectangle(startX, y3, 58, 30), Win98.SfLeftCenter);
        int px = startX + 64;
        foreach (var (name, set) in ItemCatalog.Presets)
        {
            var r = new Rectangle(px, y3, 118, 30);
            AddButton(g, r, name, () =>
            {
                _chosen.Clear();
                foreach (var t in set)
                    if (_chosen.Count < MaxItems)
                        _chosen.Add(t);
                if (set.Length > _chosen.Count)
                    Toast(MaxItems == 0
                        ? "Уровень «Бог» — играем без предметов"
                        : $"Уровень «{DifficultyCatalog.Name(_difficulty)}»: набор урезан до {MaxItems}");
                _sound.Play("click");
                Invalidate();
            });
            px += 126;
        }

        // текущий набор
        int y4 = y3 + 40;
        g.DrawString($"Набор ({_chosen.Count}/{MaxItems}):", Win98.Font(8.25f, true), Win98.BlackBrush,
            new Rectangle(startX, y4, 52, 44), Win98.SfLeftCenter);
        if (MaxItems == 0)
        {
            g.DrawString("— на этом уровне предметов нет —", Win98.Font(9f), Win98.ShadowBrush,
                new Rectangle(startX + 60, y4, 260, 44), Win98.SfLeftCenter);
        }
        else
        {
            for (int i = 0; i < MaxItems; i++)
            {
                var r = new Rectangle(startX + 56 + i * 52, y4, 46, 44);
                Win98.DrawSunken(g, r, 2);
                if (i < _chosen.Count)
                {
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.DrawImage(ItemIcons.Get(_chosen[i]), r.X + 7, r.Y + 6, 32, 32);
                    g.InterpolationMode = InterpolationMode.Default;
                }
                else
                    g.DrawString("—", Win98.Font(12), Win98.ShadowBrush, r, Win98.SfCenter);
            }
        }

        // нижние кнопки
        int y5 = y4 + 54;
        AddButton(g, new Rectangle(area.Width / 2 - 225, y5, 210, 36), "Назад", () => ShowScreen(Screen.MainMenu));
        AddButton(g, new Rectangle(area.Width / 2 + 15, y5, 210, 36), "Играть!", () => StartGame(null));
    }

    private void DrawItemCard(Graphics g, int index, Rectangle r, int cardH)
    {
        var info = ItemCatalog.All[index];
        bool chosen = _chosen.Contains(info.Type);

        g.FillRectangle(Win98.BgBrush, r);
        Win98.DrawRaised(g, r, 2);
        if (chosen)
            using (var p = new Pen(Win98.Blood, 3))
                g.DrawRectangle(p, r.X + 1.5f, r.Y + 1.5f, r.Width - 3, r.Height - 3);

        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.DrawImage(ItemIcons.Get(info.Type), r.X + 10, r.Y + 10, 40, 40);
        g.InterpolationMode = InterpolationMode.Default;

        g.DrawString(info.Name, Win98.Font(10f, true), Win98.BlackBrush,
            new Rectangle(r.X + 58, r.Y + 10, r.Width - 66, 20), Win98.SfLeftCenter);
        g.DrawString(ItemCatalog.ChargesText(info.Type, info.Charges), Win98.Font(8.25f), Win98.ShadowBrush,
            new Rectangle(r.X + 58, r.Y + 32, r.Width - 66, 16), Win98.SfLeftCenter);

        int maxLines = Math.Max(1, Math.Min(4, (cardH - 62) / 14));
        float y = r.Y + 58;
        foreach (var line in WrapText(g, info.Description, Win98.Font(8.25f), r.Width - 20).Take(maxLines))
        {
            g.DrawString(line, Win98.Font(8.25f), Win98.BlackBrush, r.X + 10, y);
            y += 14;
        }
        if (chosen && cardH >= 128)
            g.DrawString("✓ в наборе", Win98.Font(8.25f, true), Win98.GreenBrush,
                r.X + 10, r.Bottom - 18);

        _buttons.Add(new UiButton(r, info.Name, () => { ToggleChosen(info.Type); Invalidate(); }));
    }

    private void ToggleChosen(ItemType type)
    {
        if (_chosen.Contains(type)) _chosen.Remove(type);
        else if (_chosen.Count >= MaxItems)
            Toast(MaxItems == 0
                ? "Уровень «Бог» — играем без предметов"
                : $"На уровне «{DifficultyCatalog.Name(_difficulty)}» доступно предметов: {MaxItems}");
        else _chosen.Add(type);
        _sound.Play("click");
    }

    /// <summary>Лимит предметов текущего уровня сложности.</summary>
    private int MaxItems => DifficultyCatalog.MaxItems(_difficulty);

    /// <summary>Урезает набор до лимита уровня. Возвращает, сколько предметов убрано.</summary>
    private int ClampChosen()
    {
        int max = DifficultyCatalog.MaxItems(_difficulty);
        int removed = Math.Max(0, _chosen.Count - max);
        if (removed > 0) _chosen.RemoveRange(max, removed);
        return removed;
    }

    // ===================== Экран управления =====================

    private static readonly string[] ControlLines =
    {
        "Левая кнопка мыши — открыть клетку",
        "Правая кнопка мыши — флажок",
        "Колесо мыши — приближение и отдаление",
        "Средняя кнопка или Пробел + движение мыши — сдвиг поля",
        "WASD / стрелки — сдвиг поля",
        "Enter — открыть клетку под курсором",
        "F — флажок на клетке под курсором",
        "1–3 — использовать предмет из слота",
        "+ / − — масштаб",
        "Esc — пауза",
        "F1 — демо-режим (неуязвимость)",
    };

    private void DrawHelp(Graphics g, Rectangle area)
    {
        g.DrawString("Управление", Win98.Font(16, true), Win98.BlackBrush,
            new RectangleF(0, area.Y + 28, area.Width, 34), Win98.SfCenter);

        int colW = Math.Min(440, (area.Width - 48) / 2);
        int leftX = area.Width / 2 - colW - 12;
        int rightX = area.Width / 2 + 12;

        float y = area.Y + 84;
        foreach (var line in ControlLines)
        {
            g.DrawString(line, Win98.Font(9.5f), Win98.BlackBrush, leftX, y);
            y += 24;
        }

        g.DrawString("Правила", Win98.Font(11f, true), Win98.BlackBrush, leftX, y + 16);
        string rules =
            "У вас 3 жизни. Мина отнимает одну жизнь и помечается на поле,\n" +
            "игра продолжается. Очки — за открытые клетки, правильные\n" +
            "флажки и серии без ошибок. Ящики на поле дают дополнительные\n" +
            "предметы. Плотность мин — как в классическом сапёре:\n" +
            "Нуб ~12%, Про ~16%, Хакер ~21%, Бог 25%. Игра заканчивается,\n" +
            "когда жизни кончатся.";
        g.DrawString(rules, Win98.Font(9.5f), Win98.BlackBrush, leftX, y + 40);

        g.DrawString("Предметы", Win98.Font(11f, true), Win98.BlackBrush, rightX, area.Y + 84);
        float iy = area.Y + 112;
        foreach (var item in ItemCatalog.All)
        {
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.DrawImage(ItemIcons.Get(item.Type), rightX, iy, 28, 28);
            g.InterpolationMode = InterpolationMode.Default;
            g.DrawString($"{item.Name} — {item.Description}", Win98.Font(9f), Win98.BlackBrush, rightX + 36, iy + 2);
            iy += 40;
        }

        AddButton(g, new Rectangle(rightX, area.Bottom - 60, 200, 36), "Назад", () => ShowScreen(Screen.MainMenu));
    }

    // ===================== Пауза и финал =====================

    /// <summary>
    /// Выход в меню во время забега: прогресс текущей игры будет потерян,
    /// поэтому сначала спрашиваем подтверждение.
    /// </summary>
    private void ConfirmExitToMenu()
    {
        var result = MessageBox.Show(this,
            "Выйти в меню? Прогресс текущей игры будет потерян.",
            "Выход в меню", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (result == DialogResult.Yes)
            ShowScreen(Screen.MainMenu);
    }

    /// <summary>Пункт меню «Выйти в меню»: с подтверждением во время игры, сразу — из экранов паузы/смерти.</summary>
    private void ExitToMenuWithConfirm()
    {
        if (_screen is Screen.Playing or Screen.Paused) ConfirmExitToMenu();
        else ShowScreen(Screen.MainMenu);
    }

    private void DrawPausePanel(Graphics g, Rectangle area)
    {
        using (var b = new SolidBrush(Color.FromArgb(90, 0, 0, 0))) g.FillRectangle(b, area);
        var r = new Rectangle(area.Width / 2 - 150, area.Y + (area.Height - 300) / 2, 300, 300);
        DrawPanel(g, r, "Пауза");

        var items = new (string Title, Action Action)[]
        {
            ("Продолжить", TogglePause),
            ("Заново", () => StartGame(null)),
            ("В меню", ConfirmExitToMenu),
            ("Выход", Close),
        };
        int y = r.Y + 50;
        foreach (var (title, action) in items)
        {
            AddButton(g, new Rectangle(r.X + 30, y, r.Width - 60, 38), title, action);
            y += 50;
        }
    }

    private void DrawGameOverPanel(Graphics g, Rectangle area)
    {
        // экран смерти: чёрный фон, арт «GAME OVER» — часть фона, снизу итоги и кнопки
        using (var black = new SolidBrush(Color.Black)) g.FillRectangle(black, area);

        float y = area.Y + 10;
        if (DeathImage is { } img)
        {
            float maxW = Math.Min(area.Width - 24, 780);
            float maxH = area.Height - 240; // снизу — итоги забега и кнопки
            float scale = Math.Min(maxW / img.Width, maxH / img.Height);
            if (scale > 0)
            {
                float w = img.Width * scale, h = img.Height * scale;
                g.DrawImage(img, area.X + (area.Width - w) / 2f, y, w, h);
                y += h + 10;
            }
        }

        g.DrawString($"Очки: {_model.Score}", Win98.Font(15, true), Win98.WhiteBrush,
            new RectangleF(0, y, area.Width, 30), Win98.SfCenter);
        y += 32;
        g.DrawString($"Расстояние от старта: {_model.DistanceFromStart} клеток",
            Win98.Font(10f), Win98.WhiteBrush,
            new RectangleF(0, y, area.Width, 20), Win98.SfCenter);
        y += 24;
        if (_lastNewBest)
        {
            using (var red = new SolidBrush(Color.FromArgb(220, 60, 60)))
                g.DrawString("Новый рекорд!", Win98.Font(11f, true), red,
                    new RectangleF(0, y, area.Width, 22), Win98.SfCenter);
            y += 24;
        }
        g.DrawString($"Сид: {_model.Seed}",
            Win98.Font(8.25f), Win98.ShadowBrush,
            new RectangleF(0, y, area.Width, 18), Win98.SfCenter);
        y += 28;

        AddButton(g, new Rectangle(area.Width / 2 - 170, (int)y, 160, 38), "Начать игру",
            () => StartGame(null), bruised: true);
        AddButton(g, new Rectangle(area.Width / 2 + 10, (int)y, 160, 38), "В меню",
            () => ShowScreen(Screen.MainMenu), bruised: true);
    }

    // ===================== Настройки =====================

    private void DrawSettings(Graphics g, Rectangle area)
    {
        // мрачный экран настроек в стиле главного меню
        using (var black = new SolidBrush(Color.Black)) g.FillRectangle(black, area);

        g.DrawString("Настройки", Win98.Font(15, true), Win98.WhiteBrush,
            new RectangleF(0, area.Y + 30, area.Width, 32), Win98.SfCenter);
        g.DrawString("Музыка и звуки", Win98.Font(9.5f), Win98.ShadowBrush,
            new RectangleF(0, area.Y + 62, area.Width, 20), Win98.SfCenter);

        var rec = _store.Record;
        int bx = area.Width / 2 - 150;
        int y = area.Y + 108;

        AddButton(g, new Rectangle(bx, y, 300, 36),
            $"Музыка: {(rec.MusicOn ? "вкл" : "выкл")}", ToggleMusicSetting, bruised: true);
        DrawVolumeRow(g, new Rectangle(bx - 20, y + 42, 340, 40), "Громкость музыки",
            () => rec.MusicVolume, v => { rec.MusicVolume = v; _music.VolumePercent = v; });
        y += 96;

        AddButton(g, new Rectangle(bx, y, 300, 36),
            $"Звуки: {(rec.SoundsOn ? "вкл" : "выкл")}", ToggleSoundsSetting, bruised: true);
        DrawVolumeRow(g, new Rectangle(bx - 20, y + 42, 340, 40), "Громкость звуков",
            () => rec.SoundsVolume, v => rec.SoundsVolume = v);
        y += 108;

        AddButton(g, new Rectangle(bx, y, 300, 36), "Назад",
            () => ShowScreen(Screen.MainMenu), bruised: true);
    }

    /// <summary>Строка громкости: подпись, под ней слайдер и проценты справа.</summary>
    private void DrawVolumeRow(Graphics g, Rectangle r, string label, Func<int> get, Action<int> set)
    {
        g.DrawString(label, Win98.Font(9f), Win98.WhiteBrush, r.X, r.Y + 1);
        var slider = new Rectangle(r.X, r.Y + 20, r.Width - 44, 20);
        Win98.DrawSlider(g, slider, get() / 100f, _sliders.Count == _dragSlider);
        _sliders.Add(new UiSlider(slider, get, set));
        g.DrawString($"{get()}%", Win98.Font(9f, true), Win98.WhiteBrush,
            new Rectangle(slider.Right + 6, r.Y + 20, 38, 20), Win98.SfLeftCenter);
    }

    // ===================== Статистика =====================

    private void DrawStatistics(Graphics g, Rectangle area)
    {
        // мрачный экран статистики в стиле главного меню
        using (var black = new SolidBrush(Color.Black)) g.FillRectangle(black, area);

        g.DrawString("Статистика", Win98.Font(15, true), Win98.WhiteBrush,
            new RectangleF(0, area.Y + 30, area.Width, 32), Win98.SfCenter);
        g.DrawString("Лучший счёт по сложности", Win98.Font(9.5f), Win98.ShadowBrush,
            new RectangleF(0, area.Y + 62, area.Width, 20), Win98.SfCenter);

        int rowH = 56;
        int listH = DifficultyCatalog.All.Count * rowH;
        int y0 = area.Y + 104;

        int bx = area.Width / 2 - 180;
        int by = Math.Max(y0, area.Y + (area.Height - listH - 90) / 2);
        for (int i = 0; i < DifficultyCatalog.All.Count; i++)
        {
            var info = DifficultyCatalog.All[i];
            int best = _store.Record.BestFor(info.Level);
            var row = new Rectangle(bx, by + i * rowH, 360, 48);

            // рамка строки в стиле Win98
            g.FillRectangle(Win98.BgBrush, row);
            Win98.DrawRaised(g, row, 2);

            g.DrawString(info.Name, Win98.Font(10.5f, true), Win98.BlackBrush,
                new Rectangle(row.X + 12, row.Y, 110, 48), Win98.SfLeftCenter);
            g.DrawString(DifficultyCatalog.PercentText(info.Level), Win98.Font(8.25f), Win98.ShadowBrush,
                new Rectangle(row.X + 120, row.Y, 90, 48), Win98.SfLeftCenter);
            g.DrawString(best > 0 ? $"{best}" : "—", Win98.Font(13f, true),
                best > 0 ? Win98.WhiteBrush : Win98.ShadowBrush,
                new Rectangle(row.X + 210, row.Y, 140, 48), Win98.SfCenter);
        }

        AddButton(g, new Rectangle(area.Width / 2 - 100, by + listH + 24, 200, 36), "Назад",
            () => ShowScreen(Screen.MainMenu), bruised: true);
    }

    // ===================== Подсказки первой игры =====================

    private void DrawHints(Graphics g, Rectangle field)
    {
        using (var b = new SolidBrush(Color.FromArgb(90, 0, 0, 0))) g.FillRectangle(b, field);
        var r = new Rectangle(field.X + (field.Width - 580) / 2, field.Y + 24, 580, 384);
        DrawPanel(g, r, "Как играть");

        string[] lines =
        {
            "Левая кнопка мыши — открыть клетку, правая — флажок.",
            "Клик по открытой цифре — «аккорд»: если известных мин рядом",
            "столько же, сколько цифра, откроются все остальные соседи.",
            "Колесо мыши — масштаб. Средняя кнопка или Пробел + движение — сдвиг поля.",
            "",
            "Клавиатура: WASD/стрелки — сдвиг, Enter — открыть, F — флажок,",
            "1–3 — предметы, +/− — масштаб, Esc — пауза.",
            "",
            "У вас 3 жизни: мина отнимает одну жизнь и помечается на поле.",
            "Очки — за открытые клетки, правильные флажки и серии без ошибок.",
            "Ящики на поле дают дополнительные предметы.",
            "Наведите курсор на слот предмета сверху — появится подсказка.",
            "Клик по смайлику — начать заново. F1 — демо-режим (неуязвимость).",
        };
        float y = r.Y + 46;
        foreach (var line in lines)
        {
            g.DrawString(line, Win98.Font(9.5f), Win98.BlackBrush, r.X + 18, y);
            y += 24;
        }

        AddButton(g, new Rectangle(r.Right - 140, r.Bottom - 48, 120, 34), "Понятно", CloseHints);
    }

    // ===================== Общие элементы =====================

    private void AddButton(Graphics g, Rectangle r, string title, Action action, bool bruised = false)
    {
        bool focused = _buttons.Count == _buttonFocus;
        Win98.DrawButton(g, r, title, pressed: false, focused, bruised);
        _buttons.Add(new UiButton(r, title, action));
    }

    private void DrawPanel(Graphics g, Rectangle r, string title)
    {
        g.FillRectangle(Win98.BgBrush, r);
        Win98.DrawRaised(g, r, 2);
        var bar = new Rectangle(r.X + 3, r.Y + 3, r.Width - 6, 22);
        g.FillRectangle(Win98.BloodBrush, bar);
        g.DrawString(title, Win98.Font(9f, true), Win98.WhiteBrush, bar.X + 6, bar.Y + 3);
    }

    private void DrawToasts(Graphics g)
    {
        int y = ClientSize.Height - 18;
        for (int i = _fx.Toasts.Count - 1; i >= 0; i--)
        {
            var t = _fx.Toasts[i];
            var size = g.MeasureString(t.Text, Win98.Font(9f));
            int w = (int)size.Width + 20, h = 26;
            y -= h + 6;
            var r = new Rectangle(12, y, w, h);
            int alpha = t.Life < 0.4 ? (int)(255 * t.Life / 0.4) : 255;
            using (var b = new SolidBrush(Color.FromArgb(alpha, Win98.Bg))) g.FillRectangle(b, r);
            Win98.DrawRaised(g, r, 1);
            using (var b = new SolidBrush(Color.FromArgb(alpha, 0, 0, 0)))
                g.DrawString(t.Text, Win98.Font(9f), b, r, Win98.SfLeftCenter);
        }
    }

    // ===================== Всплывающие подсказки =====================

    private int TooltipSlot(Point p)
    {
        for (int i = 0; i < _hud.SlotRects.Length; i++)
            if (_hud.SlotRects[i].Contains(p)) return i;
        return -1;
    }

    private bool TooltipVisible => _screen == Screen.Playing &&
        (TooltipSlot(_mousePos) >= 0 || _hud.SmileyRect.Contains(_mousePos));

    private void DrawTooltip(Graphics g)
    {
        if (!TooltipVisible) return;
        int slot = TooltipSlot(_mousePos);
        if (slot >= 0)
        {
            var item = _model.Items[slot];
            var info = ItemCatalog.Get(item.Type);
            var lines = new List<(string, bool)> { (info.Name, true) };
            foreach (var line in WrapText(g, info.Description, Win98.Font(8.25f), 220).Take(3))
                lines.Add((line, false));
            // подпись уже с числом: «3 заряда» / «1 использование»
            string charges = ItemCatalog.ChargesText(item.Type, item.Charges);
            lines.Add((char.ToUpper(charges[0]) + charges[1..], false));
            DrawTooltipBox(g, _hud.SlotRects[slot], lines);
        }
        else
        {
            DrawTooltipBox(g, _hud.SmileyRect, new List<(string, bool)> { ("Начать заново", false) });
        }
    }

    private void DrawTooltipBox(Graphics g, Rectangle anchor, List<(string Text, bool Bold)> lines)
    {
        int w = 0;
        foreach (var (text, bold) in lines)
            w = Math.Max(w, (int)g.MeasureString(text, Win98.Font(8.25f, bold)).Width);
        w += 12;
        int h = lines.Count * 14 + 8;
        var r = new Rectangle(anchor.Right + 6, anchor.Y, w, h);
        if (r.Right > ClientSize.Width - 4) r.X = anchor.X - w - 6;
        if (r.Bottom > ClientSize.Height - 4) r.Y = ClientSize.Height - h - 4;
        Win98.DrawTooltip(g, r, lines);
    }

    private static List<string> WrapText(Graphics g, string text, Font font, int maxWidth)
    {
        var result = new List<string>();
        foreach (var paragraph in text.Split('\n'))
        {
            string line = "";
            foreach (var word in paragraph.Split(' '))
            {
                string probe = line.Length == 0 ? word : line + " " + word;
                if (g.MeasureString(probe, font).Width > maxWidth && line.Length > 0)
                {
                    result.Add(line);
                    line = word;
                }
                else line = probe;
            }
            result.Add(line);
        }
        return result;
    }

    // ===================== Мышь =====================

    internal bool IsGameInput(Point p)
    {
        if (p.Y < MenuBarHeight) return false;
        if (_openMenu >= 0) return false;
        if (_screen != Screen.Playing || _hintsVisible) return false;
        if (_hud.Hit(p)) return false;
        return _fieldRect.Contains(p);
    }

    private int HitTopMenu(Point p)
    {
        for (int i = 0; i < _menuBarRects.Count; i++)
            if (_menuBarRects[i].Contains(p)) return i;
        return -1;
    }

    private int EntryAt(Point p)
    {
        if (_openMenu < 0) return -1;
        for (int i = 0; i < _entryRects.Count; i++)
            if (_entryRects[i] != Rectangle.Empty && _entryRects[i].Contains(p)) return i;
        return -1;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        var p = e.Location;

        // строка меню
        if (p.Y < MenuBarHeight)
        {
            int top = HitTopMenu(p);
            if (top >= 0)
            {
                if (_openMenu == top) CloseMenu();
                else OpenMenu(top, byKeyboard: false);
            }
            Invalidate();
            return;
        }

        // открытый выпадающий список
        if (_openMenu >= 0)
        {
            int idx = EntryAt(p);
            if (idx >= 0)
            {
                var entry = _menus[_openMenu].Entries[idx];
                CloseMenu();
                entry.Action?.Invoke();
                Invalidate();
            }
            else if (!_dropDownBounds.Contains(p))
            {
                CloseMenu(); // клик мимо меню — только закрываем его
            }
            return;
        }

        // слайдеры громкости (перехватываем раньше поля, чтобы не панировать камеру)
        if (_dragSlider < 0)
            for (int i = 0; i < _sliders.Count; i++)
                if (_sliders[i].Rect.Contains(p))
                {
                    _dragSlider = i;
                    DragSliderTo(p.X);
                    return;
                }

        // кнопки экранов и панелей
        var button = _buttons.FirstOrDefault(b => b.Rect.Contains(p));
        if (button is not null)
        {
            _sound.Play("click");
            button.Action();
            Invalidate();
            return;
        }

        // HUD: смайлик — начать заново, слоты — предмет под курсором
        if (_screen is Screen.Playing or Screen.Paused or Screen.GameOver && _hud.Hit(p))
        {
            if (_hud.SmileyRect.Contains(p) && _screen is Screen.Playing or Screen.GameOver)
            {
                StartGame(null);
                return;
            }
            if (_screen == Screen.Playing)
                for (int i = 0; i < _hud.SlotRects.Length; i++)
                    if (_hud.SlotRects[i].Contains(p))
                    {
                        Input.UseItemAtCursor(i);
                        return;
                    }
            return; // остальная панель не поле
        }

        base.OnMouseDown(e); // остальное получает контроллер
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        _mousePos = e.Location;

        // тащим слайдер громкости — событие не уходит полю
        if (_dragSlider >= 0)
        {
            DragSliderTo(e.X);
            return;
        }

        bool changed = false;

        if (e.Y < MenuBarHeight)
        {
            int top = HitTopMenu(e.Location);
            if (top != _hoverTop) { _hoverTop = top; changed = true; }
            if (_openMenu >= 0 && top >= 0 && top != _openMenu)
            {
                _openMenu = top; // перемещение между пунктами открытого меню
                _hoverEntry = -1;
                _keyEntry = -1;
                changed = true;
            }
        }
        else if (_openMenu >= 0)
        {
            int idx = EntryAt(e.Location);
            if (idx != _hoverEntry) { _hoverEntry = idx; changed = true; }
            if (_hoverTop != -1) { _hoverTop = -1; changed = true; }
        }
        else if (_hoverTop != -1)
        {
            _hoverTop = -1;
            changed = true;
        }

        if (TooltipVisible != _tooltipOn)
        {
            _tooltipOn = TooltipVisible;
            changed = true;
        }
        if (changed) Invalidate();

        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (_dragSlider >= 0)
        {
            _dragSlider = -1;
            // громкость звуков пересобирается один раз, после перетаскивания
            _sound.VolumePercent = _store.Record.SoundsVolume;
            SaveSettings();
        }
        base.OnMouseUp(e);
    }

    /// <summary>Перетаскивание активного слайдера: позиция мыши → 0–100%.</summary>
    private void DragSliderTo(int x)
    {
        if (_dragSlider < 0 || _dragSlider >= _sliders.Count) return;
        var s = _sliders[_dragSlider];
        int pos = (int)Math.Round((x - s.Rect.X - 6f) / (s.Rect.Width - 12f) * 100);
        s.Set(Math.Clamp(pos, 0, 100));
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hoverTop = -1;
        _tooltipOn = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    // ===================== Клавиатура =====================

    protected override void OnKeyDown(KeyEventArgs e)
    {
        // открытое меню — навигация стрелками
        if (_openMenu >= 0)
        {
            switch (e.KeyCode)
            {
                case Keys.Escape:
                case Keys.Menu: // Alt
                    CloseMenu();
                    break;
                case Keys.Left:
                    _openMenu = (_openMenu - 1 + _menus.Count) % _menus.Count;
                    _hoverEntry = -1;
                    _keyEntry = NextEntry(_openMenu, -1);
                    break;
                case Keys.Right:
                    _openMenu = (_openMenu + 1) % _menus.Count;
                    _hoverEntry = -1;
                    _keyEntry = NextEntry(_openMenu, -1);
                    break;
                case Keys.Up:
                    _keyEntry = PrevEntry(_openMenu, _keyEntry);
                    break;
                case Keys.Down:
                    _keyEntry = NextEntry(_openMenu, _keyEntry);
                    break;
                case Keys.Enter:
                case Keys.Space:
                    if (_keyEntry >= 0)
                    {
                        var entry = _menus[_openMenu].Entries[_keyEntry];
                        CloseMenu();
                        entry.Action?.Invoke();
                    }
                    else CloseMenu();
                    break;
            }
            e.Handled = true;
            Invalidate();
            return;
        }

        // Alt или F10 открывают меню
        if (e.KeyCode is Keys.Menu or Keys.F10)
        {
            OpenMenu(0, byKeyboard: true);
            e.Handled = true;
            return;
        }

        if (e.KeyCode == Keys.F1)
        {
            _model.Invulnerable = !_model.Invulnerable;
            Toast(_model.Invulnerable ? "Демо-режим включён" : "Демо-режим выключен");
            e.Handled = true;
            return;
        }
        if (e.Control && e.KeyCode == Keys.N)
        {
            StartGame(null);
            e.Handled = true;
            return;
        }

        if (_hintsVisible)
        {
            if (e.KeyCode is Keys.Escape or Keys.Enter or Keys.Space) CloseHints();
            e.Handled = true;
            Invalidate();
            return;
        }

        if (_screen != Screen.Playing)
        {
            // навигация по кнопкам без мыши
            if (_buttons.Count > 0)
            {
                switch (e.KeyCode)
                {
                    case Keys.Down:
                    case Keys.Right:
                        _buttonFocus = (_buttonFocus + 1) % _buttons.Count;
                        Invalidate();
                        break;
                    case Keys.Up:
                    case Keys.Left:
                        _buttonFocus = (_buttonFocus - 1 + _buttons.Count) % _buttons.Count;
                        Invalidate();
                        break;
                    case Keys.Enter:
                    case Keys.Space:
                        _buttons[Math.Clamp(_buttonFocus, 0, _buttons.Count - 1)].Action();
                        break;
                }
            }
            if (e.KeyCode == Keys.Escape)
            {
                if (_screen == Screen.Paused) TogglePause();
                else if (_screen is Screen.Help or Screen.ItemSelect or Screen.Statistics) ShowScreen(Screen.MainMenu);
                else if (_screen == Screen.GameOver) ShowScreen(Screen.MainMenu);
            }
            e.Handled = true;
            return;
        }

        if (e.KeyCode == Keys.Escape)
        {
            TogglePause();
            e.Handled = true;
            return;
        }

        base.OnKeyDown(e); // игровые клавиши — контроллеру
    }

    // ===================== Сервис для представления =====================

    internal void PlaySound(string name) => _sound.Play(name);

    internal void Toast(string text)
    {
        if (_fx.Toasts.Count < 6) _fx.Toasts.Add(new Toast(text, 4.0));
        Invalidate();
    }

    internal void OnFrame(double dt) => _fx.OnFrame(dt);

    internal void GetVisibleArea(out int x0, out int y0, out int w, out int h)
    {
        float cs = Camera.CellSize;
        x0 = (int)Math.Floor(Camera.CenterX - _fieldRect.Width / 2f / cs) - 1;
        y0 = (int)Math.Floor(Camera.CenterY - _fieldRect.Height / 2f / cs) - 1;
        w = (int)Math.Ceiling(_fieldRect.Width / cs) + 3;
        h = (int)Math.Ceiling(_fieldRect.Height / cs) + 3;
    }
}
