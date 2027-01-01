using System.Numerics;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Player;
using Meitou.Simulation.Population;

namespace AlarmBell;

// One simulation side for each clan
sealed class BellClans(Func<BellSystem> make) : PerClan<BellView>(make), IModSaveData, IPausedCommandHandler
{
    protected override object Send(List<(int Clan, BellView View)> all) => Coop<BellView>.Send(all);
}

// While the bell rings, everyone at the base has their jobs off and one order: a turret, a place by the gate, or a place indoors (with Passive on).
// Their own switches, and where they stood if they had no work, are kept and given back at the all clear. Whoever comes home during the alarm is
// called too, and so is someone who was knocked out once they're up. An order the player gives meanwhile is left alone. Each base looks after
// itself, so nobody walks to a town at the other end of the map
sealed class BellSystem(PopulationSystem? population, string folder) : IModSaveData, IClanBrain<BellView>
{
    const int CheckEveryTicks = 60;
    const int LookEveryTicks = 10;      // often enough to notice an order of the player's
    const float AtPost = 60;
    const int MostSent = 5;
    public const float BaseRange = 1500;       // this close to one of your buildings counts as at the base
    const float FarHouse = 6000;        // buildings without a house or gate, like a mine, belong to a base up to this far away
    const float EnemyRange = 4000;
    const int PerHouse = 12;
    const float BagRange = 400;         // fighters put their backpack down this close to a building, not out in the open
    const long QuietTicks = 30 * 60;    // this long without an enemy near: remind the player that the bell still rings

    const CharacterOrders Switches = CharacterOrders.Jobs | CharacterOrders.AllJobsOff | CharacterOrders.Passive;

    internal static volatile BellView Published = BellView.Quiet;

    readonly Dictionary<ulong, BellRole> _picked = [];
    readonly Dictionary<ulong, Called> _called = [];
    readonly Backpacks _backpacks = new(population);
    bool _ringing, _reminded;

    // For my other mods, which leave people alone while it rings
    internal static volatile bool Ringing;
    static volatile IReadOnlySet<int> _clans = new HashSet<int>();

    // On a server: whether that clan's bell rings
    internal static bool RingsFor(int clan) => _clans.Contains(clan);

    static void Say(bool on)
    {
        Ringing = on;
        var clans = new HashSet<int>(_clans);
        if (on ? clans.Add(Clan.Faction) : clans.Remove(Clan.Faction)) _clans = clans;
    }
    long _nextCheck, _lastEnemy;

    // Someone the bell has called: what they had before, and the order they got
    sealed class Called
    {
        public CharacterOrders Before;      // their Switches before the bell
        public CharacterOrders Given;       // and what the bell set them to
        public Vector3 Stood;
        public bool Idle;                   // no work to go back to, so they walk back to where they stood
        public int? JobList;                // their job list when last looked at, not saved
        public bool Fights;
        public string? Turret;
        public string? House;
        public Vector3 Point;
        public bool WasDown;
        public bool BagSeen;                // their backpack was put down, or they kept it
        public bool Released;               // the player gave them an order of their own, so the bell leaves them be
        public int Sent;                    // times sent back to their place without getting there
    }

    sealed record Person(int Slot, CharacterId Id, CharacterCold Cold, ulong Lasting, Vector3 Position, float Level);

    sealed record House(string Site, Vector3 Inside, Vector3 Outside);

    public BellView Shown => Published;

    object IClanBrain<BellView>.Blank => BellView.Quiet;

    object IClanBrain<BellView>.Screen
    {
        get => Shown;
        set => Put((BellView)value);
    }

    // On a player's side of a shared game
    internal static void Receive(WorldSnapshot snapshot) => Coop<BellView>.Receive(snapshot, Put);

    static void Put(BellView got) => (Published, Ringing) = (got, got.Ringing);

