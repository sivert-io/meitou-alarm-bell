using System.Numerics;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Fcs;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Items;
using Meitou.Simulation.Player;
using Meitou.Simulation.Population;

namespace AlarmBell;

// Fighters put down a backpack that makes them worse in a fight, and fetch it after the all clear. Bolts and first aid kits go into their own
// inventory first. When their bolts or their only weapon have to stay in the bag, they keep it on
sealed class Backpacks(PopulationSystem? population)
{
    const int MostTries = 5;
    const float Far = BellSystem.BaseRange * 2;      // nobody crosses the map for a backpack: they fetch it once they're back
    const float SameSpot = 40;      // a loaded save's bag is the one of its kind lying this close to where it was put down

    // A bag on the ground, by its owner's lasting id. Idle: they had no work, so they walk back to where they stood
    sealed class Bag
    {
        public string Record = "";
        public string Owner = "";
        public Vector3 At;
        public bool Idle;
        public Vector3 Stood;
        public int Tries;
        public ItemInstance? Item;      // not saved
        public bool Lost;               // the game cleared it away
    }

    readonly Dictionary<ulong, Bag> _bags = [];

    public bool Any => _bags.Count > 0;

    public bool Waiting(ulong owner) => _bags.ContainsKey(owner);

    public void PutDown(World world, int slot, CharacterCold cold, ulong owner, bool idle, Vector3 stood)
    {
        if (_bags.ContainsKey(owner) || population?.Data is not { } data || cold.Inventory is not { Backpack: { LockedOn: false } pack } inventory) return;
        if (!Hinders(data, cold, pack)) return;
        if (pack.Contents is { } contents)
        {
            foreach (var item in contents.Items.Where(i => IsBolt(cold, i) || IsKit(i)).ToList())
            {
                contents.Items.Remove(item);
                if (!inventory.AddTo("main", item)) contents.Items.Add(item);       // what didn't fit goes back where it lay
            }
            bool armed = cold.Fighter?.Weapon is { Data.IsUnarmed: false } || cold.Fighter?.Crossbow is not null;
            if (contents.Items.Exists(i => IsBolt(cold, i) || !armed && i.Type == FcsRecordType.Weapon)) return;
        }
        if (!inventory.Items.Remove(pack)) return;
        HeldItems.DropAhead(world, slot, pack);
        CharacterRefresh.Refresh(data, cold, CharacterRefreshKind.Equipment);
        _bags[owner] = new Bag { Record = pack.Record, Owner = cold.Name, At = Lying(world, pack)?.Position ?? world.Characters.Next[slot].Position, Idle = idle, Stood = stood, Item = pack };
    }

    // Worse at fighting or slower with it on, or carrying more than they can
    static bool Hinders(PopulationData data, CharacterCold cold, ItemInstance pack) =>
        cold.Fighter is { EncumbranceFactor: < 1 } || data.Db.Find(pack.Record) is { } record && (record.GetInt("combat skill bonus", 0) < 0
            || record.GetFloat("combat speed mult", 1) < 1 || record.GetFloat("athletics mult", 1) < 1 || record.GetFloat("stealth mult", 1) is >= 0 and < 1);

    static bool IsBolt(CharacterCold cold, ItemInstance item)
    {
        if (cold.Fighter?.Crossbow?.Data is not { } crossbow) return false;
        for (int k = 0; k < crossbow.AmmoCount; k++)
            if (crossbow.AmmoAt(k) == item.Record) return true;
        return false;
    }

    static bool IsKit(ItemInstance item) => item.ItemFunction is ItemInfo.FirstAidKitFunction or ItemInfo.RobotKitFunction;

    // The game clears away what lies on the ground once everyone has left the area. Then the owner gets their bag back, as if they took it along
    public void Watch(World world)
    {
        foreach (var (owner, bag) in _bags.OrderBy(b => b.Key).ToList())
        {
            if (!bag.Lost)
            {
                var lying = Find(world, bag);
                if (lying is not null) bag.Item = lying.Item;
                if (lying is not null || bag.Item is null || Someone(world, bag)) continue;
                bag.Lost = true;
            }
            if (!world.Characters.TryResolveNext(world.LastingIds.Find(new LastingId(owner)), out int slot) || Clan.Ours(world, slot) is not { Inventory: { } inventory } cold) continue;
            _bags.Remove(owner);
            if (inventory.Backpack is null && InventoryCommands.TryWearBag(inventory, bag.Item!, cold))
            {
                if (population?.Data is { } data) CharacterRefresh.Refresh(data, cold, CharacterRefreshKind.Equipment);
            }
            else HeldItems.DropAhead(world, slot, bag.Item!);
        }
    }

