using Meitou.Game.Host.Input;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Population;

namespace AlarmBell;

// Alarm bell: like the town bell in Age of Empires. Ring it and fighters man the turrets and gather at the gate while everyone else runs
// inside and stays out of the fight. Ring it again and everyone goes back to what they were doing
public sealed class AlarmBellMod : IMod
{
    internal static readonly AlarmBellSettings Settings = new();

    public void Initialize(ModContext context)
    {
        Look.Warm();
        context.AddSettings(Settings);
        context.RegisterCommand("alarmbell.ring", new RingCodec());
        context.RegisterCommand("alarmbell.role", new RoleCodec());
        context.RegisterSnapshotExtra("alarmbell.view", new SharedCodec<BellView>());
        context.AddSystem("alarmbell", build =>
        {
            var population = build.Find<PopulationSystem>();
            return new BellClans(() => new BellSystem(population, context.Folder));
        }, SystemAnchor.End);
        context.AddFrame(frame => BellSystem.Receive(frame.Snapshot));
        AppDomain.CurrentDomain.SetData("sivert.alarmbell.ringing", (Func<bool>)(() => BellSystem.Ringing));
        AppDomain.CurrentDomain.SetData("sivert.alarmbell.ringing.clan", (Func<int, bool>)BellSystem.RingsFor);
        var ui = new BellUi(context);
        ui.Attach();
        context.AddUi(ui);
        // N is free in the game's own controls. The game leaves a default out when something else already has the key
        context.AddKeyAction("ring", "Ring the alarm bell", _ => BellUi.Ring(context), Binding.Of(Key.N));
    }
}

// Shown in the game under Settings, Mods
public sealed class AlarmBellSettings
{
    [Setting("Fighters from combat level", Hint = "Anyone this good in a fight defends the base, everyone else hides. You can also pick for each person in their right-click menu",
        Min = 0, Max = 100, Step = 5)]
    public int FighterLevel { get; set; } = 20;

    [Setting("Man the turrets", Hint = "Up to half of your fighters go to the turrets, the best shots first")]
    public bool Turrets { get; set; } = true;

    [Setting("Drop heavy backpacks", Hint = "Fighters put down a backpack that slows them down, and fetch it after the all clear. They keep bolts and first aid kits on them")]
    public bool DropBackpacks { get; set; } = true;

    [Setting("Bell sound", Hint = "Play a bell when you ring it")]
    public bool Sound { get; set; } = true;
}