    public void Ready(World world, bool fromSave)
    {
        _nextCheck = 0;
        _lastEnemy = world.Tick;
        if (Clan.First) _clans = new HashSet<int>();
        Say(_ringing);
        Publish();
    }

    public void SlowWorld(World world)
    {
        Test(world);
        if (Coop.Server(world) && world.Tick % 60 == 0) FindFighters(world);
        if (world.Tick % LookEveryTicks == 0)
        {
            if (_backpacks.Any) _backpacks.Watch(world);
            if (_ringing) KeepPosts(world);
            else if (_backpacks.Any) _backpacks.Fetch(world, People(world).ToDictionary(p => p.Lasting, p => (p.Slot, p.Cold, Free(p.Cold))));
        }
        if (!_ringing || world.Tick < _nextCheck) return;
        _nextCheck = world.Tick + CheckEveryTicks;
        Call(world);
        Remind(world);
    }

    public void Inputs(World world, IReadOnlyList<SimCommand> commands)
    {
        foreach (var command in commands)
        {
            if (command is RingCommand ring) Ring(world, ring.On);
            else if (command is RoleCommand role) Pick(world, role);
        }
    }

    void Ring(World world, bool on)
    {
        if (_ringing == on) return;
        _ringing = on;
        if (on)
        {
            _reminded = false;
            _backpacks.Pause();
            _lastEnemy = world.Tick;
            _nextCheck = world.Tick + CheckEveryTicks;
            Say(true);
            if (!Call(world))
            {
                _ringing = false;
                Clan.Post(world, "Alarm bell: there's nobody to call near your buildings.");
            }
        }
        else AllClear(world);
        Say(_ringing);
        Publish();
    }

    void Pick(World world, RoleCommand command)
    {
        if (!world.Characters.TryResolveNext(command.Who, out int slot) || Clan.Ours(world, slot) is not { IsPlayer: true } cold
            || cold.Faction != Clan.Faction) return;
        ulong id = world.LastingIds.GetOrGive(command.Who).Value;
        if (command.Role == BellRole.Auto) _picked.Remove(id);
        else _picked[id] = command.Role;
        // Changed during the alarm: they switch right away
        bool ignore = command.Role == BellRole.Ignore;
        if (_ringing && _called.TryGetValue(id, out var called) && (ignore || called.Fights != Rules.Fights(command.Role, Level(cold))))
        {
            GiveBack(world, slot, cold, called, walkBack: ignore && !_backpacks.Waiting(id));
            _called.Remove(id);
            Call(world);
        }
        Publish();
    }

    static float Level(CharacterCold cold) => cold.Stats is { } stats ? Rules.CombatLevel(stat => stats.Stored(stat)) : 0;

