using NUnit.Framework;
using Oversaper.Core.Model;

namespace Oversaper.Tests;

/// <summary>Помощники для тестов модели.</summary>
public static class TestHelper
{
    public static GameModel New(int seed, params ItemType[] items)
    {
        var m = new GameModel();
        m.StartNewGame(seed, items.Length > 0 ? items.ToList() : null);
        return m;
    }

    /// <summary>Все мины в квадрате 0..79 на расстоянии не меньше minDist от старта.</summary>
    public static List<(int x, int y)> Mines(GameModel m, int minDist = 3, int size = 80)
    {
        var result = new List<(int x, int y)>();
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                if (m.IsMine(x, y) && Math.Max(Math.Abs(x - Cell.Start.X), Math.Abs(y - Cell.Start.Y)) >= minDist)
                    result.Add((x, y));
        return result;
    }

    /// <summary>Первая мина не ближе minDist от старта.</summary>
    public static (int x, int y) FindMine(GameModel m, int minDist = 3) => Mines(m, minDist)[0];
}

[TestFixture]
public class GameModelTests
{
    [Test]
    public void FirstClick_IsAlwaysSafe()
    {
        // первый клик всегда безопасен: не мина, без потерь, вокруг тоже нет мин
        for (int seed = 1; seed <= 25; seed++)
            for (int i = 0; i < 6; i++)
            {
                var m = TestHelper.New(seed);
                int x = 3 + (seed * 7 + i * 11) % 10;
                int y = 3 + (seed * 13 + i * 5) % 10;
                m.OpenCell(x, y);
                Assert.That(m.Lives, Is.EqualTo(3), $"seed={seed}, клик=({x},{y})");
                Assert.That(m.IsOpened(x, y), Is.True, $"seed={seed}, клик=({x},{y})");
                Assert.That(m.State, Is.EqualTo(GameState.Playing));
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                        Assert.That(m.IsMine(x + dx, y + dy), Is.False,
                            $"мина в зоне первого клика seed={seed} ({x + dx},{y + dy})");
            }
    }

    [Test]
    public void OpenEmptyCell_RevealsNeighbors()
    {
        var m = TestHelper.New(7);
        m.OpenCell(8, 8); // первый клик всегда открывает пустую клетку
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
                Assert.That(m.IsOpened(8 + dx, 8 + dy), Is.True, $"({8 + dx},{8 + dy})");
        Assert.That(m.OpenedCount, Is.GreaterThanOrEqualTo(9));
        Assert.That(m.Score, Is.GreaterThan(0));
    }

    [Test]
    public void Mine_TakesLife_AndGameContinues()
    {
        var m = TestHelper.New(42);
        m.OpenCell(8, 8);
        var mines = TestHelper.Mines(m);
        Assert.That(mines.Count, Is.GreaterThanOrEqualTo(3));

        m.OpenCell(mines[0].x, mines[0].y);
        Assert.That(m.Lives, Is.EqualTo(2));
        Assert.That(m.IsExplodedMine(mines[0].x, mines[0].y), Is.True, "мина помечается на поле");
        Assert.That(m.State, Is.EqualTo(GameState.Playing), "игра продолжается");

        // повторное открытие той же мины не взрывает её снова
        m.OpenCell(mines[0].x, mines[0].y);
        Assert.That(m.Lives, Is.EqualTo(2));

        m.OpenCell(mines[1].x, mines[1].y);
        Assert.That(m.Lives, Is.EqualTo(1));
        Assert.That(m.State, Is.EqualTo(GameState.Playing));

        m.OpenCell(mines[2].x, mines[2].y);
        Assert.That(m.Lives, Is.EqualTo(0));
        Assert.That(m.State, Is.EqualTo(GameState.GameOver));
    }

