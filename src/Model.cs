using Meitou.Simulation;
using Meitou.Simulation.Network;

namespace AlarmBell;

// What someone does when the bell rings. Auto: decided by how good they are in a fight. Ignore: goes on as if it never rang
public enum BellRole : byte { Auto, Fight, Hide, Ignore }

public sealed record RingCommand(bool On) : SimCommand, IPausedCommand;

public sealed record RoleCommand(CharacterId Who, BellRole Role) : SimCommand, IPausedCommand;

sealed class RingCodec : ICommandCodec<RingCommand>
{
    public void Write(BinaryWriter writer, RingCommand command) => writer.Write(command.On);
    public RingCommand Read(BinaryReader reader, long tick) => new(reader.ReadBoolean()) { Tick = tick };
}

sealed class RoleCodec : ICommandCodec<RoleCommand>
{
    public void Write(BinaryWriter writer, RoleCommand command)
    {
        writer.Write(command.Who.Slot);
        writer.Write(command.Who.Generation);
        writer.Write((byte)command.Role);
    }

    public RoleCommand Read(BinaryReader reader, long tick)
    {
        var who = new CharacterId(reader.ReadInt32(), reader.ReadInt32());
        var role = (BellRole)reader.ReadByte();
        if (role > BellRole.Ignore) throw new InvalidDataException("Unknown alarm bell role.");
        return new RoleCommand(who, role) { Tick = tick };
    }
}

// What the interface shows, replaced whole whenever it changes. Called: who the bell called, and if they fight
sealed record BellView(bool Ringing, int Fighting, int Hiding, IReadOnlyDictionary<ulong, BellRole> Picked, IReadOnlyDictionary<ulong, bool> Called)
{
    // On a server: everyone who fights when it's up to their skills. A player's game only knows the skills of the people they have selected
    public IReadOnlySet<ulong>? Fighters { get; init; }

    public static readonly BellView Quiet = new(false, 0, 0, new Dictionary<ulong, BellRole>(), new Dictionary<ulong, bool>());
}