    // Calls everyone at the base who isn't called yet, and gives the order again to those who lost it by being knocked out. False: nobody is there
    bool Call(World world)
    {
        var buildings = world.Buildings.All.Where(b => b.Complete && b.Owner == Clan.Faction).OrderBy(b => b.Id, StringComparer.Ordinal).ToList();
        var fresh = new List<Person>();
        var again = new List<Person>();
        foreach (var person in People(world))
        {
            bool free = Free(person.Cold);
            if (_called.TryGetValue(person.Lasting, out var called))
            {
                if (!free) called.WasDown = true;
                else if (called.WasDown && !called.Released) again.Add(person);
            }
            else if (free && _picked.GetValueOrDefault(person.Lasting) != BellRole.Ignore && buildings.Exists(b => Flat(b.Position, person.Position) < BaseRange)) fresh.Add(person);
        }
        if (fresh.Count + again.Count == 0 || buildings.Count == 0) return _called.Count > 0;     // no finished building left: nowhere to send them

        foreach (var person in fresh)
        {
            _called[person.Lasting] = new Called
            {
                Before = person.Cold.Orders & Switches, Stood = person.Position,
                Fights = Rules.Fights(_picked.GetValueOrDefault(person.Lasting), person.Level),
                Idle = (person.Cold.Orders & CharacterOrders.Jobs) == 0 || person.Cold.Jobs.Count == 0,
            };
        }

        // Someone who lost their place gets a new one, so their old one is free, for them too
        foreach (var person in again) (_called[person.Lasting].Turret, _called[person.Lasting].House) = (null, null);

        var bases = Bases(world, buildings);
        List<BuildSite> BaseOf(Called c) => bases.Count == 1 ? bases[0] : bases.MinBy(b => b.Min(s => Flat(s.Position, c.Stood)))!;
        foreach (var town in fresh.Concat(again).OrderBy(p => p.Slot).GroupBy(p => BaseOf(_called[p.Lasting])).ToList())
        {
            var houses = Houses(world, town.Key);
            var fighters = town.Where(p => _called[p.Lasting].Fights).ToList();
            foreach (var person in town.Where(p => !_called[p.Lasting].Fights)) Hide(world, person, houses);
            if (AlarmBellMod.Settings.Turrets) ManTurrets(world, fighters, town.Key, _called.Values.Count(c => c.Fights && BaseOf(c) == town.Key));
            Gather(world, fighters.Where(p => _called[p.Lasting].Turret is null).ToList(), town.Key, houses);
        }
        foreach (var person in again) _called[person.Lasting].WasDown = false;
        Publish();
        return true;
    }

    // The player's buildings, one list for each base
    static List<List<BuildSite>> Bases(World world, List<BuildSite> buildings)
    {
        var bases = new List<List<BuildSite>>();
        var left = new List<BuildSite>(buildings);
        while (left.Count > 0)
        {
            var town = new List<BuildSite> { left[0] };
            left.RemoveAt(0);
            for (int i = 0; i < town.Count && left.Count > 0; i++)
            {
                var from = town[i].Position;
                town.AddRange(left.Where(b => Flat(b.Position, from) < BaseRange * 2));
                left.RemoveAll(b => Flat(b.Position, from) < BaseRange * 2);
            }
            bases.Add(town);
        }
        if (bases.Count < 2) return bases;

        var safe = bases.Where(town => town.Exists(b => world.Fixtures.DoorsByBuilding[b.Id].Any())).ToList();
        foreach (var mine in bases.Except(safe).ToList())
        {
            var (home, distance) = safe.Select(town => (town, town.Min(a => mine.Min(b => Flat(a.Position, b.Position))))).DefaultIfEmpty((mine, float.MaxValue)).MinBy(x => x.Item2);
            if (distance > FarHouse) continue;
            home.AddRange(mine);
            bases.Remove(mine);
        }
        return bases;
    }

    // Once an order is done people see to themselves, and may wander off to eat. When they stand idle away from their place, they're sent back
    void KeepPosts(World world)
    {
        List<BuildSite>? buildings = null;
        foreach (var person in People(world))
        {
            if (!_called.TryGetValue(person.Lasting, out var called) || called.Released) continue;
            KeepJobsOff(person.Cold, called);
            if (!Free(person.Cold))
            {
                called.WasDown = true;
                continue;
            }
            if (called is { Fights: true, BagSeen: false } && AlarmBellMod.Settings.DropBackpacks)
            {
                buildings ??= world.Buildings.All.Where(b => b.Complete && b.Owner == Clan.Faction).ToList();
                if (buildings.Exists(b => Flat(b.Position, person.Position) < BagRange))
                {
                    called.BagSeen = true;
                    _backpacks.PutDown(world, person.Slot, person.Cold, person.Lasting, called.Idle, called.Stood);
                }
            }
            if (called.WasDown) continue;       // just back up, with an order of the game's own: Call gives them a place first
            // Getting up or stumbling is an order of the game's own, not the player's
            if (person.Cold.OrderQueue.Front?.Row is TaskType.GetUp or TaskType.ForceGetUp or TaskType.Aoeu or TaskType.StumbleTaskForced or TaskType.GetOutOfBed) continue;
            if (person.Cold.OrderQueue.Front is not null)
            {
                if (!Ours(person.Cold, called)) called.Released = true;
                continue;
            }
            if (called.Turret is not null)
            {
                // Their turret is gone, or a loaded save forgot the order: give them a place again at the next look
                if (called.Sent++ < MostSent) called.WasDown = true;
                continue;
            }
            if (called.Point == default) continue;
            if (Flat(called.Point, person.Position) < AtPost) called.Sent = 0;
            else if (world.Characters.Next[person.Slot].Task == 0 && called.Sent < MostSent)
            {
                called.Sent++;
                world.GiveOrder(person.Id, TaskType.MoveCusOrdered, point: called.Point);
            }
        }
    }

