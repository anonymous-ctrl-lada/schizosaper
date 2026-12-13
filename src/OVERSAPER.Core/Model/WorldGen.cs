namespace Oversaper.Core.Model;

/// <summary>
/// Детерминированная генерация мира: содержимое блока зависит только
/// от зерна игры и координат блока, поэтому поле стабильно и тестируется.
/// </summary>
public static class WorldGen
{
    public const int Size = Chunk.Size;

    /// <summary>
    /// Плотность мин фиксирована на весь забег и равна плотности классического
    /// «Сапёра» соответствующего уровня: 12,35% / 15,62% / 20,62% / 25%.
    /// </summary>
    public static double GetDensity(int chunkX, int chunkY, DifficultyLevel level = DifficultyLevel.Pro)
        => DifficultyCatalog.Get(level).Density;

    /// <summary>
    /// Создаёт блок поля. Клетки из safeZone гарантированно без мин —
    /// так обеспечивается безопасность первого клика.
    /// </summary>
    public static Chunk Generate(int seed, int chunkX, int chunkY, IReadOnlySet<Cell>? safeZone,
        DifficultyLevel level = DifficultyLevel.Pro)
    {
        var chunk = new Chunk();
        var rng = new Random(Hash(seed, chunkX, chunkY));
        double density = GetDensity(chunkX, chunkY, level);

        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                var world = new Cell(chunkX * Size + x, chunkY * Size + y);
                if (safeZone is not null && safeZone.Contains(world))
                    continue; // стартовая зона без мин
                chunk.Mines[x, y] = rng.NextDouble() < density;
            }

        // Особые клетки — ящики с предметами (никогда не на минах).
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
                if (!chunk.Mines[x, y] && rng.NextDouble() < 0.007)
                    chunk.Supply[x, y] = true;

        return chunk;
    }

    /// <summary>Стабильное перемешивание зерна и координат блока.</summary>
    public static int Hash(int seed, int x, int y)
    {
        unchecked
        {
            uint h = (uint)seed;
            h = h * 374761393U + (uint)x * 668265263U + (uint)y * 2246822519U;
            h = (h ^ (h >> 13)) * 1274126177U;
            return (int)(h ^ (h >> 16));
        }
    }
}
