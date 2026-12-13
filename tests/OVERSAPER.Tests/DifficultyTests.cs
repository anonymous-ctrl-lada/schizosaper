using NUnit.Framework;
using Oversaper.Core.Model;

namespace Oversaper.Tests;

[TestFixture]
public class DifficultyTests
{
    [Test]
    public void Density_LevelsOrderedFromEasyToHard()
    {
        foreach (int ring in new[] { 0, 3, 8 })
        {
            Assert.That(WorldGen.GetDensity(ring, 0, DifficultyLevel.Nub),
                Is.LessThan(WorldGen.GetDensity(ring, 0, DifficultyLevel.Pro)), $"ring={ring}");
            Assert.That(WorldGen.GetDensity(ring, 0, DifficultyLevel.Pro),
                Is.LessThan(WorldGen.GetDensity(ring, 0, DifficultyLevel.Hacker)), $"ring={ring}");
            Assert.That(WorldGen.GetDensity(ring, 0, DifficultyLevel.Hacker),
                Is.LessThan(WorldGen.GetDensity(ring, 0, DifficultyLevel.God)), $"ring={ring}");
        }
    }

    [Test]
    public void Levels_MatchClassicMinesweeperBoards()
    {
        // 10 мин на 9×9, 40 на 16×16, 99 на 16×30, 180 на 24×30
        Assert.That(DifficultyCatalog.Get(DifficultyLevel.Nub).Density * 81, Is.EqualTo(10).Within(0.5));
        Assert.That(DifficultyCatalog.Get(DifficultyLevel.Pro).Density * 256, Is.EqualTo(40).Within(1));
        Assert.That(DifficultyCatalog.Get(DifficultyLevel.Hacker).Density * 480, Is.EqualTo(99).Within(1));
        Assert.That(DifficultyCatalog.Get(DifficultyLevel.God).Density * 720, Is.EqualTo(180).Within(1));
    }

    [Test]
    public void GameModel_AppliesDifficultyToField()
    {
        int CountMines(GameModel m)
        {
            int n = 0;
            for (int y = 0; y < 16; y++)
                for (int x = 32; x < 128; x++) // кольца 2–7, вдали от зоны безопасности
                    if (m.IsMine(x, y)) n++;
            return n;
        }

        int nub = 0, god = 0;
        for (int seed = 1; seed <= 5; seed++)
        {
            var a = new GameModel();
            a.StartNewGame(seed, null, DifficultyLevel.Nub);
            var b = new GameModel();
            b.StartNewGame(seed, null, DifficultyLevel.God);
            nub += CountMines(a);
            god += CountMines(b);
        }
        Assert.That(god, Is.GreaterThan(nub * 1.6), "на «Боге» мин заметно больше, чем на «Нубе»");
    }

    [Test]
    public void SameSeedAndLevel_ProducesSameField()
    {
        var a = new GameModel();
        a.StartNewGame(55, null, DifficultyLevel.Hacker);
        var b = new GameModel();
        b.StartNewGame(55, null, DifficultyLevel.Hacker);
        bool same = true;
        for (int y = -32; y < 48 && same; y++)
            for (int x = -32; x < 48 && same; x++)
                if (a.IsMine(x, y) != b.IsMine(x, y)) same = false;
        Assert.That(same, Is.True, "одинаковый сид и плотность — одинаковое поле");
    }

    [Test]
    public void MaxItems_HarderLevel_FewerItems()
    {
        // чем сложнее уровень, тем меньше предметов можно взять в забег
        Assert.That(DifficultyCatalog.MaxItems(DifficultyLevel.Nub), Is.EqualTo(3));
        Assert.That(DifficultyCatalog.MaxItems(DifficultyLevel.Pro), Is.EqualTo(2));
        Assert.That(DifficultyCatalog.MaxItems(DifficultyLevel.Hacker), Is.EqualTo(1));
        Assert.That(DifficultyCatalog.MaxItems(DifficultyLevel.God), Is.EqualTo(0));
    }

    [Test]
    public void StartNewGame_ClampsItemsToLevelLimit()
    {
        // передали все три предмета по умолчанию…
        var items = new List<ItemType>(ItemCatalog.DefaultItems);

        var god = new GameModel();
        god.StartNewGame(7, items, DifficultyLevel.God);
        Assert.That(god.Items.Count, Is.EqualTo(0), "на «Боге» играем без предметов");

        var hacker = new GameModel();
        hacker.StartNewGame(7, items, DifficultyLevel.Hacker);
        Assert.That(hacker.Items.Count, Is.EqualTo(1), "на «Хакере» остаётся один предмет");

        var nub = new GameModel();
        nub.StartNewGame(7, items, DifficultyLevel.Nub);
        Assert.That(nub.Items.Count, Is.EqualTo(3), "на «Нубе» доступны все три предмета");
    }
}