    // Adding a job switches Jobs back on, so a mod that hands out jobs would send people back to work in the middle of the alarm. When their list
    // has changed, the switch goes off again. The player turning it on leaves the list as it was, and is left alone
    static void KeepJobsOff(CharacterCold cold, Called called)
    {
        var hash = new HashCode();
        foreach (var job in cold.Jobs) hash.Add((job.Type, job.Site, job.Character));
        int list = hash.ToHashCode();
        const CharacterOrders jobs = CharacterOrders.Jobs | CharacterOrders.AllJobsOff;
        if (called.JobList is { } before && before != list && (cold.Orders & jobs) != (called.Given & jobs)) cold.Orders = cold.Orders & ~jobs | called.Given & jobs;
        called.JobList = list;
    }

    // Whether what they're ordered to do now is the bell's order
    static bool Ours(CharacterCold cold, Called called) => cold.OrderQueue.Front is { } order && (order.Row == TaskType.UseTurret
        ? order.Site == called.Turret : order.Row == TaskType.MoveCusOrdered && Flat(order.Point, called.Point) < 1);

    // Squads that run themselves, like the townspeople in the Fiefdom mod, get their orders from whoever runs them
    static bool Led(World world, CharacterCold cold) => world.Squads.Find(cold.SquadId) is not { Independent: true };

    // The player's living people, no animals, prisoners or slaves, in slot order
    static IEnumerable<Person> People(World world)
    {
        var table = world.Characters;
        for (int slot = 0; slot < table.HighWater; slot++)
        {
            if (Clan.Ours(world, slot) is not { IsPlayer: true, DiedTick: < 0, IsImprisoned: false } cold || cold.Faction != Clan.Faction) continue;
            if (SquadRegistry.IsAnimal(cold) || cold.SlaveState != 0 || !Led(world, cold)) continue;
            var id = table.IdOf(slot);
            yield return new Person(slot, id, cold, world.LastingIds.GetOrGive(id).Value, table.Next[slot].Position, Level(cold));
        }
    }

    // Able to follow the bell now. Someone in a bed is hurt and already indoors, and someone carrying a friend finishes that first
    static bool Free(CharacterCold cold) =>
        cold.Medical is not { Incapacitated: true } && cold.InSomething == HeldState.None && cold.Carrying.IsNone && cold.CarriedBy.IsNone;

    // Buildings with a door to hide behind, and the points just inside and just outside of it
    static List<House> Houses(World world, List<BuildSite> buildings)
    {
        var houses = new List<House>();
        foreach (var site in buildings)
        {
            var door = world.Fixtures.DoorsByBuilding[site.Id].FirstOrDefault();
            if (door is null || door.IsGate) continue;
            if (world.Fixtures.DoorSpotOf(door) is not { } spot)
            {
                // The door's place isn't known: aim for the middle of the building
                houses.Add(new House(site.Id, site.Position, site.Position + Forward(site) * 100));
                continue;
            }
            var inside = DoorPoints.Inner(spot, site.Position);
            var outside = DoorPoints.Outer(spot, site.Position);
            houses.Add(new House(site.Id, new Vector3(inside.X, spot.Centre.Y, inside.Y), new Vector3(outside.X, spot.Centre.Y, outside.Y)));
        }
        return houses;
    }

