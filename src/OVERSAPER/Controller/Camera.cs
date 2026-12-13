using Oversaper.Core.Model;

namespace Oversaper.Controller;

/// <summary>
/// Камера: масштаб и сдвиг поля.
/// Относится к представлению и контроллеру, но не к модели.
/// </summary>
public sealed class Camera
{
    public const float MinCell = 10f, MaxCell = 64f, BaseCell = 32f;

    /// <summary>Центр вида в мировых координатах (в клетках).</summary>
    public double CenterX { get; private set; } = Cell.Start.X + 0.5;

    public double CenterY { get; private set; } = Cell.Start.Y + 0.5;

    /// <summary>Размер клетки в пикселях.</summary>
    public float CellSize { get; private set; } = BaseCell;

    public float ZoomPercent => CellSize / BaseCell * 100f;

    public void Pan(double dxCells, double dyCells)
    {
        CenterX += dxCells;
        CenterY += dyCells;
    }

    /// <summary>Приближение/отдаление с сохранением точки под курсором.</summary>
    public void ZoomAt(float sx, float sy, float factor, int viewportWidth, int viewportHeight)
    {
        double wx = CenterX + (sx - viewportWidth / 2f) / CellSize;
        double wy = CenterY + (sy - viewportHeight / 2f) / CellSize;
        CellSize = Math.Clamp(CellSize * factor, MinCell, MaxCell);
        CenterX = wx - (sx - viewportWidth / 2f) / CellSize;
        CenterY = wy - (sy - viewportHeight / 2f) / CellSize;
    }

    public void ZoomCenter(float factor, int viewportWidth, int viewportHeight)
        => ZoomAt(viewportWidth / 2f, viewportHeight / 2f, factor, viewportWidth, viewportHeight);

    /// <summary>Экранная точка (в координатах видимой области) в клетку мира.</summary>
    public (int x, int y) ScreenToCell(float sx, float sy, int viewportWidth, int viewportHeight)
    {
        double wx = CenterX + (sx - viewportWidth / 2f) / CellSize;
        double wy = CenterY + (sy - viewportHeight / 2f) / CellSize;
        return ((int)Math.Floor(wx), (int)Math.Floor(wy));
    }

    public void CenterOnStart()
    {
        CenterX = Cell.Start.X + 0.5;
        CenterY = Cell.Start.Y + 0.5;
        CellSize = BaseCell;
    }
}
