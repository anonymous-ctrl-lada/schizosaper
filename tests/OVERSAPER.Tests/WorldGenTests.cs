using NUnit.Framework;
using Oversaper.Core.Model;

namespace Oversaper.Tests;

[TestFixture]
public class WorldGenTests
{
    private static int CountMines(Chunk c)
    {
        int n = 0;
        for (int y = 0; y < Chunk.Size; y++)
            for (int x = 0; x < Chunk.Size; x++)
                if (c.Mines[x, y]) n++;
        return n;
    }

    [Test]
    public void Density_MatchesClassicTable()
    {
        // плотности классического «Сапёра»: 10/81, 40/256, 99/480, 180/720
        Assert.That(WorldGen.GetDensity(0, 0, DifficultyLevel.Nub), Is.EqualTo(0.1235).Within(0.00005));
        Assert.That(WorldGen.GetDensity(5, 5, DifficultyLevel.Pro), Is.EqualTo(0.1562).Within(0.00005));
        Assert.That(WorldGen.GetDensity(0, 0, DifficultyLevel.Hacker), Is.EqualTo(0.2062).Within(0.00005));
        Assert.That(WorldGen.GetDensity(9, 9, DifficultyLevel.God), Is.EqualTo(0.25).Within(0.00005));

        // плотность одинакова по всему бесконечному полю
        Assert.That(WorldGen.GetDensity(0, 0), Is.EqualTo(WorldGen.GetDensity(40, 40)));

        // эмпирически: на «Про» в блоке 16×16 около 40 мин (как «Любитель»)
        int mines = 0;
        for (int seed = 1; seed <= 10; seed++)
            mines += CountMines(WorldGen.Generate(seed, 2, -3, null, DifficultyLevel.Pro));
        double density = mines / (10.0 * Chunk.Size * Chunk.Size);
        Assert.That(density, Is.EqualTo(0.1562).Within(0.03));
    }

    [Test]
    public void Generation_IsDeterministicBySeed()
    {
        var a = WorldGen.Generate(123, -3, 2, null);
        var b = WorldGen.Generate(123, -3, 2, null);
        for (int y = 0; y < Chunk.Size; y++)
            for (int x = 0; x < Chunk.Size; x++)
            {
                Assert.That(a.Mines[x, y], Is.EqualTo(b.Mines[x, y]));
                Assert.That(a.Supply[x, y], Is.EqualTo(b.Supply[x, y]));
            }

        bool differs = false;
        var c = WorldGen.Generate(124, -3, 2, null);
        for (int y = 0; y < Chunk.Size && !differs; y++)
            for (int x = 0; x < Chunk.Size && !differs; x++)
                if (a.Mines[x, y] != c.Mines[x, y] || a.Supply[x, y] != c.Supply[x, y])
                    differs = true;
        Assert.That(differs, Is.True, "другой сид — другой блок");
    }

    [Test]
    public void SafeZone_RemovesMines()
    {
        var zone = new HashSet<Cell> { new(8, 8), new(9, 8) };
        for (int seed = 1; seed <= 200; seed++)
        {
            var raw = WorldGen.Generate(seed, 0, 0, null);
            if (!raw.Mines[8, 8] && !raw.Mines[9, 8]) continue;
            var safe = WorldGen.Generate(seed, 0, 0, zone);
            Assert.That(safe.Mines[8, 8], Is.False);
            Assert.That(safe.Mines[9, 8], Is.False);
            return;
        }
        Assert.Fail("не нашли сид с миной в зоне безопасности");
    }

    [Test]
    public void SupplyCells_AreNeverMines()
    {
        for (int seed = 1; seed <= 20; seed++)
        {
            var c = WorldGen.Generate(seed, 2, -3, null);
            for (int y = 0; y < Chunk.Size; y++)
                for (int x = 0; x < Chunk.Size; x++)
                    if (c.Supply[x, y])
                        Assert.That(c.Mines[x, y], Is.False, "ящик не может быть миной");
        }
    }
}

[TestFixture]
public class HighScoreStoreTests
{
    [Test]
    public void SaveLoad_RoundTrip()
    {
        string path = Path.Combine(Path.GetTempPath(), $"oversaper_{Guid.NewGuid():N}.json");
        var store = new HighScoreStore(path);
        Assert.That(store.Record.BestScore, Is.EqualTo(0));
        store.Save(new HighScoreRecord { BestScore = 123, HintsShown = true, Difficulty = 3 });

        var store2 = new HighScoreStore(path);
        Assert.That(store2.Record.BestScore, Is.EqualTo(123));
        Assert.That(store2.Record.HintsShown, Is.True);
        Assert.That(store2.Record.Difficulty, Is.EqualTo(3), "выбранная плотность мин сохраняется");
        File.Delete(path);
    }