    // Whether someone has the bag now, or a player's people are close enough to have picked it up
    static bool Someone(World world, Bag bag)
    {
        var table = world.Characters;
        for (int slot = 0; slot < table.HighWater; slot++)
        {
            if (table.Cold(slot) is not { } cold || !table.TryResolveNext(table.IdOf(slot), out _)) continue;
            if (cold.IsPlayer && Flat(table.Next[slot].Position, bag.At) < BellSystem.BaseRange || cold.Inventory?.Items.Contains(bag.Item!) == true) return true;
        }
        return false;
    }

    static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new(a.X, a.Z), new(b.X, b.Z));

    static GroundItem? Find(World world, Bag bag) => bag.Item is { } known ? Lying(world, known) : world.GroundItems.All.Where(g => g.Item.Record == bag.Record && Vector3.Distance(g.Position, bag.At) < SameSpot)
        .MinBy(g => Vector3.Distance(g.Position, bag.At));

    // After the all clear: everyone who can walks to their bag and puts it back on
    public void Fetch(World world, IReadOnlyDictionary<ulong, (int Slot, CharacterCold Cold, bool Free)> people)
    {
        foreach (var (owner, bag) in _bags.OrderBy(b => b.Key).ToList())
        {
            if (bag.Lost) continue;
            var lying = Find(world, bag);
            if (lying is null)
            {
                _bags.Remove(owner);
                bool ours = bag.Item is { } item && people.Values.Any(p => p.Cold.Inventory?.Items.Contains(item) == true);
                if (!ours) Clan.Post(world, $"Alarm bell: {bag.Owner}'s backpack is gone.");
                continue;
            }
            bag.Item = lying.Item;
            if (!people.TryGetValue(owner, out var person) || person.Cold.Inventory is not { Backpack: null } inventory)
            {
                Leave(world, owner, bag);
                continue;
            }
            if (!person.Free) continue;
            if (PickUps.InReach(world.Characters.Next[person.Slot].Position, lying.Position))
            {
                bool walking = Ours(person.Cold, lying);
                if (!InventoryCommands.TryWearBag(inventory, lying.Item, person.Cold))
                {
                    Leave(world, owner, bag);
                    continue;
                }
                world.GroundItems.Take(lying.Id);
                _bags.Remove(owner);
                if (population?.Data is { } data) CharacterRefresh.Refresh(data, person.Cold, CharacterRefreshKind.Equipment);
                if (walking) PlayerOrders.Stop(world, person.Slot, person.Cold);
                if (bag.Idle && person.Cold.OrderQueue.Front is null) world.GiveOrder(world.Characters.IdOf(person.Slot), TaskType.MoveCusOrdered, point: bag.Stood);
                continue;
            }
            if (person.Cold.OrderQueue.Front is not null) continue;      // on their way, or doing something the player asked for
            if (Flat(world.Characters.Next[person.Slot].Position, lying.Position) > Far) continue;
            if (bag.Tries++ < MostTries) world.GiveOrder(world.Characters.IdOf(person.Slot), TaskType.MoveCusOrdered, point: lying.Position);
            else Leave(world, owner, bag);
        }
    }

    // The bell rings again: whoever was on their way starts over after the next all clear
    public void Pause()
    {
        foreach (var bag in _bags.Values) bag.Tries = 0;
    }

    void Leave(World world, ulong owner, Bag bag)
    {
        _bags.Remove(owner);
        Clan.Post(world, $"Alarm bell: {bag.Owner}'s backpack is still on the ground at your base.");
    }

    static bool Ours(CharacterCold cold, GroundItem lying) =>
        cold.OrderQueue.Front is { Row: TaskType.MoveCusOrdered } order && Vector3.Distance(order.Point, lying.Position) < 1;

    static GroundItem? Lying(World world, ItemInstance item) => world.GroundItems.All.FirstOrDefault(g => ReferenceEquals(g.Item, item));

    public void Write(BinaryWriter w)
    {
        w.Write(_bags.Count);
        foreach (var (owner, bag) in _bags.OrderBy(b => b.Key))
        {
            w.Write(owner);
            w.Write(bag.Record);
            w.Write(bag.Owner);
            BellSystem.Put(w, bag.At);
            w.Write(bag.Idle);
            BellSystem.Put(w, bag.Stood);
        }
    }

    public void Read(BinaryReader r)
    {
        for (int i = r.ReadInt32(); i > 0; i--)
            _bags[r.ReadUInt64()] = new Bag { Record = r.ReadString(), Owner = r.ReadString(), At = BellSystem.Get(r), Idle = r.ReadBoolean(), Stood = BellSystem.Get(r) };
    }

    public void Clear() => _bags.Clear();
}