    [Test]
    public void Flag_BlocksOpening()
    {
        var m = TestHelper.New(11);
        m.OpenCell(8, 8);
        var mine = TestHelper.FindMine(m);

        m.ToggleFlag(mine.x, mine.y);
        m.OpenCell(mine.x, mine.y);
        Assert.That(m.IsOpened(mine.x, mine.y), Is.False, "флажок блокирует открытие");
        Assert.That(m.IsFlagged(mine.x, mine.y), Is.True);
        Assert.That(m.Lives, Is.EqualTo(3));

        // сняли флажок — открытие снова работает
        m.ToggleFlag(mine.x, mine.y);
        m.OpenCell(mine.x, mine.y);
        Assert.That(m.Lives, Is.EqualTo(2));
    }

    [Test]
    public void SameSeed_ProducesSameField()
    {
        var a = TestHelper.New(777);
        var b = TestHelper.New(777);
        a.OpenCell(8, 8);
        b.OpenCell(8, 8);
        for (int y = -32; y < 48; y++)
            for (int x = -32; x < 48; x++)
                Assert.That(a.IsMine(x, y), Is.EqualTo(b.IsMine(x, y)), $"({x},{y})");
        Assert.That(a.OpenedCount, Is.EqualTo(b.OpenedCells.Count));
        Assert.That(a.Score, Is.EqualTo(b.Score));

        // другой сид — другое поле
        var c = TestHelper.New(778);
        c.OpenCell(8, 8);
        bool differs = false;
        for (int y = -32; y < 48 && !differs; y++)
            for (int x = -32; x < 48 && !differs; x++)
                if (a.IsMine(x, y) != c.IsMine(x, y)) differs = true;
        Assert.That(differs, Is.True);
    }

    [Test]
    public void PendingOpens_AreProcessedWithBudget()
    {
        // большая волна раскрытия ограничивается по клеткам за вызов
        GameModel? m = null;
        for (int seed = 1; seed <= 200 && m is null; seed++)
        {
            var t = TestHelper.New(seed);
            t.OpenCell(8, 8);
            if (t.PendingCount > 0) m = t;
        }
        Assert.That(m, Is.Not.Null, "не нашли большую волну раскрытия");
        int openedBefore = m!.OpenedCount;
        int guard = 0;
        while (m.PendingCount > 0 && guard++ < 100)
            m.ProcessPendingOpens(50);
        Assert.That(m.OpenedCount, Is.GreaterThan(openedBefore));
        Assert.That(m.PendingCount, Is.EqualTo(0));
        Assert.That(m.State, Is.EqualTo(GameState.Playing));
        // ни одной открытой мины в волне
        foreach (var c in m.OpenedCells)
            Assert.That(m.IsMine(c.X, c.Y), Is.False);
    }

    [Test]
    public void PauseResume_AndTick()
    {
        var m = TestHelper.New(19);
        m.OpenCell(8, 8);
        m.Pause();
        Assert.That(m.State, Is.EqualTo(GameState.Paused));
        m.Tick(5); // на паузе время не идёт
        m.Resume();
        Assert.That(m.State, Is.EqualTo(GameState.Playing));
        m.Tick(2);
        m.Tick(3);
        // время игры шло — проверяем через сейсмограф
        var s = TestHelper.New(19, ItemType.Seismograph);
        s.OpenCell(8, 8);
        Assert.That(s.UseItem(0, 8, 8), Is.True);
        s.Tick(7);
        Assert.That(s.SeismographActive, Is.True, "сейсмограф ещё активен");
        s.Tick(2);
        Assert.That(s.SeismographActive, Is.False, "сейсмограф выключился");
    }

    // ===================== Аккорд =====================

