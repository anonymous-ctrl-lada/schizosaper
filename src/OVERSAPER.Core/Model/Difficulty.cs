namespace Oversaper.Core.Model;

/// <summary>Уровни плотности мин: от лёгкого к сложному.</summary>
public enum DifficultyLevel { Nub = 0, Pro = 1, Hacker = 2, God = 3 }

/// <summary>Справочник уровней плотности: названия и параметры генерации.</summary>
public static class DifficultyCatalog
{
    public sealed record Info(DifficultyLevel Level, string Name, string Description, double Density);

    /// <summary>
    /// Плотности классического «Сапёра»: Новичок 10/81 ≈ 12,35%,
    /// Любитель 40/256 ≈ 15,62%, Профессионал 99/480 ≈ 20,62%,
    /// Мастер 180/720 = 25,00%. Плотность фиксирована на весь забег,
    /// поле бесконечное — поэтому игра не становится легче.
    /// </summary>
    public static readonly IReadOnlyList<Info> All = new Info[]
    {
        new(DifficultyLevel.Nub,    "Нуб",   "как «Новичок»: 10 мин на поле 9×9",     0.1235),
        new(DifficultyLevel.Pro,    "Про",   "как «Любитель»: 40 мин на поле 16×16",  0.1562),
        new(DifficultyLevel.Hacker, "Хакер", "как «Профессионал»: 99 мин на 16×30",   0.2062),
        new(DifficultyLevel.God,    "Бог",   "как «Мастер»: 180 мин на поле 24×30",  0.2500),
    };

    public static Info Get(DifficultyLevel level) => All[(int)level];

    public static string Name(DifficultyLevel level) => Get(level).Name;

    /// <summary>
    /// Сколько предметов можно взять в забег: чем выше плотность мин,
    /// тем меньше предметов. Нуб — 3, Про — 2, Хакер — 1, Бог — 0 (без предметов).
    /// </summary>
    public static int MaxItems(DifficultyLevel level) => level switch
    {
        DifficultyLevel.Nub => 3,
        DifficultyLevel.Pro => 2,
        DifficultyLevel.Hacker => 1,
        _ => 0,
    };

    /// <summary>
    /// Шанс, что ящик выдаст предмет (в процентах): Нуб — 70%, Про — 30%,
    /// Хакер — 10%, Бог — без предметов. Не выпавший предмет — ящик приносит
    /// только очки.
    /// </summary>
    public static int CrateItemChancePercent(DifficultyLevel level) => level switch
    {
        DifficultyLevel.Nub => 70,
        DifficultyLevel.Pro => 30,
        DifficultyLevel.Hacker => 10,
        _ => 0,
    };

    /// <summary>Короткая подпись с процентом: «Нуб — ~12%», «Бог — 25%».</summary>
    public static string PercentText(DifficultyLevel level)
    {
        double p = Get(level).Density * 100;
        return Math.Abs(p - Math.Round(p)) < 0.005 ? $"{p:0}%" : $"~{p:0}%";
    }
}
