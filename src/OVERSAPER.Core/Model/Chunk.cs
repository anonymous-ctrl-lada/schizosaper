namespace Oversaper.Core.Model;

/// <summary>
/// Блок бесконечного поля 16×16.
/// Блоки создаются по мере необходимости и не хранятся целиком —
/// игра помнит только созданные блоки, открытые клетки и флажки.
/// </summary>
public sealed class Chunk
{
    public const int Size = 16;

    /// <summary>Мины блока.</summary>
    public bool[,] Mines { get; } = new bool[Size, Size];

    /// <summary>Особые клетки — ящики с предметами.</summary>
    public bool[,] Supply { get; } = new bool[Size, Size];
}
