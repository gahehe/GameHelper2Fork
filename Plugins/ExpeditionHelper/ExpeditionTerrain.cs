// <copyright file="ExpeditionTerrain.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace ExpeditionHelper
{
    using System;
    using System.Collections.Generic;
    using System.Numerics;

    /// <summary>
    ///     The walkable ground around an expedition, and the length of a fuse on it. A fuse takes the
    ///     cheapest way around obstacles, where ground close to a wall costs more. The costs are fitted to
    ///     ten real fuses recorded on 2027-01-02, five of them bent by walls.
    /// </summary>
    internal sealed class ExpeditionTerrain
    {
        private const int CellSize = 2;
        private const float WallDistance = 8f;
        private const float WallCost = 1f;

        private readonly int left;
        private readonly int top;
        private readonly int width;
        private readonly int height;

        // Cost of a step in each cell: 1 on open ground, more near a wall, infinity where nobody can walk.
        private readonly float[] costs;

        /// <summary>Initializes a new instance of the <see cref="ExpeditionTerrain" /> class.</summary>
        /// <param name="data">walkable values of the area, two per byte. 0 is blocked.</param>
        /// <param name="bytesPerRow">bytes in a row of <paramref name="data" />.</param>
        /// <param name="min">lowest grid position that matters.</param>
        /// <param name="max">highest grid position that matters.</param>
        public ExpeditionTerrain(byte[] data, int bytesPerRow, Vector2 min, Vector2 max)
        {
            var columns = bytesPerRow * 2;
            var rows = data.Length / bytesPerRow;
            this.left = Math.Clamp((int)min.X, 0, columns - 1);
            this.top = Math.Clamp((int)min.Y, 0, rows - 1);
            var gridWidth = Math.Clamp((int)max.X, this.left + CellSize, columns) - this.left;
            var gridHeight = Math.Clamp((int)max.Y, this.top + CellSize, rows) - this.top;
            this.width = gridWidth / CellSize;
            this.height = gridHeight / CellSize;

            var blocked = new bool[gridWidth * gridHeight];
            for (var y = 0; y < gridHeight; y++)
            {
                for (var x = 0; x < gridWidth; x++)
                {
                    var column = x + this.left;
                    var value = data[((y + this.top) * bytesPerRow) + (column / 2)];
                    blocked[(y * gridWidth) + x] = ((value >> (column % 2 * 4)) & 0xF) == 0;
                }
            }

            this.costs = new float[this.width * this.height];
            var near = NearOffsets();
            for (var i = 0; i < this.costs.Length; i++)
            {
                var distance = WallDistanceAt(blocked, gridWidth, gridHeight, i % this.width * CellSize, i / this.width * CellSize, near);
                this.costs[i] = distance <= 0f ? float.PositiveInfinity : 1f + (WallCost * Math.Max(0f, (WallDistance - distance) / WallDistance));
            }
        }

        /// <summary>Checks whether a position can be walked on.</summary>
        public bool IsWalkable(Vector2 position) => this.TryGetCell(position, out var cell) && !float.IsPositiveInfinity(this.costs[cell]);

        /// <summary>Checks whether a fuse goes straight, because no wall is near.</summary>
        public bool IsStraight(Vector2 from, Vector2 to)
        {
            if (!this.TryGetCell(from, out var start) || !this.TryGetCell(to, out var end))
            {
                return false;
            }

            int x = start % this.width, y = start / this.width;
            int dx = (end % this.width) - x, dy = (end / this.width) - y;
            var steps = Math.Max(1, Math.Max(Math.Abs(dx), Math.Abs(dy)));
            for (var i = 0; i <= steps; i++)
            {
                if (this.CostAt(x, y, dx, dy, i, steps) > 1f)
                {
                    return false;
                }
            }

            return true;
        }

        private static List<(int X, int Y, float Distance)> NearOffsets()
        {
            var reach = (int)WallDistance + 1;
            var offsets = new List<(int X, int Y, float Distance)>();
            for (var y = -reach; y <= reach; y++)
            {
                for (var x = -reach; x <= reach; x++)
                {
                    offsets.Add((x, y, MathF.Sqrt((x * x) + (y * y))));
                }
            }

            offsets.Sort((a, b) => a.Distance.CompareTo(b.Distance));
            return offsets;
        }

        private static float WallDistanceAt(bool[] blocked, int width, int height, int x, int y, List<(int X, int Y, float Distance)> near)
        {
            foreach (var offset in near)
            {
                var column = x + offset.X;
                var row = y + offset.Y;
                if (column >= 0 && row >= 0 && column < width && row < height && blocked[(row * width) + column])
                {
                    return offset.Distance;
                }
            }

            return float.MaxValue;
        }

        private float CostAt(int x, int y, int dx, int dy, int step, int steps) =>
            this.costs[((y + (int)MathF.Round((float)dy * step / steps)) * this.width) + x + (int)MathF.Round((float)dx * step / steps)];

        private bool TryGetCell(Vector2 position, out int cell)
        {
            var x = (int)MathF.Floor((position.X - this.left) / CellSize);
            var y = (int)MathF.Floor((position.Y - this.top) / CellSize);
            cell = (y * this.width) + x;
            return x >= 0 && y >= 0 && x < this.width && y < this.height;
        }

        private Vector2 PositionOf(int cell) =>
            new(this.left + (((cell % this.width) + 0.5f) * CellSize), this.top + (((cell / this.width) + 0.5f) * CellSize));

        private float Distance(int from, int to)
        {
            float dx = (from % this.width) - (to % this.width), dy = (from / this.width) - (to / this.width);
            return MathF.Sqrt((dx * dx) + (dy * dy)) * CellSize;
        }

        /// <summary>
        ///     Lengths and paths of the fuses from one position at a time. It keeps its memory for the next
        ///     position, because a plan looks at hundreds of them. Not for use by several threads.
        /// </summary>
        internal sealed class Fuses(ExpeditionTerrain terrain, float range)
        {
            private readonly float[] costs = new float[terrain.costs.Length];
            private readonly float[] lengths = new float[terrain.costs.Length];
            private readonly int[] parents = new int[terrain.costs.Length];

            // A cell belongs to the current search when it has its number.
            private readonly int[] seen = new int[terrain.costs.Length];
            private readonly int[] closed = new int[terrain.costs.Length];
            private readonly PriorityQueue<int, float> queue = new();
            private Vector2 from = new(float.NaN);
            private int search;

            /// <summary>Chooses the start of the fuses.</summary>
            public void StartAt(Vector2 position)
            {
                if (position == this.from)
                {
                    return;
                }

                this.from = position;
                this.search++;
                this.queue.Clear();
                if (!terrain.TryGetCell(position, out var start))
                {
                    return;
                }

                this.Add(start, 0f, 0f, -1);
                while (this.queue.TryDequeue(out var cell, out _))
                {
                    if (this.closed[cell] != this.search)
                    {
                        this.closed[cell] = this.search;
                        this.Spread(cell);
                    }
                }
            }

            /// <summary>Gets the length of the fuse to a position, or infinity when it is out of range.</summary>
            public float LengthTo(Vector2 to)
            {
                if (terrain.IsStraight(this.from, to))
                {
                    var straight = Vector2.Distance(this.from, to);
                    return straight <= range ? straight : float.PositiveInfinity;
                }

                return terrain.TryGetCell(to, out var target) && this.seen[target] == this.search ? this.lengths[target] : float.PositiveInfinity;
            }

            /// <summary>Gets the corners of the fuse to a position, without its start.</summary>
            public List<Vector2> PathTo(Vector2 to)
            {
                var path = new List<Vector2> { to };
                if (!terrain.IsStraight(this.from, to) && terrain.TryGetCell(to, out var target) && this.seen[target] == this.search)
                {
                    // The first and the last cell stand for the exact positions.
                    for (var cell = this.parents[target]; cell >= 0 && this.parents[cell] >= 0; cell = this.parents[cell])
                    {
                        path.Add(terrain.PositionOf(cell));
                    }
                }

                path.Reverse();
                return path;
            }

            /// <summary>Goes on from a cell, straight from its parent when that is cheaper (Theta*).</summary>
            private void Spread(int cell)
            {
                int x = cell % terrain.width, y = cell / terrain.width;
                var parent = this.parents[cell];
                for (var row = Math.Max(0, y - 1); row <= Math.Min(terrain.height - 1, y + 1); row++)
                {
                    for (var column = Math.Max(0, x - 1); column <= Math.Min(terrain.width - 1, x + 1); column++)
                    {
                        var next = (row * terrain.width) + column;
                        if (this.closed[next] == this.search || float.IsPositiveInfinity(terrain.costs[next]))
                        {
                            continue;
                        }

                        var step = this.costs[cell] + this.CostOf(cell, next);
                        var direct = parent >= 0 ? this.costs[parent] + this.CostOf(parent, next) : float.PositiveInfinity;
                        var previous = direct <= step ? parent : cell;
                        this.Add(next, Math.Min(step, direct), this.lengths[previous] + terrain.Distance(previous, next), previous);
                    }
                }
            }

            private float CostOf(int start, int end)
            {
                int x = start % terrain.width, y = start / terrain.width;
                int dx = (end % terrain.width) - x, dy = (end / terrain.width) - y;
                var steps = Math.Max(Math.Abs(dx), Math.Abs(dy));
                var sum = (terrain.costs[start] + terrain.costs[end]) * 0.5f;
                for (var i = 1; i < steps && !float.IsPositiveInfinity(sum); i++)
                {
                    sum += terrain.CostAt(x, y, dx, dy, i, steps);
                }

                return sum / steps * terrain.Distance(start, end);
            }

            private void Add(int cell, float cost, float length, int parent)
            {
                if (length <= range && (this.seen[cell] != this.search || cost < this.costs[cell]))
                {
                    this.seen[cell] = this.search;
                    this.costs[cell] = cost;
                    this.lengths[cell] = length;
                    this.parents[cell] = parent;
                    this.queue.Enqueue(cell, cost);
                }
            }
        }
    }
}
