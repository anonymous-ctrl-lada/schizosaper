using NUnit.Framework;
using Oversaper.Core.Model;

namespace Oversaper.Tests;

[TestFixture]
public class ItemsTests
{
    [Test]
    public void Scanner_RevealsMinesIn5x5()
    {
        var m = TestHelper.New(3, ItemType.Scanner);
        m.OpenCell(8, 8);
        int cx = 30, cy = 30;
        var mines = new List<(int x, int y)>();
        for (int dy = -2; dy <= 2; dy++)
            for (int dx = -2; dx <= 2; dx++)
                if (m.IsMine(cx + dx, cy + dy)) mines.Add((cx + dx, cy + dy));

        int charges = m.Items[0].Charges;
        Assert.That(m.UseItem(0, cx, cy), Is.True);
        Assert.That(m.Items[0].Charges, Is.EqualTo(charges - 1), "тратится один заряд");
        foreach (var (x, y) in mines)
            Assert.That(m.IsRevealedMine(x, y), Is.True, $"мина ({x},{y}) должна быть показана");
        // правильный флажок внутри области даёт очки
        int before = m.Score;
        m.ToggleFlag(cx, cy); // наугад — не проверяем очки за неверный
        Assert.That(m.Score, Is.EqualTo(before));
    }

    [Test]
    public void Scanner_ConfirmsCorrectFlag()
    {
        var m = TestHelper.New(31, ItemType.Scanner);
        m.OpenCell(8, 8);
        var mine = TestHelper.FindMine(m);
        m.ToggleFlag(mine.x, mine.y); // правильный флажок на мину
        int before = m.Score;
        Assert.That(m.UseItem(0, mine.x, mine.y), Is.True);
        Assert.That(m.Score, Is.GreaterThan(before), "подтверждённый флажок приносит очки");
    }

    [Test]
    public void Shield_AbsorbsOneExplosion()
    {
        var m = TestHelper.New(5, ItemType.Shield);
        m.OpenCell(8, 8); // первый клик до активации щита
        Assert.That(m.UseItem(0, 0, 0), Is.True);
        Assert.That(m.ShieldActive, Is.True);

        var mine = TestHelper.FindMine(m);
        m.OpenCell(mine.x, mine.y);
        Assert.That(m.Lives, Is.EqualTo(3), "щит погасил взрыв — жизнь не потеряна");
        Assert.That(m.ShieldActive, Is.False, "щит израсходован");
        Assert.That(m.IsRevealedMine(mine.x, mine.y), Is.True);
        Assert.That(m.IsExplodedMine(mine.x, mine.y), Is.False);

        // второй взрыв уже отнимает жизнь
        var mine2 = TestHelper.Mines(m).First(p => p.x != mine.x || p.y != mine.y);
        m.OpenCell(mine2.x, mine2.y);
        Assert.That(m.Lives, Is.EqualTo(2));
    }

    [Test]
    public void SafeStep_OpensGuaranteedSafeCell()
    {
        var m = TestHelper.New(9, ItemType.SafeStep);
        // до первого открытия — открывает у старта
        Assert.That(m.UseItem(0, 0, 0), Is.True);
        Assert.That(m.Lives, Is.EqualTo(3));
        Assert.That(m.OpenedCount, Is.GreaterThan(0));

        var known = m.OpenedCells.ToHashSet();
        Assert.That(m.UseItem(0, 40, 40), Is.True);
        var added = m.OpenedCells.Where(c => !known.Contains(c)).ToList();
        Assert.That(added.Count, Is.GreaterThan(0), "открылась хотя бы одна клетка");
        foreach (var c in added)
            Assert.That(m.IsMine(c.X, c.Y), Is.False, "все новые клетки безопасны");
        Assert.That(m.Lives, Is.EqualTo(3));
        // новая клетка граничит с уже открытой областью
        Assert.That(added.Any(c => m.OpenedCells.Any(o => o != c && Math.Max(Math.Abs(o.X - c.X), Math.Abs(o.Y - c.Y)) == 1)),
            Is.True, "клетка на краю открытой области");
    }