    [Test]
    public void BestByDifficulty_RoundTrip()
    {
        string path = Path.Combine(Path.GetTempPath(), $"oversaper_{Guid.NewGuid():N}.json");
        var store = new HighScoreStore(path);
        store.Save(new HighScoreRecord
        {
            BestScore = 500,
            BestByDifficulty = new[] { 100, 200, 300, 0 },
        });

        var store2 = new HighScoreStore(path);
        Assert.That(store2.Record.BestFor(DifficultyLevel.Nub), Is.EqualTo(100));
        Assert.That(store2.Record.BestFor(DifficultyLevel.Pro), Is.EqualTo(200));
        Assert.That(store2.Record.BestFor(DifficultyLevel.Hacker), Is.EqualTo(300));
        Assert.That(store2.Record.BestFor(DifficultyLevel.God), Is.EqualTo(0), "на «Боге» ещё нет рекорда");
        File.Delete(path);
    }

    [Test]
    public void BestByDifficulty_OldSettingsFile_DefaultsToZero()
    {
        string path = Path.Combine(Path.GetTempPath(), $"oversaper_{Guid.NewGuid():N}.json");
        // старый файл настроек без поля BestByDifficulty
        File.WriteAllText(path, "{\"BestScore\":77,\"Difficulty\":1}");
        var store = new HighScoreStore(path);
        Assert.That(store.Record.BestFor(DifficultyLevel.Pro), Is.EqualTo(0),
            "старый файл без таблицы — нули, игра не падает");
        store.Record.UpdateBest(DifficultyLevel.Pro, 77);
        Assert.That(store.Record.BestFor(DifficultyLevel.Pro), Is.EqualTo(77));
        File.Delete(path);
    }

    [Test]
    public void GameOver_SavesBestForDifficulty()
    {
        string path = Path.Combine(Path.GetTempPath(), $"oversaper_{Guid.NewGuid():N}.json");
        var store = new HighScoreStore(path);
        var m = new GameModel(store);
        m.StartNewGame(42, null, DifficultyLevel.Hacker);
        m.OpenCell(8, 8);

        foreach (var (x, y) in TestHelper.Mines(m).Take(3))
            m.OpenCell(x, y);

        Assert.That(m.State, Is.EqualTo(GameState.GameOver));
        Assert.That(store.Record.BestFor(DifficultyLevel.Hacker), Is.EqualTo(m.Score),
            "рекорд сохранён под «Хакером»");
        Assert.That(store.Record.BestFor(DifficultyLevel.Pro), Is.EqualTo(0),
            "рекорд «Про» не задет");
        Assert.That(store.Record.BestScore, Is.EqualTo(m.Score));

        var store2 = new HighScoreStore(path);
        Assert.That(store2.Record.BestFor(DifficultyLevel.Hacker), Is.EqualTo(m.Score),
            "после перечитывания файла рекорд на месте");
        File.Delete(path);
    }

    [Test]
    public void CorruptedFile_DoesNotBreakGame()
    {
        string path = Path.Combine(Path.GetTempPath(), $"oversaper_{Guid.NewGuid():N}.json");
        File.WriteAllText(path, "{ это не json");
        var store = new HighScoreStore(path);
        Assert.That(store.Record.BestScore, Is.EqualTo(0));
        File.Delete(path);
    }

    [Test]
    public void GameOver_SavesBestScore()
    {
        string path = Path.Combine(Path.GetTempPath(), $"oversaper_{Guid.NewGuid():N}.json");
        var store = new HighScoreStore(path);
        var m = new GameModel(store);
        m.StartNewGame(42, null);
        m.OpenCell(8, 8);
        Assert.That(m.Score, Is.GreaterThan(0));

        bool ended = false;
        m.GameEnded += (_, _, _) => ended = true;
        foreach (var (x, y) in TestHelper.Mines(m).Take(3))
            m.OpenCell(x, y);

        Assert.That(m.State, Is.EqualTo(GameState.GameOver));
        Assert.That(ended, Is.True);
        Assert.That(store.Record.BestScore, Is.EqualTo(m.Score), "лучший результат сохранён");

        var store2 = new HighScoreStore(path);
        Assert.That(store2.Record.BestScore, Is.EqualTo(m.Score));
        File.Delete(path);
    }
}
