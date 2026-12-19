namespace DotArena.Engine.Simulation;

/// <summary>
/// A uniform-grid broad phase rebuilt each tick in O(n). Queries return candidate indices from the cells that
/// overlap the query square; callers apply the exact circle test.
/// </summary>
internal sealed class SpatialGrid
{
    private readonly int _cellSize;
    private readonly int _columns;
    private readonly int _rows;
    private readonly int[] _cellStart;
    private readonly int[] _items;

    private SpatialGrid(int cellSize, int columns, int rows, int[] cellStart, int[] items)
    {
        _cellSize = cellSize;
        _columns = columns;
        _rows = rows;
        _cellStart = cellStart;
        _items = items;
    }

    public static SpatialGrid Build(
        IReadOnlyList<DotState> dots,
        int width,
        int height,
        int cellSize,
        Func<DotState, bool> include)
    {
        var columns = Math.Max(1, (width / cellSize) + 1);
        var rows = Math.Max(1, (height / cellSize) + 1);
        var counts = new int[(columns * rows) + 1];
        var cells = new int[dots.Count];
        for (var i = 0; i < dots.Count; i++)
        {
            if (!include(dots[i]))
            {
                cells[i] = -1;
                continue;
            }

            var cell = Cell(dots[i].X, dots[i].Y, cellSize, columns, rows);
            cells[i] = cell;
            counts[cell + 1]++;
        }

        for (var c = 1; c < counts.Length; c++)
        {
            counts[c] += counts[c - 1];
        }

        var cellStart = (int[])counts.Clone();
        var items = new int[counts[^1]];
        for (var i = 0; i < dots.Count; i++)
        {
            if (cells[i] >= 0)
            {
                items[counts[cells[i]]++] = i;
            }
        }

        return new SpatialGrid(cellSize, columns, rows, cellStart, items);
    }

    public IEnumerable<int> Candidates(int x, int y, int radius)
    {
        var minCol = Math.Clamp((x - radius) / _cellSize, 0, _columns - 1);
        var maxCol = Math.Clamp((x + radius) / _cellSize, 0, _columns - 1);
        var minRow = Math.Clamp((y - radius) / _cellSize, 0, _rows - 1);
        var maxRow = Math.Clamp((y + radius) / _cellSize, 0, _rows - 1);
        for (var row = minRow; row <= maxRow; row++)
        {
            for (var col = minCol; col <= maxCol; col++)
            {
                var cell = (row * _columns) + col;
                for (var i = _cellStart[cell]; i < _cellStart[cell + 1]; i++)
                {
                    yield return _items[i];
                }
            }
        }
    }

    private static int Cell(int x, int y, int cellSize, int columns, int rows)
    {
        var col = Math.Clamp(x / cellSize, 0, columns - 1);
        var row = Math.Clamp(y / cellSize, 0, rows - 1);
        return (row * columns) + col;
    }
}