    static Vector3 Forward(BuildSite site) => Vector3.Transform(Vector3.UnitZ, site.Rotation);

    void Hide(World world, Person person, List<House> houses)
    {
        var called = _called[person.Lasting];
        Switch(person.Cold, called, CharacterOrders.AllJobsOff | CharacterOrders.Passive);
        if (houses.Count == 0) return;      // nowhere to go: they still stay out of the fight
        int In(House h) => _called.Values.Count(c => c != called && c.House == h.Site);
        var house = houses.Where(h => In(h) < PerHouse).DefaultIfEmpty(houses.MinBy(In)!).MinBy(h => Flat(h.Inside, person.Position))!;
        called.House = house.Site;
        // Spread out from the spot behind the door, away from the doorway
        var deeper = Vector3.Normalize((house.Inside - house.Outside) with { Y = 0 });
        var side = new Vector3(-deeper.Z, 0, deeper.X);
        int n = In(house);
        called.Point = house.Inside + deeper * (n / 3 * 12) + side * ((n % 3 - 1) * 14);
        world.GiveOrder(person.Id, TaskType.MoveCusOrdered, point: called.Point);
    }

    // At most half of the fighters, so the gate isn't left empty. A turret that can't be used (no power, someone on it) is skipped
    void ManTurrets(World world, List<Person> fighters, List<BuildSite> buildings, int allFighters)
    {
        if (population?.Data?.Db is not { } db || fighters.Count == 0) return;
        var taken = _called.Values.Select(c => c.Turret).Where(t => t is not null).ToHashSet();
        var free = buildings.Where(b => !taken.Contains(b.Id) && db.Find(b.Record)?.GetReferences("gun turret").Count > 0).ToList();
        int room = (allFighters + 1) / 2 - buildings.Count(b => taken.Contains(b.Id));
        foreach (var person in fighters.OrderByDescending(p => p.Cold.Stats?.Stored(StatsEnumerated.Turrets) ?? 0).ThenBy(p => p.Slot))
        {
            if (room <= 0) return;
            var called = _called[person.Lasting];
            foreach (var turret in free.OrderBy(b => Flat(b.Position, person.Position)).ToList())
            {
                if (world.GiveOrder(person.Id, TaskType.UseTurret, site: turret.Id).CanRun)
                {
                    called.Turret = turret.Id;
                    called.Point = default;
                    Switch(person.Cold, called, CharacterOrders.AllJobsOff);
                    free.Remove(turret);
                    room--;
                    break;
                }
                PlayerOrders.Stop(world, person.Slot, person.Cold);
                if (person.Cold.Medical is { BothArmsWork: false }) break;
            }
        }
    }

