namespace Oversaper.Core.Model;

/// <summary>Состояние игры.</summary>
public enum GameState { NotStarted, Playing, Paused, GameOver }

/// <summary>Источник выдачи предмета или награды.</summary>
public enum ItemSource { Crate, Streak, ScoreOnly }

/// <summary>
/// Модель «Бесконечного сапёра»: хранит всё состояние мира —
/// открытые клетки, флажки, жизни, очки, предметы.
/// Все действия (открыть клетку, поставить флажок, применить предмет) — методы модели.
/// Модель не знает про Image, Form, Button, Timer, мышь и звук.
/// </summary>
public sealed class GameModel
{
    public const int StartLives = 3;
    private const int OpenBudget = 600;         // клеток раскрывается за один вызов (чтобы не зависал интерфейс)
    private const int SeismographSeconds = 8;
    private const int StreakBonusEvery = 10;    // серия без ошибок
    private const int StreakBonusScore = 25;
    private const int ChargeEveryStreak = 25;   // за длинную серию — дополнительный заряд предмета

    private readonly Dictionary<(int cx, int cy), Chunk> _chunks = new();
    private readonly HashSet<Cell> _opened = new();
    private readonly HashSet<Cell> _flags = new();
    private readonly HashSet<Cell> _revealedMines = new(); // показаны сканером или погасившим взрыв
    private readonly HashSet<Cell> _exploded = new();     // на них реально взорвались
    private readonly HashSet<Cell> _defused = new();
    private readonly Dictionary<Cell, int> _countCache = new();
    private readonly Queue<Cell> _pendingOpens = new();   // волна раскрытия через очередь, не рекурсию

    private List<ItemSlot> _items = new();
    private bool _shieldActive;
    private bool _firstClickDone;
    private HashSet<Cell>? _safeZone;
    private double _gameTime;
    private double _seismographUntil = -1;
    private int _seed;
    private int _streak;
    private int _distance;
    private DifficultyLevel _difficulty = DifficultyLevel.Pro;
    private readonly HighScoreStore? _store;

    /// <summary>Предметы, выбранные на подготовке к забегу (пустой список — игра без предметов).</summary>
    private List<ItemType> _chosenItems = new();

    public GameModel(HighScoreStore? store = null) => _store = store;

    // ---- Состояние (только для чтения снаружи) ----

    public GameState State { get; private set; } = GameState.NotStarted;
    public int Lives { get; private set; } = StartLives;
    public int Score { get; private set; }
    public int Seed => _seed;
    public int Streak => _streak;
    public int DistanceFromStart => _distance;
    public int OpenedCount => _opened.Count;
    public int PendingCount => _pendingOpens.Count;
    public int BestScore => _store?.Record.BestScore ?? 0;
    public IReadOnlyList<ItemSlot> Items => _items;

    /// <summary>Демо-режим с неуязвимостью (F1) — для защиты проекта.</summary>
    public bool Invulnerable { get; set; }

    /// <summary>Выбранная плотность мин (Нуб/Про/Хакер/Бог).</summary>
    public DifficultyLevel Difficulty => _difficulty;

    public bool ShieldActive => _shieldActive;
    public bool SeismographActive => State == GameState.Playing && _gameTime < _seismographUntil;

    public IReadOnlyCollection<Cell> OpenedCells => _opened;
    public IReadOnlyCollection<Cell> Flags => _flags;

    // ---- События (текстовые данные, без упоминания интерфейса) ----

    /// <summary>Открыта клетка (каждая, включая волну раскрытия).</summary>
    public event Action<Cell>? CellOpened;

    /// <summary>Взрыв мины: клетка, потеряна ли жизнь, сработал ли щит.</summary>
    public event Action<Cell, bool, bool>? MineExploded;

    /// <summary>Предмет применён: тип и клетка-цель.</summary>
    public event Action<ItemType, Cell>? ItemApplied;

    /// <summary>Выдан предмет: тип и источник выдачи.</summary>
    public event Action<ItemType, ItemSource>? ItemGranted;

    /// <summary>За серию открытых клеток выдан дополнительный заряд.</summary>
    public event Action<ItemType>? StreakChargeGranted;

