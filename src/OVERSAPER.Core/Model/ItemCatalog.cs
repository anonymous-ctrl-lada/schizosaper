namespace Oversaper.Core.Model;

/// <summary>Типы активных предметов.</summary>
public enum ItemType
{
    Scanner,       // Сканер
    Shield,        // Щит
    SafeStep,      // Безопасный шаг
    MineDetector,  // Миноискатель
    Defuser,       // Разминирование
    Seismograph,   // Сейсмограф
}

/// <summary>Словарь предметов: названия, описания, заряды.</summary>
public static class ItemCatalog
{
    public sealed record Info(ItemType Type, string Name, string Description, int Charges);

    public static readonly IReadOnlyList<Info> All = new Info[]
    {
        new(ItemType.Scanner,      "Сканер",          "Показывает мины в квадрате 5×5 вокруг выбранной клетки.", 3),
        new(ItemType.Shield,       "Щит",             "Гасит один взрыв: жизнь не теряется.", 1),
        new(ItemType.SafeStep,     "Безопасный шаг",  "Открывает одну гарантированно безопасную клетку на краю открытой области.", 3),
        new(ItemType.MineDetector, "Миноискатель",    "Ставит флажки на все очевидные мины в видимой области. Зарядов нет: каждый найденный миноискатель — одно использование.", 1),
        new(ItemType.Defuser,      "Разминирование",  "Проверяет выбранную закрытую клетку: мина — обезврежена, клетка открывается; мины нет — клетка просто открывается.", 2),
        new(ItemType.Seismograph, "Сейсмограф",      "На 8 секунд подсвечивает клетки с самым большим числом мин рядом.", 2),
    };

    /// <summary>Стартовый набор по умолчанию.</summary>
    public static readonly IReadOnlyList<ItemType> DefaultItems =
        new[] { ItemType.Scanner, ItemType.Shield, ItemType.SafeStep };

    /// <summary>Готовые наборы предметов.</summary>
    public static readonly IReadOnlyDictionary<string, ItemType[]> Presets = new Dictionary<string, ItemType[]>
    {
        ["Разведчик"] = new[] { ItemType.Scanner, ItemType.SafeStep },
        ["Защитник"]  = new[] { ItemType.Shield, ItemType.Defuser, ItemType.SafeStep },
        ["Мастер"]    = new[] { ItemType.MineDetector, ItemType.Seismograph, ItemType.Defuser },
    };

    public static Info Get(ItemType type) => All.First(i => i.Type == type);

    public static string Name(ItemType type) => Get(type).Name;

    public static int InitialCharges(ItemType type) => Get(type).Charges;

    /// <summary>
    /// Подпись к числу зарядов: у миноискателя зарядов нет — считаются
    /// использования (по одному за каждый найденный миноискатель).
    /// </summary>
    public static string ChargesText(ItemType type, int charges) => type switch
    {
        ItemType.MineDetector => charges switch
        {
            1 => "1 использование",
            >= 2 and <= 4 => $"{charges} использования",
            _ => $"{charges} использований",
        },
        _ => charges switch
        {
            1 => "1 заряд",
            >= 2 and <= 4 => $"{charges} заряда",
            _ => $"{charges} зарядов",
        },
    };
}

/// <summary>Слот предмета с числом зарядов.</summary>
public sealed class ItemSlot
{
    public ItemType Type { get; }
    public int Charges { get; internal set; }

    public ItemSlot(ItemType type, int charges)
    {
        Type = type;
        Charges = charges;
    }
}
