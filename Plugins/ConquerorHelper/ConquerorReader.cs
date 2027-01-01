// <copyright file="ConquerorReader.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace ConquerorHelper
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Numerics;
    using GameHelper;

    /// <summary>What the last read found.</summary>
    internal enum ReadStatus
    {
        /// <summary>The game holds no army data yet. Enemies can still be read.</summary>
        NoArmy,

        /// <summary>Army data is there but does not have the expected layout.</summary>
        OffsetsChanged,

        /// <summary>Army read.</summary>
        Ok,
    }

    /// <summary>An enemy army and the window it was read from.</summary>
    internal sealed record EnemyArmy(string Mission, TroopStack[] Slots, long Window, bool Siege)
    {
        /// <summary>
        ///     Gets the player slot the Catapult takes, or -1. The mission window does not say which one,
        ///     so this is where it stands on the measured siege map. The battlefield gives the real slot.
        /// </summary>
        public int CatapultSlot => this.Siege ? 6 : -1;
    }

    /// <summary>A troop tile on the army panel.</summary>
    internal readonly record struct TroopTile(long Element, Troop? Troop);

    /// <summary>A recruit offer that can still be hired, with the units left and the price of one unit.</summary>
    internal readonly record struct OpenOffer(long Marker, Troop Troop, int Count, int Price);

    /// <summary>Everything read from the game in one pass. Never changes after it is built.</summary>
    internal sealed record ConquerorSnapshot
    {
        public ReadStatus Status { get; init; }

        public string AreaHash { get; init; } = string.Empty;

        public int Supplies { get; init; }

        /// <summary>Gets the army slots: 0-3 front row, 4-7 back row, left to right.</summary>
        public TroopStack[] Army { get; init; } = new TroopStack[ConquerorBattle.Slots];

        public TroopStack[] Reserve { get; init; } = [];

        /// <summary>Gets the enemy of the mission window on screen.</summary>
        public EnemyArmy? Mission { get; init; }

        /// <summary>Gets the open recruit offers on the world map. Empty while a window covers the map.</summary>
        public OpenOffer[] Offers { get; init; } = [];

        /// <summary>Gets the army panel element, or zero when it is closed.</summary>
        public long ArmyPanel { get; init; }

        public TroopTile[] ArmyTiles { get; init; } = [];

        public TroopTile[] ReserveTiles { get; init; } = [];

        public long ReserveView { get; init; }

        public bool Battlefield { get; init; }

        /// <summary>Gets the enemy on the open battlefield.</summary>
        public EnemyArmy? BattleEnemy { get; init; }

        /// <summary>Gets the world positions of the player's eight outlines. Empty when not found.</summary>
        public Vector3[] Outlines { get; init; } = [];

        /// <summary>Gets the troop standing on each outline.</summary>
        public Troop?[] Placed { get; init; } = new Troop?[ConquerorBattle.Slots];

        public long BattleCamera { get; init; }

        /// <summary>Gets the outline the Catapult takes on this battlefield, or -1.</summary>
        public int CatapultSlot { get; init; } = -1;

        public bool CatapultPlaced { get; init; }

        /// <summary>
        ///     Gets the stacks to plan with. A troop split over several army slots stays split. Units of the
        ///     same troop still in reserve join its largest army stack.
        /// </summary>
        public TroopStack[] Pool()
        {
            var stacks = this.Army.Where(s => !s.IsEmpty).ToList();
            foreach (var reserve in this.Reserve.Where(s => !s.IsEmpty))
            {
                var same = stacks.Where(s => s.Troop == reserve.Troop).OrderByDescending(s => s.Count).FirstOrDefault();
                if (!same.IsEmpty)
                {
                    stacks[stacks.IndexOf(same)] = same with { Count = same.Count + reserve.Count };
                }
                else
                {
                    stacks.Add(reserve);
                }
            }

            return stacks.ToArray();
        }

        /// <summary>Gets the units owned per troop, army and reserve together.</summary>
        public Dictionary<Troop, int> Totals()
        {
            var totals = new Dictionary<Troop, int>();
            foreach (var stack in this.Army.Concat(this.Reserve).Where(s => !s.IsEmpty))
            {
                totals[stack.Troop!] = totals.GetValueOrDefault(stack.Troop!) + stack.Count;
            }

            return totals;
        }
    }

    /// <summary>Reads army, enemy and battlefield data. Runs on a worker thread, one read at a time.</summary>
    internal sealed class ConquerorReader : IDisposable
    {
        private const int EntityRefreshMs = 1000;

        // Pointers in GameUi. The child indexes of these panels change between sessions.
        public const int BattlefieldPanel = 0xA00;
        public const int ArmyPanel = 0xA10;
        public const int WorldMap = 0x7C8;

        // Pointers in the world map, whose children are reordered each time one of them is shown.
        private const int MapLayers = 0x478;
        private const int MapWindows = 0x520;
        private const int OfferRowSize = 0x5D;
        private const int OfferSearchIntervalMs = 10_000;
        private const int FileTable = 0x28;
        private const uint ClientEntityIds = 0x40000000;
        private const string OfferFile = "Data/Balance/ConquerorsRecruits.dat";
        private const string OfferIcon = "/WorldMapHireButton";
        private const string HiredOutIcon = "/WorldMapHireButtonDone";
        private const string OutlinePath = "Metadata/Effects/PermanentEffect";
        private const string TroopPathPart = "/Conquerors";
        private const string CatapultPath = "Metadata/Terrain/Leagues/Conquerors/Battle/Catapult";

        // Three owners of the same army object, as (GameUi offset, offset in that object).
        private static readonly (int Owner, int Army)[] ArmyPaths = [(0x9F8, 0x360), (ArmyPanel, 0x398), (0x488, 0x7B8)];

        // Where a mission can be open on the world map: its windows, the Atlas window and the two hover tooltips.
        private static readonly int[] MissionWindows = [MapWindows, 0x490, 0x3B8, 0x3F0];

        // The mission, hire and faction windows, all children of MapWindows.
        private static readonly int[] CoveringWindows = [0x530, 0x538, 0x548];

        private readonly ConquerorMemory memory;
        private readonly Dictionary<uint, (string Path, long Render)> entities = new();
        private readonly Dictionary<long, (long Troop, int Count, int Price, int Id)> offersByPin = new();
        private ConquerorTables? tables;
        private long offerFile;
        private long firstOffer;
        private long nextOfferSearch;
        private EnemyArmy? lastMission;
        private string entityArea = string.Empty;
        private long nextEntityRead;
        private Vector3[] outlines = [];
        private Vector3[] enemyOutlines = [];
        private Troop?[] placed = new Troop?[ConquerorBattle.Slots];
        private Troop?[] enemySeen = new Troop?[ConquerorBattle.Slots];
        private int catapultSlot = -1;

        public ConquerorReader(uint pid)
        {
            this.memory = new ConquerorMemory(pid);
        }

        public uint Pid => this.memory.Pid;

        /// <summary>Gets the number of recruit offers read from the game's table, or -1 when nothing needed them yet.</summary>
        public int LoadedOffers => this.nextOfferSearch == 0 ? -1 : this.offersByPin.Count;

        /// <summary>Gets the memory access, also used by the overlay for the camera.</summary>
        public ConquerorMemory Memory => this.memory;

        public void Dispose() => this.memory.Dispose();

        public ConquerorSnapshot Read(long gameUi, long areaInstance, long worldData, string areaHash)
        {
            var snapshot = this.ReadArmy(gameUi) with { AreaHash = areaHash };
            if (snapshot.Status == ReadStatus.OffsetsChanged)
            {
                return snapshot;
            }

            var worldMap = this.memory.I64(gameUi + WorldMap);
            var missionWindow = this.memory.I64(worldMap + MapWindows);
            if (this.memory.IsShown(worldMap))
            {
                var mission = MissionWindows.Select(w => this.FindEnemy(this.memory.I64(worldMap + w), true, 0))
                    .FirstOrDefault(m => m != null);
                this.lastMission = mission ?? this.lastMission;
                snapshot = snapshot with { Mission = mission };

                var isCovered = this.memory.IsShown(this.memory.I64(gameUi + ArmyPanel)) ||
                                (this.memory.IsShown(missionWindow) &&
                                 CoveringWindows.Any(w => this.memory.IsShown(this.memory.I64(worldMap + w))));
                if (!isCovered)
                {
                    snapshot = snapshot with { Offers = this.ReadOffers(gameUi, worldMap) };
                }
            }

            if (snapshot.Status != ReadStatus.Ok)
            {
                return snapshot;
            }

            snapshot = this.ReadArmyPanel(gameUi, snapshot);
            var battlefield = this.memory.I64(gameUi + BattlefieldPanel);
            if (!this.memory.IsShown(battlefield))
            {
                this.nextEntityRead = 0;
                return snapshot;
            }

            this.ReadBattlefield(areaInstance, areaHash, snapshot.Army);
            var candidates = new[] { this.FindEnemy(missionWindow, false, 0), this.lastMission };
            var enemy = candidates.FirstOrDefault(this.MatchesSeenEnemy);
            return snapshot with
            {
                Battlefield = true,
                BattleEnemy = enemy,
                Outlines = this.outlines,
                Placed = this.placed,
                BattleCamera = this.memory.I64(worldData + 0x460),
                CatapultSlot = this.catapultSlot >= 0 ? this.catapultSlot : enemy?.CatapultSlot ?? -1,

                // The tick on the siege card above the army.
                CatapultPlaced = this.memory.IsShown(this.memory.Child(battlefield, 5, 1, 0, 0, 0)),
            };
        }

        /// <summary>
        ///     Finds the player's outlines among the slot effects. The game creates the 16 effects in one
        ///     run: for each lane the player's and the enemy's back slot, then the same for the front slots.
        ///     Lanes are numbered right to left as the player sees them.
        /// </summary>
        internal static bool TrySplitOutlines(
            IReadOnlyList<(uint Id, Vector3 Position)> effects, out Vector3[] player, out Vector3[] enemy)
        {
            player = [];
            enemy = [];
            var sorted = effects.OrderBy(e => e.Id).ToArray();
            for (var start = 0; start + 16 <= sorted.Length; start++)
            {
                if (sorted[start + 15].Id - sorted[start].Id != 15)
                {
                    continue;
                }

                var mine = new Vector3[8];
                var theirs = new Vector3[8];
                for (var lane = 0; lane < 4; lane++)
                {
                    mine[4 + 3 - lane] = sorted[start + (lane * 2)].Position;
                    theirs[4 + 3 - lane] = sorted[start + (lane * 2) + 1].Position;
                    mine[3 - lane] = sorted[start + 8 + (lane * 2)].Position;
                    theirs[3 - lane] = sorted[start + 8 + (lane * 2) + 1].Position;
                }

                if (IsBattleGrid(mine, theirs))
                {
                    player = mine;
                    enemy = theirs;
                    return true;
                }
            }

            return false;
        }

        /// <summary>Each lane must run straight from the player's back slot to the enemy's back slot.</summary>
        private static bool IsBattleGrid(Vector3[] mine, Vector3[] theirs)
        {
            static Vector2 Flat(Vector3 v) => new(v.X, v.Y);
            var lane = Flat(theirs[4]) - Flat(mine[4]);
            var length = lane.Length();
            if (length < 100)
            {
                return false;
            }

            for (var i = 0; i < 4; i++)
            {
                var back = Flat(mine[i + 4]);
                var myFront = Vector2.Distance(back, Flat(mine[i]));
                var enemyFront = Vector2.Distance(back, Flat(theirs[i]));
                if (Vector2.Distance(Flat(theirs[i + 4]) - back, lane) > length * 0.05f ||
                    myFront <= 0 || myFront >= enemyFront || enemyFront >= length)
                {
                    return false;
                }
            }

            return true;
        }

        private ConquerorSnapshot ReadArmy(long gameUi)
        {
            var found = false;
            foreach (var (owner, offset) in ArmyPaths)
            {
                var army = this.memory.I64(this.memory.I64(gameUi + owner) + offset);
                var reserve = this.memory.Vector(army + 0x38, 0x18, 300);
                var slots = this.memory.Read(army + 0x10, 40);
                if (reserve == null || slots == null)
                {
                    continue;
                }

                found = true;
                if (!this.EnsureTables(BitConverter.ToInt64(reserve, 8)) || !this.TryParseArmy(slots, reserve, out var armyStacks, out var reserveStacks))
                {
                    continue;
                }

                return new ConquerorSnapshot
                {
                    Status = ReadStatus.Ok,
                    Supplies = this.memory.I32(army + 0x04),
                    Army = armyStacks,
                    Reserve = reserveStacks,
                };
            }

            return new ConquerorSnapshot { Status = found ? ReadStatus.OffsetsChanged : ReadStatus.NoArmy };
        }

        /// <summary>Loads the troop table when needed. A pointer to anything else keeps the loaded one.</summary>
        private bool EnsureTables(long file)
        {
            if (this.tables?.IsCurrent(this.memory, file) == true)
            {
                return true;
            }

            var loaded = ConquerorTables.TryLoad(this.memory, file);
            this.tables = loaded ?? this.tables;
            return loaded != null;
        }

        private bool TryParseArmy(byte[] slots, byte[] reserve, out TroopStack[] army, out TroopStack[] stacks)
        {
            army = new TroopStack[ConquerorBattle.Slots];
            stacks = new TroopStack[reserve.Length / 0x18];
            for (var i = 0; i < army.Length; i++)
            {
                var number = slots[i * 5];
                if (number == 0)
                {
                    continue;
                }

                if (!this.tables!.ByNumber.TryGetValue(number, out var troop))
                {
                    return false;
                }

                army[i] = new TroopStack(troop, BitConverter.ToUInt16(slots, (i * 5) + 1));
            }

            for (var i = 0; i < stacks.Length; i++)
            {
                if (!this.tables!.ByRow.TryGetValue(BitConverter.ToInt64(reserve, i * 0x18), out var troop))
                {
                    return false;
                }

                stacks[i] = new TroopStack(troop, BitConverter.ToInt32(reserve, (i * 0x18) + 0x10));
            }

            return true;
        }

        /// <summary>Reads the markers of the act on screen whose offer is not hired out.</summary>
        private OpenOffer[] ReadOffers(long gameUi, long worldMap)
        {
            // Units already hired, one byte per offer. The list ends at the last offer the player used.
            var list = this.memory.I64(this.memory.I64(this.memory.I64(gameUi + 0x9F8) + 0x358) + 0x1F0);
            var isEmpty = this.memory.I64(list) == this.memory.I64(list + 0x08);
            var hired = isEmpty ? [] : this.memory.Vector(list, 1, 256);
            if (list == 0 || hired == null || !this.LoadOffers())
            {
                return [];
            }

            // Each act has its own layer with the markers in child 2. Only the act on screen is shown.
            var open = new List<OpenOffer>();
            var layers = this.memory.Children(this.memory.I64(worldMap + MapLayers)).Where(this.memory.IsShown);
            foreach (var marker in layers.SelectMany(layer => this.memory.Children(this.memory.Child(layer, 2))))
            {
                if (!this.offersByPin.TryGetValue(this.memory.I64(marker + 0x2D8), out var offer) || !this.memory.IsShown(marker))
                {
                    continue;
                }

                // The marker element is wider than its icon, which is the first child.
                var pin = this.memory.Child(marker, 0);
                var icon = this.memory.WString(this.memory.I64(this.memory.Child(pin, 0) + 0x240) + 0x08);
                var left = offer.Count - (offer.Id < hired.Length ? hired[offer.Id] : 0);
                if (left > 0 && icon.Contains(OfferIcon, StringComparison.Ordinal) &&
                    !icon.Contains(HiredOutIcon, StringComparison.Ordinal) &&
                    this.tables!.ByRow.TryGetValue(offer.Troop, out var troop))
                {
                    open.Add(new OpenOffer(pin, troop, left, offer.Price));
                }
            }

            return open.ToArray();
        }

        /// <summary>Loads ConquerorsRecruits.dat once.</summary>
        private bool LoadOffers()
        {
            var first = this.memory.I64(this.memory.I64(this.offerFile + FileTable));
            if (first != 0 && first == this.firstOffer)
            {
                return true;
            }

            this.firstOffer = 0;
            this.offersByPin.Clear();
            if (Environment.TickCount64 < this.nextOfferSearch)
            {
                return false;
            }

            this.nextOfferSearch = Environment.TickCount64 + OfferSearchIntervalMs;
            this.offerFile = Core.CurrentAreaLoadedFiles.FindFile(OfferFile).ToInt64();
            var rows = this.memory.Vector(this.memory.I64(this.offerFile + FileTable), OfferRowSize, 1000);
            for (var start = 0; rows != null && start < rows.Length; start += OfferRowSize)
            {
                // Each offer has one troop: a list of troop references and a list of counts.
                var pin = BitConverter.ToInt64(rows, start + 0x18);
                var troop = BitConverter.ToInt64(rows, start + 0x30);
                if (pin == 0 || BitConverter.ToInt64(rows, start + 0x28) != 1 || !this.EnsureTables(this.memory.I64(troop + 0x08)))
                {
                    continue;
                }

                this.offersByPin[pin] = (
                    this.memory.I64(troop),
                    this.memory.I32(BitConverter.ToInt64(rows, start + 0x40)),
                    BitConverter.ToInt32(rows, start + 0x48),
                    rows[start + 0x4C]);
            }

            this.firstOffer = this.offersByPin.Count > 0 ? this.memory.I64(this.memory.I64(this.offerFile + FileTable)) : 0;
            return this.firstOffer != 0;
        }

        /// <summary>Searches an element tree for the enemy grid of a mission.</summary>
        private EnemyArmy? FindEnemy(long element, bool mustBeShown, int depth)
        {
            if (element == 0 || depth > 12 || (mustBeShown && !this.memory.IsShown(element)))
            {
                return null;
            }

            var list = this.memory.Vector(element + 0x2F8, 0x18, ConquerorBattle.Slots);
            if (list != null && this.TryParseEnemy(list, out var slots))
            {
                // On the Atlas the grid is a later child of the window, and the title is the first.
                var window = this.memory.I64(element + 0xB8);
                var title = this.memory.Child(window, 0);
                if (title == element)
                {
                    // On campaign missions the grid is window/0/1/0/0 and the title is window/1/2.
                    for (var i = 0; i < 3; i++)
                    {
                        window = this.memory.I64(window + 0xB8);
                    }

                    title = this.memory.Child(window, 1, 2);
                }

                // Child 3 lists what the mission requires. Its child 1 is empty unless a siege weapon is needed.
                var siege = this.memory.Children(this.memory.Child(element, 3, 1)).Length > 0;
                return new EnemyArmy(this.memory.WString(title + 0x490), slots, window, siege);
            }

            foreach (var child in this.memory.Children(element))
            {
                var enemy = this.FindEnemy(child, mustBeShown, depth + 1);
                if (enemy != null)
                {
                    return enemy;
                }
            }

            return null;
        }

        private bool TryParseEnemy(byte[] list, out TroopStack[] slots)
        {
            slots = new TroopStack[ConquerorBattle.Slots];
            for (var o = 0; o < list.Length; o += 0x18)
            {
                var row = list[o];
                var column = list[o + 1];
                var count = BitConverter.ToInt32(list, o + 4);
                if (row > 1 || column > 3 || count is <= 0 or > 10000 ||
                    !this.EnsureTables(BitConverter.ToInt64(list, o + 0x10)) ||
                    !this.tables!.ByRow.TryGetValue(BitConverter.ToInt64(list, o + 8), out var troop))
                {
                    return false;
                }

                // Row 1 is the front row. Columns are stored right to left as the player sees them.
                slots[(row == 1 ? 0 : 4) + 3 - column] = new TroopStack(troop, count);
            }

            return true;
        }

        private ConquerorSnapshot ReadArmyPanel(long gameUi, ConquerorSnapshot snapshot)
        {
            var panel = this.memory.I64(gameUi + ArmyPanel);
            if (!this.memory.IsShown(panel))
            {
                return snapshot;
            }

            var content = this.memory.Child(panel, 0, 0, 1, 0);
            var reserveView = this.memory.Child(content, 1, 1);
            return snapshot with
            {
                ArmyPanel = this.memory.Child(panel, 0),
                ArmyTiles = this.ReadTiles(this.memory.Child(content, 0, 0, 1, 1, 1)),
                ReserveTiles = this.ReadTiles(this.memory.Child(reserveView, 1)),
                ReserveView = reserveView,
            };
        }

        private TroopTile[] ReadTiles(long grid) => this.memory.Children(grid)
            .Select(slot => new TroopTile(
                slot, this.tables!.ByRow.GetValueOrDefault(this.memory.I64(this.memory.Child(slot, 0) + 0x2D8))))
            .ToArray();

        /// <summary>Refreshes outline positions and the troops standing on them.</summary>
        private void ReadBattlefield(long areaInstance, string areaHash, TroopStack[] army)
        {
            if (this.entityArea != areaHash)
            {
                this.entityArea = areaHash;
                this.entities.Clear();
                this.outlines = [];
                this.enemyOutlines = [];
                this.catapultSlot = -1;
                this.nextEntityRead = 0;
            }

            if (Environment.TickCount64 < this.nextEntityRead)
            {
                return;
            }

            this.nextEntityRead = Environment.TickCount64 + EntityRefreshMs;
            var units = new List<(string Path, Vector3 Position)>();
            var effects = new List<(uint Id, Vector3 Position)>();
            foreach (var (id, entity, awake) in this.Entities(areaInstance))
            {
                if (!this.entities.TryGetValue(id, out var info))
                {
                    var path = this.memory.WString(this.memory.I64(entity + 0x08) + 0x08).Split('@')[0];
                    var useful = path == OutlinePath || path.Contains(TroopPathPart, StringComparison.Ordinal);
                    info = (path, useful ? this.FindRender(entity) : 0);
                    if (path.Length > 0)
                    {
                        this.entities[id] = info;
                    }
                }

                if (info.Render == 0)
                {
                    continue;
                }

                var position = this.memory.Vec3(info.Render + 0x138);
                if (info.Path == OutlinePath)
                {
                    if (awake && id >= ClientEntityIds)
                    {
                        effects.Add((id, position));
                    }
                }
                else
                {
                    units.Add((info.Path, position));
                }
            }

            if (this.outlines.Length == 0 && TrySplitOutlines(effects, out var player, out var enemy))
            {
                this.outlines = player;
                this.enemyOutlines = enemy;
            }

            var mineNow = new Troop?[ConquerorBattle.Slots];
            var enemyNow = new Troop?[ConquerorBattle.Slots];
            if (this.outlines.Length > 0)
            {
                // Ranks share one monster path, so the player's own troops come first.
                var byPath = army.Where(s => !s.IsEmpty).Select(s => s.Troop!).Concat(this.tables!.ByRow.Values)
                    .GroupBy(t => t.MonsterPath).ToDictionary(g => g.Key, g => g.First());
                var catapults = units.Where(u => u.Path == CatapultPath).Select(u => u.Position).ToArray();
                if (catapults.Length > 0)
                {
                    var middle = catapults.Aggregate(Vector3.Zero, (sum, p) => sum + p) / catapults.Length;
                    this.catapultSlot = Nearest(this.outlines, middle, out _);
                }

                foreach (var (path, position) in units)
                {
                    if (!byPath.TryGetValue(path, out var troop))
                    {
                        continue;
                    }

                    var mine = Nearest(this.outlines, position, out var mineDistance);
                    var theirs = Nearest(this.enemyOutlines, position, out var enemyDistance);
                    if (mineDistance < enemyDistance)
                    {
                        mineNow[mine] = troop;
                    }
                    else
                    {
                        enemyNow[theirs] = troop;
                    }
                }
            }

            this.placed = mineNow;
            this.enemySeen = enemyNow;
        }

        private static int Nearest(Vector3[] points, Vector3 position, out float distance)
        {
            var best = 0;
            distance = float.MaxValue;
            for (var i = 0; i < points.Length; i++)
            {
                var d = Vector2.Distance(new(points[i].X, points[i].Y), new(position.X, position.Y));
                if (d < distance)
                {
                    distance = d;
                    best = i;
                }
            }

            return best;
        }

        /// <summary>Rejects an enemy army that disagrees with units already visible on the battlefield.</summary>
        private bool MatchesSeenEnemy(EnemyArmy? enemy) => enemy != null && Enumerable.Range(0, ConquerorBattle.Slots)
            .All(i => this.enemySeen[i] == null || enemy.Slots[i].Troop?.MonsterPath == this.enemySeen[i]!.MonsterPath);

        /// <summary>Walks the awake and sleeping entity maps. GameHelper leaves client-side effects out of its own lists.</summary>
        private IEnumerable<(uint Id, long Entity, bool Awake)> Entities(long areaInstance)
        {
            foreach (var offset in new[] { 0x750, 0x760 })
            {
                var head = this.memory.I64(areaInstance + offset);
                var seen = new HashSet<long> { 0, head };
                var open = new Stack<long>();
                open.Push(this.memory.I64(head + 0x08));
                while (open.Count > 0 && seen.Count < 20000)
                {
                    var address = open.Pop();
                    if (!seen.Add(address))
                    {
                        continue;
                    }

                    var node = this.memory.Read(address, 0x30);
                    if (node == null || node[0x19] != 0)
                    {
                        continue;
                    }

                    open.Push(BitConverter.ToInt64(node, 0x00));
                    open.Push(BitConverter.ToInt64(node, 0x10));
                    yield return (BitConverter.ToUInt32(node, 0x20), BitConverter.ToInt64(node, 0x28), offset == 0x750);
                }
            }
        }

        private long FindRender(long entity)
        {
            var lookup = this.memory.I64(this.memory.I64(entity + 0x08) + 0x28);
            var names = this.memory.Vector(lookup + 0x28, 0x10, 256);
            for (var o = 0; names != null && o < names.Length; o += 0x10)
            {
                var name = this.memory.Read(BitConverter.ToInt64(names, o), 7);
                if (name != null && name.AsSpan().SequenceEqual("Render\0"u8))
                {
                    return this.memory.I64(this.memory.I64(entity + 0x10) + (8L * BitConverter.ToInt32(names, o + 8)));
                }
            }

            return 0;
        }
    }
}