    /// <summary>Игра окончена: очки, расстояние от старта, новый ли рекорд.</summary>
    public event Action<int, int, bool>? GameEnded;

    // ---- Запуск ----

    /// <summary>Начать новый забег. Сид null — случайный; плотность — выбранный уровень.</summary>
    public void StartNewGame(int? seed, IReadOnlyList<ItemType>? chosenItems = null,
        DifficultyLevel difficulty = DifficultyLevel.Pro)
    {
        _seed = seed ?? Random.Shared.Next();
        _difficulty = difficulty;
        _chunks.Clear();
        _opened.Clear();
        _flags.Clear();
        _revealedMines.Clear();
        _exploded.Clear();
        _defused.Clear();
        _countCache.Clear();
        _pendingOpens.Clear();
        // пустой набор — осознанный выбор игры без предметов (пустой список не подменяется)
        var items = chosenItems ?? ItemCatalog.DefaultItems;
        _chosenItems = items.Distinct().ToList();
        // лимит предметов зависит от плотности мин: чем сложнее уровень, тем меньше предметов
        _items = items.Distinct().Take(DifficultyCatalog.MaxItems(difficulty))
            .Select(t => new ItemSlot(t, ItemCatalog.InitialCharges(t))).ToList();
        _shieldActive = false;
        _firstClickDone = false;
        _safeZone = null;
        _gameTime = 0;
        _seismographUntil = -1;
        _streak = 0;
        _distance = 0;
        Lives = StartLives;
        Score = 0;
        State = GameState.Playing;
    }

    public void Pause()
    {
        if (State == GameState.Playing) State = GameState.Paused;
    }

    public void Resume()
    {
        if (State == GameState.Paused) State = GameState.Playing;
    }

    // ---- Бесконечное поле: доступ к содержимому клеток ----

    private static (int cx, int cy, int lx, int ly) Locate(int x, int y)
    {
        int lx = ((x % Chunk.Size) + Chunk.Size) % Chunk.Size;
        int ly = ((y % Chunk.Size) + Chunk.Size) % Chunk.Size;
        return ((x - lx) / Chunk.Size, (y - ly) / Chunk.Size, lx, ly);
    }

    private Chunk GetChunk(int cx, int cy)
    {
        if (!_chunks.TryGetValue((cx, cy), out var chunk))
        {
            chunk = WorldGen.Generate(_seed, cx, cy, _safeZone, _difficulty);
            _chunks[(cx, cy)] = chunk;
        }
        return chunk;
    }

    /// <summary>Есть ли в клетке мина (после учёта зоны безопасности).</summary>
    public bool IsMine(int x, int y)
    {
        var (cx, cy, lx, ly) = Locate(x, y);
        return GetChunk(cx, cy).Mines[lx, ly];
    }

    /// <summary>Особая клетка — ящик с предметом.</summary>
    public bool IsSupply(int x, int y)
    {
        var (cx, cy, lx, ly) = Locate(x, y);
        return GetChunk(cx, cy).Supply[lx, ly];
    }