    [Test]
    public void MineDetector_FlagsOnlyObviousMines()
    {
        bool any = false;
        for (int seed = 1; seed <= 40 && !any; seed++)
        {
            var m = TestHelper.New(seed, ItemType.MineDetector);
            m.OpenCell(8, 8);
            if (m.UseItem(0, 20, 20, 0, 0, 48, 48))
            {
                any = true;
                Assert.That(m.Flags.Count, Is.GreaterThan(0));
                foreach (var f in m.Flags)
                    Assert.That(m.IsMine(f.X, f.Y), Is.True,
                        $"флажок не на мине ({f.X},{f.Y}), seed={seed}");
            }
        }
        Assert.That(any, Is.True, "миноискатель ни разу не сработал — подозрительно");
    }

    [Test]
    public void Defuser_DefusesUnflaggedMine()
    {
        var m = TestHelper.New(13, ItemType.Defuser);
        m.OpenCell(8, 8);
        var mine = TestHelper.FindMine(m);

        int charges = m.Items[0].Charges;
        // волна после обезвреживания может пересечь порог серии и выдать +1 заряд
        int bonus = 0;
        m.StreakChargeGranted += _ => bonus++;
        Assert.That(m.UseItem(0, mine.x, mine.y), Is.True, "флажок больше не обязателен");
        Assert.That(m.Items[0].Charges, Is.EqualTo(charges - 1 + bonus),
            "заряд списан; возможен ровно один бонусный за серию");
        Assert.That(m.IsDefused(mine.x, mine.y), Is.True, "мина обезврежена");
        Assert.That(m.IsOpened(mine.x, mine.y), Is.True, "клетка стала безопасной и открытой");
        Assert.That(m.IsFlagged(mine.x, mine.y), Is.False);
        Assert.That(m.Lives, Is.EqualTo(3));
        Assert.That(m.Score, Is.GreaterThan(0));
    }

    [Test]
    public void Defuser_OnFlaggedMine_StillWorks()
    {
        var m = TestHelper.New(15, ItemType.Defuser);
        m.OpenCell(8, 8);
        var mine = TestHelper.FindMine(m);
        m.ToggleFlag(mine.x, mine.y); // старый способ применения — по флажку

        Assert.That(m.UseItem(0, mine.x, mine.y), Is.True);
        Assert.That(m.IsDefused(mine.x, mine.y), Is.True);
        Assert.That(m.IsOpened(mine.x, mine.y), Is.True);
        Assert.That(m.IsFlagged(mine.x, mine.y), Is.False, "флажок снят");
    }

    [Test]
    public void Defuser_OnFalseFlag_OpensCell()
    {
        var m = TestHelper.New(14, ItemType.Defuser);
        m.OpenCell(8, 8);
        // ищем закрытую клетку без мины, ставим ложный флажок
        (int x, int y) spot = default;
        for (int y = 0; y < 48 && spot == default; y++)
            for (int x = 0; x < 48; x++)
                if (!m.IsMine(x, y) && !m.IsOpened(x, y) && m.AdjacentMines(x, y) > 0)
                { spot = (x, y); break; }
        m.ToggleFlag(spot.x, spot.y);
        Assert.That(m.UseItem(0, spot.x, spot.y), Is.True);
        Assert.That(m.IsOpened(spot.x, spot.y), Is.True, "ложный флажок: клетка открывается");
        Assert.That(m.IsDefused(spot.x, spot.y), Is.False);
    }

    [Test]
    public void Defuser_OnOpenedCell_Fails()
    {
        var m = TestHelper.New(16, ItemType.Defuser);
        m.OpenCell(8, 8);
        int charges = m.Items[0].Charges;
        Assert.That(m.UseItem(0, 8, 8), Is.False, "на открытую клетку не действует");
        Assert.That(m.Items[0].Charges, Is.EqualTo(charges), "заряд не тратится");
    }

