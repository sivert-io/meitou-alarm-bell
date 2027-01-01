using Meitou.Data.Gameplay.Bodies;
using Meitou.Game.Ui;
using Meitou.Modding;
using Meitou.Simulation;

namespace AlarmBell;

// The Bell button above the Command Dock, the rows in your own people's right-click menu, and the line on their character panel. Runs on the
// interface thread: reads what the simulation published, changes the world by queueing commands
sealed class BellUi(ModContext context) : IUiExtension
{
    readonly Icons _icons = new(context);

    public string Id => "alarmbell";

    internal static void Ring(ModContext context)
    {
        bool on = !BellSystem.Published.Ringing;
        context.Enqueue(new RingCommand(on) { Tick = context.Tick });
        if (AlarmBellMod.Settings.Sound) context.PostInterfaceSound(on ? "alarm.wav" : "clear.wav");
    }

    public void Register(UiRegistration registration)
    {
        registration.AddMenuVerbs(MenuRows);
        registration.AddCharacterPanelLines(PanelLines);
    }

    // The button and the portrait icons. The game only takes these while the mod starts, and Register comes after that
    public void Attach()
    {
        // Quick: in a raid there's no time to open a menu first
        ModMenu.Add(context, "bell", 11, quick: true, (canvas, rect, _) =>
        {
            var view = BellSystem.Published;
            string tip = view.Ringing
                ? $"{view.Fighting} fighting, {view.Hiding} hiding. Press to send everyone back to work"
                : "Alarm bell: fighters defend the base, everyone else runs inside";
            string label = view.Ringing ? "All clear" : "Bell";
            bool icons = _icons.Works;
            bool pressed = Look.Option(canvas, "bell-pill", rect, icons ? "" : label, view.Ringing, tip);
            if (pressed) Ring(context);
            if (icons) _icons.Label(canvas, rect, view.Ringing ? "ringing" : "bell", label, view.Ringing ? canvas.Tokens.PaperLight : canvas.Tokens.Main);
            return pressed;
        });
        // While it rings, each portrait shows if that person fights or hides
        context.MeitouUi.AddPortraitOverlay((_, person, canvas, frame) =>
        {
            var view = BellSystem.Published;
            if (view.Ringing && view.Called.TryGetValue(person.LastingId.Value, out bool fights) && _icons.Works)
                _icons.Badge(canvas, frame, fights ? "fight" : "hide");
        });
    }

    static bool Mine(CharacterSnapshot? c) => c is { IsPlayer: true, Imprisoned: false, Animal: false } && c.Body is not { Dead: true } && !Coop.Theirs(c);

    static BellRole Picked(CharacterSnapshot c) => BellSystem.Published.Picked.GetValueOrDefault(c.LastingId.Value);

    static BellRole Does(CharacterSnapshot c) => Picked(c) switch
    {
        BellRole.Ignore => BellRole.Ignore,
        BellRole.Auto when Coop.Joined && BellSystem.Published.Fighters is { } fighters => fighters.Contains(c.LastingId.Value) ? BellRole.Fight : BellRole.Hide,
        var picked => Rules.Fights(picked, Rules.CombatLevel(c.StoredSkills)) ? BellRole.Fight : BellRole.Hide,
    };

    IEnumerable<UiMenuVerb> MenuRows(UiMenuTargetContext menu)
    {
        if (menu.Target.Kind != UiMenuTargetKind.Character || menu.Target.Character is not { } person || !Mine(person)) return [];
        // The two they don't do now
        var now = Does(person);
        return new[] { BellRole.Fight, BellRole.Hide, BellRole.Ignore }.Where(role => role != now).Select(role => new UiMenuVerb(
            role switch { BellRole.Fight => "On alarm: fight", BellRole.Hide => "On alarm: hide", _ => "On alarm: ignore" },
            () => context.Enqueue(new RoleCommand(person.Id, role) { Tick = context.Tick })));
    }

    IEnumerable<UiCharacterLine> PanelLines(UiCharacterContext panel)
    {
        if (panel.Character is not { } person || !Mine(person)) return [];
        return [new UiCharacterLine("On alarm", Does(person) switch { BellRole.Fight => "Fights", BellRole.Hide => "Hides", _ => "Ignores it" }, Tooltip:
            Picked(person) == BellRole.Auto ? "Decided by how good they are in a fight. Change it in their right-click menu" : "You picked this. Change it in their right-click menu")];
    }
}

static class Rules
{
    // Kenshi's own "combat level": the mean of the best attack, the best defence and the best of dexterity and strength
    public static float CombatLevel(Func<StatsEnumerated, float> skill) =>
        (MathF.Max(skill(StatsEnumerated.MartialArts), skill(StatsEnumerated.MeleeAttack))
         + MathF.Max(skill(StatsEnumerated.Dodge), skill(StatsEnumerated.MeleeDefence))
         + MathF.Max(skill(StatsEnumerated.Dexterity), skill(StatsEnumerated.Strength))) / 3;

    public static float CombatLevel(IReadOnlyList<float> stored) => CombatLevel(stat => (int)stat < stored.Count ? stored[(int)stat] : 0);

    public static bool Fights(BellRole picked, float level) =>
        picked == BellRole.Fight || picked == BellRole.Auto && level >= AlarmBellMod.Settings.FighterLevel;
}