    /// <summary>Число мин в соседних восьми клетках (для открытой клетки — её номер).</summary>
    public int AdjacentMines(int x, int y)
    {
        var key = new Cell(x, y);
        if (_countCache.TryGetValue(key, out int n)) return n;
        n = 0;
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dy == 0) continue;
                if (IsMine(x + dx, y + dy)) n++;
            }
        _countCache[key] = n;
        return n;
    }

    public bool IsOpened(int x, int y) => _opened.Contains(new Cell(x, y));
    public bool IsFlagged(int x, int y) => _flags.Contains(new Cell(x, y));
    public bool IsRevealedMine(int x, int y) => _revealedMines.Contains(new Cell(x, y));
    public bool IsExplodedMine(int x, int y) => _exploded.Contains(new Cell(x, y));
    public bool IsDefused(int x, int y) => _defused.Contains(new Cell(x, y));

    // ---- Открытие клеток и флажки ----

    /// <summary>Открыть клетку. Первый клик всегда безопасен. Флажок блокирует открытие.</summary>
    public void OpenCell(int x, int y)
    {
        if (State != GameState.Playing) return;
        var cell = new Cell(x, y);
        if (_opened.Contains(cell) || _flags.Contains(cell)) return;
        if (_revealedMines.Contains(cell)) return; // известная мина повторно не взрывается
        EnsureSafeZone(cell);
        if (IsMine(x, y))
        {
            Explode(cell);
            return;
        }
        OpenSafe(cell);
        ProcessPendingOpens(OpenBudget); // волна раскрывается с бюджетом за вызов
    }

    /// <summary>
    /// Первый клик: создаём зону 3×3 без мин. Блоки, сгенерированные раньше
    /// (например, сканером), пересоздаём с учётом зоны.
    /// </summary>
    private void EnsureSafeZone(Cell first)
    {
        if (_firstClickDone) return;
        _firstClickDone = true;
        var zone = new HashSet<Cell>();
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
                zone.Add(new Cell(first.X + dx, first.Y + dy));
        _safeZone = zone;

        var affected = _chunks.Keys
            .Where(k => ChunkOverlapsZone(k.Item1, k.Item2, zone))
            .ToList();
        foreach (var key in affected) _chunks.Remove(key);
        _countCache.Clear();
        _revealedMines.RemoveWhere(zone.Contains);
    }

    private static bool ChunkOverlapsZone(int cx, int cy, HashSet<Cell> zone)
    {
        int minX = cx * Chunk.Size, minY = cy * Chunk.Size;
        return zone.Any(c => c.X >= minX && c.X < minX + Chunk.Size && c.Y >= minY && c.Y < minY + Chunk.Size);
    }

    /// <summary>Открытие безопасной клетки (мина исключена). Начисляет очки и серию.</summary>
    private void OpenSafe(Cell cell)
    {
        _opened.Add(cell);
        int n = AdjacentMines(cell.X, cell.Y);
        Score += n == 0 ? 1 : 2;
        _streak++;
        HandleStreak();
        _distance = Math.Max(_distance, cell.DistanceTo(Cell.Start));
        CellOpened?.Invoke(cell);
        if (IsSupply(cell.X, cell.Y)) GrantSupplyItem(cell);
        if (n == 0) EnqueueNeighbors(cell);
    }

    private void HandleStreak()
    {
        if (_streak % StreakBonusEvery != 0) return;
        Score += StreakBonusScore;
        if (_streak % ChargeEveryStreak != 0 || _items.Count == 0) return;
        // заряд достаётся предмету с наименьшим числом зарядов — так предметы реже простаивают;
        // миноискатель живёт использованиями, а не зарядами — ему бонус не положен
        var slot = _items.Where(s => s.Type != ItemType.MineDetector).OrderBy(s => s.Charges).ThenBy(s => s.Type).FirstOrDefault();
        if (slot is null) return;
        slot.Charges++;
        StreakChargeGranted?.Invoke(slot.Type);
    }

    private void EnqueueNeighbors(Cell cell)
    {
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dy == 0) continue;
                var n = new Cell(cell.X + dx, cell.Y + dy);
                if (!_opened.Contains(n) && !_flags.Contains(n) && !_revealedMines.Contains(n))
                    _pendingOpens.Enqueue(n); // дубликаты отсеются при обработке
            }
    }

    /// <summary>Продолжить волну раскрытия с бюджетом клеток за вызов.</summary>
    public int ProcessPendingOpens(int budget)
    {
        if (State != GameState.Playing) { _pendingOpens.Clear(); return 0; }
        int opened = 0;
        while (opened < budget && _pendingOpens.Count > 0)
        {
            var cell = _pendingOpens.Dequeue();
            if (_opened.Contains(cell) || _flags.Contains(cell)) continue;
            if (IsMine(cell.X, cell.Y)) continue; // мина не может быть соседом пустой клетки, но подстрахуемся
            OpenSafe(cell);
            opened++;
        }
        return opened;
    }

    /// <summary>
    /// Аккорд: клик по открытой цифровой клетке. Если её номер совпадает с числом
    /// известных мин рядом (флажки, вскрытые сканером и взорванные/обезвреженные),
    /// открываются все остальные закрытые соседи — как в современных сапёрах.
    /// Неверный флажок приводит к взрыву — это честная цена ошибки.
    /// </summary>
    public int Chord(int x, int y)
    {
        if (State != GameState.Playing) return 0;
        if (!IsOpened(x, y)) return 0;
        int n = AdjacentMines(x, y);
        if (n == 0) return 0; // вокруг пустой клетки мин нет — открывать нечего

        int known = 0;
        var targets = new List<Cell>();
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dy == 0) continue;
                int nx = x + dx, ny = y + dy;
                if (IsFlagged(nx, ny) || IsRevealedMine(nx, ny) || IsDefused(nx, ny)) { known++; continue; }
                if (!IsOpened(nx, ny)) targets.Add(new Cell(nx, ny));
            }
        if (known != n || targets.Count == 0) return 0;

        int before = _opened.Count;
        foreach (var c in targets)
        {
            if (State != GameState.Playing) break; // кончились жизни — стоп
            OpenCell(c.X, c.Y);
        }
        return _opened.Count - before;
    }

    /// <summary>Поставить или снять флажок.</summary>
    public void ToggleFlag(int x, int y)
    {
        if (State != GameState.Playing) return;
        var cell = new Cell(x, y);
        if (_opened.Contains(cell)) return;
        if (!_flags.Remove(cell)) _flags.Add(cell);
    }

    // ---- Взрывы, жизни, конец игры ----

    private void Explode(Cell cell)
    {
        _revealedMines.Add(cell);
        bool shielded = _shieldActive;
        bool lifeLost = false;
        if (shielded)
        {
            _shieldActive = false;
        }
        else if (Invulnerable)
        {
            // демо-режим: без потерь
        }
        else
        {
            Lives--;
            lifeLost = true;
            _streak = 0;
            _exploded.Add(cell);
        }
        MineExploded?.Invoke(cell, lifeLost, shielded);
        if (Lives <= 0) EndGame();
    }

    private void EndGame()
    {
        State = GameState.GameOver;
        bool newBest = Score > BestScore;
        if (_store is not null && (newBest || Score > _store.Record.BestFor(_difficulty)))
        {
            var rec = _store.Record;
            rec.BestScore = Math.Max(rec.BestScore, Score);
            rec.UpdateBest(_difficulty, Score); // рекорд для этой сложности
            _store.Save(rec);
        }
        GameEnded?.Invoke(Score, DistanceFromStart, newBest);
    }

    // ---- Активные предметы ----

    /// <summary>
    /// Применить предмет из слота. Цель — клетка под курсором;
    /// для миноискателя передаётся видимая область поля.
    /// </summary>
    public bool UseItem(int slotIndex, int targetX, int targetY,
        int areaX = 0, int areaY = 0, int areaW = 0, int areaH = 0)
    {
        if (State != GameState.Playing) return false;
        if (slotIndex < 0 || slotIndex >= _items.Count) return false;
        var slot = _items[slotIndex];
        if (slot.Charges <= 0) return false;

        bool ok = slot.Type switch
        {
            ItemType.Scanner => UseScanner(targetX, targetY),
            ItemType.Shield => UseShield(),
            ItemType.SafeStep => UseSafeStep(targetX, targetY),
            ItemType.MineDetector => UseMineDetector(targetX, targetY, areaX, areaY, areaW, areaH),
            ItemType.Defuser => UseDefuser(targetX, targetY),
            ItemType.Seismograph => UseSeismograph(),
            _ => false,
        };
        if (!ok) return false;

        slot.Charges--;
        ItemApplied?.Invoke(slot.Type, new Cell(targetX, targetY));
        return true;
    }

    /// <summary>Сканер: показывает мины в квадрате 5×5 вокруг выбранной клетки.</summary>
    private bool UseScanner(int x, int y)
    {
        for (int dy = -2; dy <= 2; dy++)
            for (int dx = -2; dx <= 2; dx++)
            {
                var c = new Cell(x + dx, y + dy);
                if (!IsMine(c.X, c.Y)) continue;
                _revealedMines.Add(c);
                if (_flags.Contains(c)) Score += 5; // правильный флажок подтверждён
            }
        return true;
    }

    /// <summary>Щит: гасит один взрыв, жизнь не теряется.</summary>
    private bool UseShield()
    {
        if (_shieldActive) return false;
        _shieldActive = true;
        return true;
    }

    /// <summary>Безопасный шаг: открывает гарантированно безопасную клетку на краю открытой области.</summary>
    private bool UseSafeStep(int nearX, int nearY)
    {
        Cell best = default;
        int bestD = int.MaxValue;
        bool found = false;

        if (_opened.Count == 0)
        {
            // ничего не открыто — ищем безопасную клетку у старта
            for (int r = 0; r <= 4 && !found; r++)
                for (int dy = -r; dy <= r && !found; dy++)
                    for (int dx = -r; dx <= r && !found; dx++)
                    {
                        var c = new Cell(Cell.Start.X + dx, Cell.Start.Y + dy);
                        if (!IsMine(c.X, c.Y)) { best = c; found = true; }
                    }
        }
        else
        {
            foreach (var open in _opened)
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        var c = new Cell(open.X + dx, open.Y + dy);
                        if (_opened.Contains(c) || _flags.Contains(c) || IsMine(c.X, c.Y)) continue;
                        int d = Math.Max(Math.Abs(c.X - nearX), Math.Abs(c.Y - nearY));
                        if (d < bestD || (d == bestD && (c.X < best.X || (c.X == best.X && c.Y < best.Y))))
                        {
                            best = c; bestD = d; found = true;
                        }
                    }
        }

        if (!found) return false;
        OpenCell(best.X, best.Y);
        return _opened.Contains(best);
    }

    /// <summary>Миноискатель: флажки на все очевидные мины в видимой области.</summary>
    private bool UseMineDetector(int targetX, int targetY, int ax, int ay, int aw, int ah)
    {
        if (aw <= 0 || ah <= 0) { ax = targetX - 15; ay = targetY - 15; aw = 31; ah = 31; }
        var toFlag = new HashSet<Cell>();
        int xEnd = ax + aw, yEnd = ay + ah;

        // 1) правило «все закрытые соседи пронумерованной клетки — мины»
        for (int y = ay - 1; y <= yEnd; y++)
            for (int x = ax - 1; x <= xEnd; x++)
            {
                if (!IsOpened(x, y)) continue;
                int n = AdjacentMines(x, y);
                if (n == 0) continue;
                int flagged = 0;
                var closed = new List<Cell>();
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dy == 0) continue;
                        var c = new Cell(x + dx, y + dy);
                        if (_flags.Contains(c)) flagged++;
                        else if (!_opened.Contains(c) && !_defused.Contains(c)) closed.Add(c);
                    }
                if (closed.Count > 0 && flagged + closed.Count == n)
                    foreach (var c in closed) toFlag.Add(c);
            }

        // 2) мины, уже показанные сканером или взрывами
        foreach (var m in _revealedMines)
            if (m.X >= ax && m.X < xEnd && m.Y >= ay && m.Y < yEnd &&
                !_flags.Contains(m) && !_opened.Contains(m) && !_exploded.Contains(m))
                toFlag.Add(m);

        foreach (var c in toFlag)
        {
            _flags.Add(c);
            if (IsMine(c.X, c.Y)) Score += 5; // правильный флажок
        }
        return toFlag.Count > 0;
    }

    /// <summary>
    /// Разминирование: проверяет указанную закрытую клетку. Мина — обезврежена
    /// (клетка открывается, +10 очков), мины нет — клетка просто открывается.
    /// </summary>
    private bool UseDefuser(int x, int y)
    {
        var cell = new Cell(x, y);
        if (_opened.Contains(cell) || _exploded.Contains(cell)) return false; // только закрытую клетку

        _flags.Remove(cell);
        if (!IsMine(x, y))
        {
            OpenCell(x, y); // мины нет — клетка просто открывается
            return true;
        }

        _defused.Add(cell);
        _opened.Add(cell);
        _revealedMines.Remove(cell);
        Score += 10;
        _streak++;
        HandleStreak();
        _distance = Math.Max(_distance, cell.DistanceTo(Cell.Start));
        CellOpened?.Invoke(cell);
        if (AdjacentMines(x, y) == 0)
        {
            EnqueueNeighbors(cell); // обезвреженная пустая клетка продолжает волну
            ProcessPendingOpens(OpenBudget);
        }
        return true;
    }

    /// <summary>Сейсмограф: подсвечивает рискованные клетки на несколько секунд.</summary>
    private bool UseSeismograph()
    {
        _seismographUntil = _gameTime + SeismographSeconds;
        return true;
    }

    /// <summary>
    /// Ящик на поле выдаёт награду по осмысленным весам (детерминированно
    /// по зерну и клетке). Шанс, что ящик вообще даст предмет, зависит от
    /// уровня: Нуб 70%, Про 30%, Хакер 10%, Бог — без предметов. Выпавший
    /// предмет в 70% случаев — заряд имеющемуся предмету (приоритет тому,
    /// у кого зарядов меньше), в 30% — новый предмет, но только из числа
    /// выбранных на подготовке. Если набор пуст (игра без предметов),
    /// предмет не выпал или слоты заняты, ящик приносит очки.
    /// </summary>
    private void GrantSupplyItem(Cell cell)
    {
        Score += 5;
        int roll = (int)((uint)WorldGen.Hash(_seed, cell.X, cell.Y) % 100u);
        int chance = DifficultyCatalog.CrateItemChancePercent(_difficulty);

        // игра без предметов или предмет не выпал — ящик приносит только очки
        if (_items.Count == 0 || roll >= chance)
        {
            Score += 15;
            ItemGranted?.Invoke(ItemType.Scanner, ItemSource.ScoreOnly);
            return;
        }

        var slot = _items.Where(s => s.Type != ItemType.MineDetector)
            .OrderBy(s => s.Charges).ThenBy(s => s.Type).FirstOrDefault();

        // второй независимый бросок: 70% — заряд, 30% — новый предмет
        int roll2 = (int)((uint)WorldGen.Hash(_seed, cell.X + 104729, cell.Y + 7919) % 100u);
        if (roll2 < 70)
        {
            // миноискатель зарядов не имеет; если других предметов нет,
            // находка — ещё один миноискатель: +1 использование
            if (slot is null)
            {
                var detector = _items.First(s => s.Type == ItemType.MineDetector);
                detector.Charges++;
                ItemGranted?.Invoke(detector.Type, ItemSource.Crate);
                return;
            }
            slot.Charges++;
            ItemGranted?.Invoke(slot.Type, ItemSource.Crate);
            return;
        }

        // 30% — новый предмет, но только из выбранного на подготовке набора
        // и без превышения лимита слотов уровня
        if (_items.Count < DifficultyCatalog.MaxItems(_difficulty))
        {
            var remaining = _chosenItems.Where(t => _items.All(s => s.Type != t)).ToList();
            if (remaining.Count > 0)
            {
                int pick = (int)((uint)WorldGen.Hash(_seed, cell.X + 7919, cell.Y) % (uint)remaining.Count);
                _items.Add(new ItemSlot(remaining[pick], ItemCatalog.InitialCharges(remaining[pick])));
                ItemGranted?.Invoke(remaining[pick], ItemSource.Crate);
                return;
            }
        }

        // остального из набора нет — заряд предмету с наименьшим числом зарядов;
        // если кроме миноискателя ничего нет — +1 использование миноискателя
        if (slot is null)
        {
            var detector = _items.First(s => s.Type == ItemType.MineDetector);
            detector.Charges++;
            ItemGranted?.Invoke(detector.Type, ItemSource.Crate);
            return;
        }
        slot.Charges++;
        ItemGranted?.Invoke(slot.Type, ItemSource.Crate);
    }

    /// <summary>Время игры (в секундах). Вызывается контроллером по таймеру.</summary>
    public void Tick(double dtSeconds)
    {
        if (State != GameState.Playing) return;
        _gameTime += dtSeconds;
    }
}