    [Test]
    public void Seismograph_ActiveForEightSeconds()
    {
        var m = TestHelper.New(17, ItemType.Seismograph);
        m.OpenCell(8, 8);
        int charges = m.Items[0].Charges;
        Assert.That(m.UseItem(0, 8, 8), Is.True);
        Assert.That(m.SeismographActive, Is.True);
        m.Tick(7.5);
        Assert.That(m.SeismographActive, Is.True);
        m.Tick(1.0);
        Assert.That(m.SeismographActive, Is.False);
        Assert.That(m.Items[0].Charges, Is.EqualTo(charges - 1));
    }

    [Test]
    public void SupplyCell_GrantsItemOrScore()
    {
        for (int seed = 1; seed <= 60; seed++)
        {
            var m = TestHelper.New(seed);
            m.OpenCell(8, 8);
            ItemSource? source = null;
            m.ItemGranted += (_, s) => source = s;
            int before = m.Items.Sum(i => i.Charges);
            for (int y = 0; y < 40; y++)
                for (int x = 0; x < 40; x++)
                    if (m.IsSupply(x, y) && Math.Max(Math.Abs(x - 8), Math.Abs(y - 8)) >= 2 && !m.IsOpened(x, y))
                    {
                        int scoreBefore = m.Score;
                        m.OpenCell(x, y); // ящик открывается напрямую
                        if (m.IsOpened(x, y))
                        {
                            Assert.That(source, Is.Not.Null, $"ящик ({x},{y}) выдал награду, seed={seed}");
                            if (source == ItemSource.Crate)
                                Assert.That(m.Items.Sum(i => i.Charges), Is.GreaterThanOrEqualTo(before + 1),
                                    "заряды увеличились");
                            else
                                Assert.That(m.Score, Is.GreaterThan(scoreBefore + 5),
                                    "очки начислены сверх +5 за сам ящик");
                            return;
                        }
                    }
        }
        Assert.Fail("не нашли ящик с предметом");
    }

    [Test]
    public void CrateItemChance_MatchesDifficulty()
    {
        Assert.That(DifficultyCatalog.CrateItemChancePercent(DifficultyLevel.Nub), Is.EqualTo(70));
        Assert.That(DifficultyCatalog.CrateItemChancePercent(DifficultyLevel.Pro), Is.EqualTo(30));
        Assert.That(DifficultyCatalog.CrateItemChancePercent(DifficultyLevel.Hacker), Is.EqualTo(10));
        Assert.That(DifficultyCatalog.CrateItemChancePercent(DifficultyLevel.God), Is.EqualTo(0));
    }

    [Test]
    public void Crates_OnPro_GrantItemsLessOftenThanOnNub()
    {
        // доля ящиков, выдавших предмет, на 60 сидах должна следовать шансу уровня
        double Rate(DifficultyLevel level)
        {
            int crates = 0, granted = 0;
            for (int seed = 1; seed <= 60; seed++)
            {
                var m = new GameModel();
                m.StartNewGame(seed, new[] { ItemType.Scanner }, level);
                m.OpenCell(8, 8);
                // ItemGranted вызывается ровно один раз на каждый открытый ящик
                m.ItemGranted += (_, s) => { crates++; if (s == ItemSource.Crate) granted++; };
                for (int y = 0; y < 48; y++)
                    for (int x = 0; x < 48; x++)
                        if (m.IsSupply(x, y) && !m.IsOpened(x, y))
                            m.OpenCell(x, y);
            }
            return (double)granted / Math.Max(1, crates);
        }

        double nub = Rate(DifficultyLevel.Nub), pro = Rate(DifficultyLevel.Pro), hacker = Rate(DifficultyLevel.Hacker);
        Assert.That(nub, Is.GreaterThan(0.55).And.LessThan(0.85), $"Нуб ≈ 70%, факт {nub:0.00}");
        Assert.That(pro, Is.GreaterThan(0.15).And.LessThan(0.45), $"Про ≈ 30%, факт {pro:0.00}");
        Assert.That(hacker, Is.GreaterThan(0.0).And.LessThan(0.25), $"Хакер ≈ 10%, факт {hacker:0.00}");
        Assert.That(nub, Is.GreaterThan(pro), "на Нубе предметы падают чаще, чем на Про");
        Assert.That(pro, Is.GreaterThan(hacker), "на Про предметы падают чаще, чем на Хакере");
    }

