using System.Text.Json;

namespace Oversaper.Core.Model;

/// <summary>Сохраняемые настройки: лучший результат, подсказки, плотность мин.</summary>
public sealed class HighScoreRecord
{
    public int BestScore { get; set; }
    public bool HintsShown { get; set; }

    /// <summary>Выбранная плотность мин: 0 — Нуб, 1 — Про, 2 — Хакер, 3 — Бог.</summary>
    public int Difficulty { get; set; } = 1;

    /// <summary>
    /// Лучший счёт по каждой сложности (индекс — уровень: 0 Нуб, 1 Про, 2 Хакер, 3 Бог).
    /// В старых файлах настроек поля нет — заполняется нулями.
    /// </summary>
    public int[] BestByDifficulty { get; set; } = new int[4];

    /// <summary>Лучший счёт для уровня сложности (устойчиво к коротким массивам).</summary>
    public int BestFor(DifficultyLevel level)
    {
        int i = Array.IndexOf(Enum.GetValues<DifficultyLevel>(), level);
        return BestByDifficulty is { Length: > 0 } best && i < best.Length ? best[i] : 0;
    }

    /// <summary>Обновляет лучший счёт для уровня, если новый счёт больше.</summary>
    public void UpdateBest(DifficultyLevel level, int score)
    {
        int i = Array.IndexOf(Enum.GetValues<DifficultyLevel>(), level);
        if (BestByDifficulty is not { Length: > 0 }) BestByDifficulty = new int[4];
        if (i >= 0 && score > BestByDifficulty[i]) BestByDifficulty[i] = score;
    }

    /// <summary>Музыка включена (в старых файлах настроек поля нет — по умолчанию вкл).</summary>
    public bool MusicOn { get; set; } = true;

    /// <summary>Короткие звуки включены.</summary>
    public bool SoundsOn { get; set; } = true;

    /// <summary>Громкость музыки в процентах (0–100).</summary>
    public int MusicVolume { get; set; } = 100;

    /// <summary>Громкость коротких звуков в процентах (0–100).</summary>
    public int SoundsVolume { get; set; } = 100;
}

/// <summary>
/// Хранение лучшего результата и настроек в JSON-файле.
/// Путь передаётся снаружи, поэтому легко покрывается тестами.
/// </summary>
public sealed class HighScoreStore
{
    private readonly string _path;

    public HighScoreRecord Record { get; private set; } = new();

    public HighScoreStore(string path)
    {
        _path = path;
        Load();
    }

    public static HighScoreStore CreateDefault() => new(DefaultPath);

    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OVERSAPER", "settings.json");

    private void Load()
    {
        try
        {
            if (File.Exists(_path))
                Record = JsonSerializer.Deserialize<HighScoreRecord>(File.ReadAllText(_path)) ?? new HighScoreRecord();
        }
        catch
        {
            // повреждённый файл — используем значения по умолчанию
        }
    }

    public void Save(HighScoreRecord record)
    {
        Record = record;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(record, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
            // сохранить не удалось — не критично для игры
        }
    }
}