    /// <summary>Открытая клетка с цифрой 1, рядом с ней ровно одна мина и хотя бы
    /// один закрытый не-минный сосед (цель для аккорда).</summary>
    private static (GameModel m, int cx, int cy, int mx, int my)? FindNumberOne(int maxSeed = 400)
    {
        for (int seed = 1; seed <= maxSeed; seed++)
        {
            var m = TestHelper.New(seed);
            m.OpenCell(8, 8);
            foreach (var c in m.OpenedCells)
            {
                if (m.AdjacentMines(c.X, c.Y) != 1) continue;
                int mx = 0, my = 0, found = 0;
                bool hasTarget = false;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dy == 0) continue;
                        int nx = c.X + dx, ny = c.Y + dy;
                        if (m.IsMine(nx, ny)) { mx = nx; my = ny; found++; }
                        else if (!m.IsOpened(nx, ny)) hasTarget = true;
                    }
                if (found == 1 && hasTarget) return (m, c.X, c.Y, mx, my);
            }
        }
        return null;
    }

    [Test]
    public void Chord_WithCorrectFlag_OpensNeighborsSafely()
    {
        var found = FindNumberOne();
        Assert.That(found, Is.Not.Null, "не нашли поле с подходящей цифрой 1");

        var (m, cx, cy, mx, my) = found!.Value;
        m.ToggleFlag(mx, my); // правильный флажок на единственной мине

        int opened = m.Chord(cx, cy);
        Assert.That(opened, Is.GreaterThan(0), "соседи открылись");
        Assert.That(m.Lives, Is.EqualTo(3), "взрывов нет");
        Assert.That(m.IsFlagged(mx, my), Is.True, "флажок на месте");

        // вокруг цифры всё открыто, кроме отмеченной мины
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dy == 0) continue;
                if (dx == mx - cx && dy == my - cy) continue;
                Assert.That(m.IsOpened(cx + dx, cy + dy), Is.True, $"({cx + dx},{cy + dy})");
            }
    }

    [Test]
    public void Chord_WithWrongFlag_Explodes()
    {
        var found = FindNumberOne();
        Assert.That(found, Is.Not.Null, "не нашли поле с подходящей цифрой 1");

        var (m, cx, cy, mx, my) = found!.Value;
        // ищем закрытый сосед не-мину и ставим флажок НЕ ТУДА
        int wx = 0, wy = 0;
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int nx = cx + dx, ny = cy + dy;
                if ((dx != 0 || dy != 0) && !m.IsMine(nx, ny) && !m.IsOpened(nx, ny)) { wx = nx; wy = ny; }
            }
        m.ToggleFlag(wx, wy); // неверный флажок: «известных» мин снова 1 == цифра

        m.Chord(cx, cy);
        Assert.That(m.Lives, Is.EqualTo(2), "неверный флажок — аккорд взрывает настоящую мину");
        Assert.That(m.IsRevealedMine(mx, my), Is.True, "мина вскрыта");
        Assert.That(m.State, Is.EqualTo(GameState.Playing), "жизни остались — игра продолжается");
    }

    [Test]
    public void Chord_WithoutKnownMines_DoesNothing()
    {
        var found = FindNumberOne();
        Assert.That(found, Is.Not.Null, "не нашли поле с подходящей цифрой 1");

        var (m, cx, cy, mx, my) = found!.Value;
        int before = m.OpenedCount;
        Assert.That(m.Chord(cx, cy), Is.EqualTo(0), "известных мин нет — аккорд молчит");
        Assert.That(m.OpenedCount, Is.EqualTo(before));
        Assert.That(m.Lives, Is.EqualTo(3));
        // по закрытой клетке и пустой открытой аккорд тоже ничего не делает
        Assert.That(m.Chord(mx, my), Is.EqualTo(0));
        Assert.That(m.Lives, Is.EqualTo(3), "закрытую клетку клик-аккорд не открывает");
    }

    [Test]
    public void Chord_RevealedMineCountsAsKnown()
    {
        var found = FindNumberOne();
        Assert.That(found, Is.Not.Null, "не нашли поле с подходящей цифрой 1");

        var (m, cx, cy, mx, my) = found!.Value;
        m.OpenCell(mx, my); // наступаем на мину — она становится известной (−1 жизнь)
        Assert.That(m.Lives, Is.EqualTo(2));

        int opened = m.Chord(cx, cy);
        Assert.That(opened, Is.GreaterThan(0), "вскрытая мина считается известной — соседи открылись");
        Assert.That(m.Lives, Is.EqualTo(2), "повторного взрыва нет");
        Assert.That(m.IsOpened(mx, my) || m.IsRevealedMine(mx, my), Is.True, "мина помечена");
    }
}