    // The rest stand inside the gate nearest the enemy (or nearest to them), or in front of a house when there's no gate
    void Gather(World world, List<Person> fighters, List<BuildSite> buildings, List<House> houses)
    {
        if (fighters.Count == 0) return;
        var enemy = NearestEnemy(world, buildings);
        var gates = new List<(Vector3 Point, Vector3 Back)>();
        foreach (var site in buildings)
        {
            var door = world.Fixtures.DoorsByBuilding[site.Id].FirstOrDefault();
            if (door is not { IsGate: true }) continue;
            var (centre, normal) = world.Fixtures.DoorSpotOf(door) is { } spot ? (spot.Centre, spot.Normal) : (site.Position, Forward(site));
            var near = buildings.Where(b => b.Id != site.Id && b.Parent is null && Flat(b.Position, site.Position) < BaseRange * 2).ToList();
            var middle = near.Count == 0 ? site.Position : near.Aggregate(Vector3.Zero, (sum, b) => sum + b.Position) / near.Count;
            var back = Vector3.Normalize(normal with { Y = 0 });
            if (Vector3.Dot(back, middle - centre) < 0) back = -back;      // towards the base
            gates.Add((centre, back));
        }
        if (gates.Count == 0) gates = [.. houses.Select(h => (h.Inside, Vector3.Normalize((h.Outside - h.Inside) with { Y = 0 })))];

        // Where to stand at each gate, worked out once. A gate nobody can get to is left out
        var posts = new Dictionary<(Vector3, Vector3), Vector3?>();
        foreach (var person in fighters)
        {
            var called = _called[person.Lasting];
            Switch(person.Cold, called, CharacterOrders.AllJobsOff);
            foreach (var gate in gates.OrderBy(g => Flat(g.Point, enemy ?? person.Position)))
            {
                if (!posts.TryGetValue(gate, out var post)) posts[gate] = post = Post(world, person.Position, gate.Point, gate.Back);
                if (post is not { } middle) continue;
                var side = new Vector3(-gate.Back.Z, 0, gate.Back.X);
                int n = _called.Values.Count(c => c != called && c.Fights && c.Turret is null && c.Point != default && Flat(c.Point, middle) < 200);
                var spot = OnGround(world, middle + gate.Back * (n / 5 * 25) + side * (((n % 5 + 1) / 2) * (n % 2 == 0 ? 25 : -25)));
                called.Point = Reaches(world, middle, spot) ? spot : middle;
                world.GiveOrder(person.Id, TaskType.MoveCusOrdered, point: called.Point);
                break;
            }
        }
    }

    static Vector3? Post(World world, Vector3 from, Vector3 gate, Vector3 back)
    {
        foreach (float distance in (ReadOnlySpan<float>)[70, 110, 160, 220, 300])
        {
            var spot = OnGround(world, gate + back * distance);
            if (Reaches(world, from, spot)) return spot;
        }
        return null;
    }

    static Vector3 OnGround(World world, Vector3 at) => at with { Y = world.Walkability.GroundHeight(at.X, at.Z, at.Y) };

    // Whether a path from one point ends at the other
    static bool Reaches(World world, Vector3 from, Vector3 to) =>
        world.Walkability.FindPath(from, to) is { Found: true } path && path.Points.Count > 0 && Flat(path.Points[^1], to) < 20;

    void AllClear(World world)
    {
        foreach (var person in People(world))
            if (_called.TryGetValue(person.Lasting, out var called)) GiveBack(world, person.Slot, person.Cold, called, walkBack: !_backpacks.Waiting(person.Lasting));
        // Those in a cage, enslaved or under someone else's orders get their switches back too, or they'd stay passive for good
        var seen = People(world).Select(p => p.Lasting).ToHashSet();
        foreach (var (lasting, called) in _called)
            if (!seen.Contains(lasting) && world.Characters.TryResolveNext(world.LastingIds.Find(new LastingId(lasting)), out int slot)
                && Clan.Ours(world, slot) is { IsPlayer: true, DiedTick: < 0 } cold) Restore(cold, called);
        _called.Clear();
    }

    static void GiveBack(World world, int slot, CharacterCold cold, Called called, bool walkBack)
    {
        // Ours is over. An order of the player's own stays
        bool ours = Ours(cold, called);
        if (ours) PlayerOrders.Stop(world, slot, cold);

        Restore(cold, called);

        if (walkBack && called.Idle && !called.Released && cold.OrderQueue.Front is null && Free(cold)) world.GiveOrder(world.Characters.IdOf(slot), TaskType.MoveCusOrdered, point: called.Stood);
    }

    static void Restore(CharacterCold cold, Called called)
    {
        // A switch the player changed during the alarm stays the way they set it
        var kept = cold.Orders & Switches;
        const CharacterOrders jobs = CharacterOrders.Jobs | CharacterOrders.AllJobsOff;
        if ((kept & jobs) == (called.Given & jobs)) kept = kept & ~jobs | called.Before & jobs;
        if ((kept & CharacterOrders.Passive) == (called.Given & CharacterOrders.Passive)) kept = kept & ~CharacterOrders.Passive | called.Before & CharacterOrders.Passive;
        cold.Orders = cold.Orders & ~Switches | kept;
    }