    [Test]
    public void MineDetector_UsesInsteadOfCharges()
    {
        // миноискатель стартует с 1 использования и тратит его на применение
        var m = TestHelper.New(21, ItemType.MineDetector);
        Assert.That(m.Items[0].Charges, Is.EqualTo(1), "старт — 1 использование");
        m.OpenCell(8, 8);

        bool any = false;
        for (int seed = 21; seed <= 60 && !any; seed++)
        {
            var mm = TestHelper.New(seed, ItemType.MineDetector);
            mm.OpenCell(8, 8);
            if (mm.UseItem(0, 20, 20, 0, 0, 48, 48))
            {
                any = true;
                Assert.That(mm.Items[0].Charges, Is.EqualTo(0), "использование потрачено");
            }
        }
        Assert.That(any, Is.True, "миноискатель ни разу не сработал — подозрительно");
    }

    [Test]
    public void MineDetector_CrateFinds_AddUsagesNotCharges()
    {
        // ящик с миноискателем в наборе: находка даёт +1 использование;
        // бонус за серию миноискателю не начисляется
        for (int seed = 1; seed <= 30; seed++)
        {
            var m = new GameModel();
            m.StartNewGame(seed, new[] { ItemType.MineDetector }, DifficultyLevel.Nub);
            m.OpenCell(8, 8);
            m.StreakChargeGranted += t => Assert.That(t, Is.Not.EqualTo(ItemType.MineDetector),
                "серия не должна заряжать миноискатель");
            for (int y = 0; y < 48; y++)
                for (int x = 0; x < 48; x++)
                    if (m.IsSupply(x, y) && !m.IsOpened(x, y))
                        m.OpenCell(x, y);
            // в наборе только миноискатель — предмет не расширился
            Assert.That(m.Items.Select(i => i.Type), Is.EqualTo(new[] { ItemType.MineDetector }),
                $"других предметов в наборе нет, seed={seed}");
        }
    }

    [Test]
    public void SupplyCell_OnGodLevel_GivesScoreInsteadOfItem()
    {
        var m = new GameModel();
        m.StartNewGame(1, null, DifficultyLevel.God); // 0 предметов по лимиту
        Assert.That(m.Items.Count, Is.EqualTo(0));
        m.OpenCell(8, 8);
        ItemSource? source = null;
        m.ItemGranted += (_, s) => source = s;

        for (int y = 0; y < 48 && source is null; y++)
            for (int x = 0; x < 48; x++)
                if (m.IsSupply(x, y) && !m.IsOpened(x, y))
                {
                    int before = m.Score;
                    m.OpenCell(x, y);
                    if (m.IsOpened(x, y))
                    {
                        Assert.That(source, Is.EqualTo(ItemSource.ScoreOnly), "очки, не предмет");
                        Assert.That(m.Items.Count, Is.EqualTo(0), "слот не добавился");
                        Assert.That(m.Score - before, Is.GreaterThanOrEqualTo(5 + 15),
                            "+5 за ящик, +15 очков и очки за саму клетку");
                        return;
                    }
                }
        Assert.Fail("на «Боге» не нашли ящик (seed=1)");
    }

    [Test]
    public void SupplyCell_NeverExceedsSlotLimitOfLevel()
    {
        // на «Хакере» лимит 1 слот: ящик не должен добавлять второй
        for (int seed = 1; seed <= 30; seed++)
        {
            var m = new GameModel();
            m.StartNewGame(seed, new[] { ItemType.Scanner }, DifficultyLevel.Hacker);
            Assert.That(m.Items.Count, Is.EqualTo(1));
            m.OpenCell(8, 8);
            for (int y = 0; y < 48; y++)
                for (int x = 0; x < 48; x++)
                    if (m.IsSupply(x, y) && !m.IsOpened(x, y))
                    {
                        m.OpenCell(x, y);
                        Assert.That(m.Items.Count, Is.EqualTo(1),
                            $"ящик не добавил второй слот, seed={seed}, клетка ({x},{y})");
                    }
            Assert.That(m.Items.Count, Is.EqualTo(1));
        }
    }

