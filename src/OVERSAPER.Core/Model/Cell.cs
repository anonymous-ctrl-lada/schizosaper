namespace Oversaper.Core.Model;

/// <summary>Координаты клетки в бесконечном мире.</summary>
public readonly record struct Cell(int X, int Y)
{
    /// <summary>Точка старта — центр стартового блока.</summary>
    public static readonly Cell Start = new(Chunk.Size / 2, Chunk.Size / 2);

    /// <summary>Расстояние Чебышёва (в клетках).</summary>
    public int DistanceTo(Cell other) => Math.Max(Math.Abs(X - other.X), Math.Abs(Y - other.Y));
}