    // Sets the switches the bell needs. Fighters keep nothing on that would stop them, hiders are Passive
    static void Switch(CharacterCold cold, Called called, CharacterOrders on)
    {
        called.Given = on;
        cold.Orders = cold.Orders & ~Switches | on;
    }

    Vector3? NearestEnemy(World world, List<BuildSite> buildings)
    {
        if (population?.Data?.Relations is not { } relations || buildings.Count == 0) return null;
        var table = world.Characters;
        Vector3? found = null;
        float best = EnemyRange;
        for (int slot = 0; slot < table.HighWater; slot++)
        {
            if (table.Cold(slot) is not { IsPlayer: false, DiedTick: < 0, InSomething: HeldState.None } cold || cold.Medical is { Incapacitated: true }) continue;
            if (!CharacterFacts.HostileToPlayer(relations, Clan.Faction, cold.Faction, false)) continue;
            var at = table.Next[slot].Position;
            float distance = buildings.Min(b => Flat(b.Position, at));
            if (distance < best) (best, found) = (distance, at);
        }
        return found;
    }

    void Remind(World world)
    {
        var buildings = world.Buildings.All.Where(b => b.Complete && b.Owner == Clan.Faction).ToList();
        if (NearestEnemy(world, buildings) is not null)
        {
            _lastEnemy = world.Tick;
            _reminded = false;
        }
        else if (!_reminded && world.Tick - _lastEnemy > QuietTicks)
        {
            _reminded = true;
            Clan.Post(world, "Alarm bell: no enemies near your base. Ring it again to send everyone back to work.");
        }
    }