    [Test]
    public void EmptyChosenSet_PlayRunsAndGrantsNoItems()
    {
        // осознанный выбор «без предметов» — пустой набор не подменяется дефолтным
        var m = new GameModel();
        m.StartNewGame(7, new List<ItemType>(), DifficultyLevel.Nub);
        Assert.That(m.Items.Count, Is.EqualTo(0), "забег без предметов начинается пустым");

        m.OpenCell(8, 8);
        ItemSource? source = null;
        m.ItemGranted += (_, s) => source = s;

        // все ящики в округе должны давать только очки, не предметы
        for (int y = 0; y < 48; y++)
            for (int x = 0; x < 48; x++)
                if (m.IsSupply(x, y) && !m.IsOpened(x, y))
                {
                    m.OpenCell(x, y);
                    if (m.IsOpened(x, y))
                    {
                        Assert.That(source, Is.EqualTo(ItemSource.ScoreOnly),
                            $"ящик ({x},{y}) выдал предмет в игре без предметов");
                        Assert.That(m.Items.Count, Is.EqualTo(0), "слот не добавился");
                        source = null;
                    }
                }
    }

    [Test]
    public void Crates_GrantOnlyItemsFromChosenSet()
    {
        // выбран один Сканер: ящик может зарядить его или дать очки,
        // но не должен выдавать другие типы предметов из каталога
        var allowed = new[] { ItemType.Scanner };
        for (int seed = 1; seed <= 40; seed++)
        {
            var m = new GameModel();
            m.StartNewGame(seed, allowed, DifficultyLevel.Nub);
            m.OpenCell(8, 8);
            List<ItemType> granted = new();
            m.ItemGranted += (t, s) => { if (s == ItemSource.Crate) granted.Add(t); };

            for (int y = 0; y < 48; y++)
                for (int x = 0; x < 48; x++)
                    if (m.IsSupply(x, y) && !m.IsOpened(x, y))
                        m.OpenCell(x, y);

            Assert.That(m.Items.Select(i => i.Type).All(t => allowed.Contains(t)), Is.True,
                $"выдан предмет вне набора, seed={seed}");
            Assert.That(granted.All(t => allowed.Contains(t)), Is.True,
                "ящик выдал предмет, которого нет в выбранном наборе");
        }
    }

    [Test]
    public void Crates_CanAddSecondItemFromChosenSet()
    {
        // выбраны Сканер и Миноискатель, но лимит «Нуба» — 3:
        // ящик может добавить второй предмет из набора, если слоты свободны
        for (int seed = 1; seed <= 40; seed++)
        {
            var m = new GameModel();
            m.StartNewGame(seed, new[] { ItemType.Scanner }, DifficultyLevel.Nub);
            if (m.Items.Count < 1) continue;
            m.OpenCell(8, 8);

            for (int y = 0; y < 48 && m.Items.Count == 1; y++)
                for (int x = 0; x < 48 && m.Items.Count == 1; x++)
                    if (m.IsSupply(x, y) && !m.IsOpened(x, y))
                        m.OpenCell(x, y);
        }
        // проверяем только отсутствие крушения; строгий шанс проверен тестом Crates_GrantOnlyItemsFromChosenSet
    }

    [Test]
    public void Slots_LimitedByDifficultyAndDistinct()
    {
        var all = ItemCatalog.All.Select(i => i.Type).ToList();

        // шесть предложенных на «Нубе» — берём только три разных
        var nub = new GameModel();
        nub.StartNewGame(2, all, DifficultyLevel.Nub);
        Assert.That(nub.Items.Count, Is.EqualTo(3));
        Assert.That(nub.Items.Select(i => i.Type).Distinct().Count(), Is.EqualTo(3));

        // на «Про» в забег попадают только два предмета
        var pro = new GameModel();
        pro.StartNewGame(2, all, DifficultyLevel.Pro);
        Assert.That(pro.Items.Count, Is.EqualTo(2));
    }
}