    static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.X, a.Z), new Vector2(b.X, b.Z));

    void Publish() => Published = new BellView(_ringing, _called.Values.Count(c => c.Fights), _called.Values.Count(c => !c.Fights), new Dictionary<ulong, BellRole>(_picked),
        _called.ToDictionary(c => c.Key, c => c.Value.Fights)) { Fighters = _fighters };

    HashSet<ulong>? _fighters;

    void FindFighters(World world)
    {
        var now = People(world).Where(p => Rules.Fights(BellRole.Auto, p.Level)).Select(p => p.Lasting).ToHashSet();
        if (_fighters?.SetEquals(now) == true) return;
        _fighters = now;
        Publish();
    }

    public void Write(Stream stream)
    {
        using var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        w.Write(2);
        w.Write(_picked.Count);
        foreach (var (id, role) in _picked.OrderBy(p => p.Key))
        {
            w.Write(id);
            w.Write((byte)role);
        }
        w.Write(_ringing);
        w.Write(_called.Count);
        foreach (var (id, c) in _called.OrderBy(p => p.Key))
        {
            w.Write(id);
            w.Write((ushort)c.Before);
            w.Write((ushort)c.Given);
            Put(w, c.Stood);
            Put(w, c.Point);
            w.Write(c.Idle);
            w.Write(c.Fights);
            w.Write(c.WasDown);
            w.Write(c.Released);
            w.Write(c.Turret ?? "");
            w.Write(c.House ?? "");
            w.Write(c.BagSeen);
        }
        _backpacks.Write(w);
    }

    public void Read(Stream stream)
    {
        using var r = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        int version = r.ReadInt32();
        if (version is not (1 or 2)) return;
        _picked.Clear();
        _backpacks.Clear();
        for (int i = r.ReadInt32(); i > 0; i--) _picked[r.ReadUInt64()] = (BellRole)r.ReadByte() is var role and (BellRole.Fight or BellRole.Ignore) ? role : BellRole.Hide;
        _ringing = r.ReadBoolean();
        _called.Clear();
        for (int i = r.ReadInt32(); i > 0; i--)
        {
            _called[r.ReadUInt64()] = new Called
            {
                Before = (CharacterOrders)r.ReadUInt16() & Switches, Given = (CharacterOrders)r.ReadUInt16() & Switches, Stood = Get(r), Point = Get(r),
                Idle = r.ReadBoolean(), Fights = r.ReadBoolean(), WasDown = r.ReadBoolean(), Released = r.ReadBoolean(), Turret = Text(r), House = Text(r),
                BagSeen = version > 1 && r.ReadBoolean(),
            };
        }
        if (version > 1) _backpacks.Read(r);
    }

    internal static void Put(BinaryWriter w, Vector3 v)
    {
        w.Write(v.X);
        w.Write(v.Y);
        w.Write(v.Z);
    }

    internal static Vector3 Get(BinaryReader r) => new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

    static string? Text(BinaryReader r) => r.ReadString() is { Length: > 0 } s ? s : null;

    // For testing without the game's window: MEITOU_BELL_TEST=<ring tick>,<all clear tick> rings by itself and writes what everyone does to test.txt
    static readonly long[] TestTicks = Environment.GetEnvironmentVariable("MEITOU_BELL_TEST")?.Split(',').Select(long.Parse).ToArray() ?? [];
    long _testStart = -1;

    void Test(World world)
    {
        if (TestTicks.Length != 2) return;
        if (_testStart < 0) _testStart = world.Tick;
        long at = world.Tick - _testStart;
        if (at == TestTicks[0] - 1) { Dump(world, "before"); DumpBase(world); }
        if (at == TestTicks[0]) Ring(world, true);
        if (at == TestTicks[0] + 1) Dump(world, "rang");
        if (at == TestTicks[1] - 1) Dump(world, "end of alarm");
        if (at == TestTicks[1]) Ring(world, false);
        if (at == TestTicks[1] + 900) Dump(world, "30 s after all clear");
    }

    void DumpBase(World world)
    {
        using var log = new StreamWriter(Path.Combine(folder, "base.txt"));
        log.WriteLine($"doors known {world.Fixtures.Doors is not null}");
        foreach (var b in world.Buildings.All.Where(b => b.Owner == Clan.Faction))
        {
            var doors = world.Fixtures.DoorsByBuilding[b.Id].ToList();
            bool gun = population?.Data?.Db.Find(b.Record)?.GetReferences("gun turret").Count > 0;
            if (doors.Count == 0 && !gun && b.Parent is not null) continue;
            log.WriteLine($"{b.Name} [{b.Id}] done {b.Complete} parent {b.Parent ?? "-"} at {b.Position.X:0},{b.Position.Y:0},{b.Position.Z:0} turret {gun} doors {doors.Count} gate {doors.Any(d => d.IsGate)}"
                + $" spot {(doors.Count > 0 && world.Fixtures.DoorSpotOf(doors[0]) is { } s ? s.Centre.ToString() : "none")}");
        }
    }

    void Dump(World world, string when)
    {
        using var log = new StreamWriter(Path.Combine(folder, "test.txt"), append: true);
        log.WriteLine($"== {when}, tick {world.Tick}, ringing {_ringing}");
        foreach (var p in People(world))
        {
            _called.TryGetValue(p.Lasting, out var c);
            log.WriteLine($"{p.Cold.Name,-14} level {p.Level,3:0} [{p.Cold.Orders}] order {p.Cold.OrderQueue.Front?.Row.ToString() ?? "-"} jobs {p.Cold.Jobs.Count} held {p.Cold.InSomething}"
                + $" indoors {world.Walkability.InteriorNear(p.Position, 5) ?? "-"} at {p.Position.X:0},{p.Position.Z:0}"
                + (c is null ? "" : $" | {(c.Fights ? "fights" : "hides")} turret {c.Turret ?? "-"} house {c.House ?? "-"} from goal {(c.Point == default ? -1 : Flat(c.Point, p.Position)):0}"));
        }
    }
}
