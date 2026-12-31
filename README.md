![Meitou Alarm Bell](images/banner.jpg)

# Meitou Alarm Bell

Ring a bell when raiders come. Your fighters go to the turrets and the gate, and everyone else runs inside. Ring it again and they go back to work.

| | |
|---|---|
| **Website** | [mods.sivert.io/alarm-bell](https://mods.sivert.io/alarm-bell) |
| **Tested on** | Meitou 0.59.2 |
| **License** | [PolyForm Noncommercial 1.0.0](LICENSE.md) |

An unofficial community mod for [Meitou](https://github.com/VlcekM/MeitouClient), the open-source Kenshi client. The Meitou team didn't make it and doesn't endorse it.

## Install

1. [Subscribe on the Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3863589337).
2. Enable **AlarmBell** in the Meitou launcher's mod list.
3. Click **Main menu** in the launcher and load your save from there. Don't use **Continue** the first time. It loads the mods your save was made with, so this one won't be on.

![Main menu in the Meitou launcher, next to Continue](images/launcher.jpg)

Steam keeps it up to date.

<details>
<summary><b>Install without Steam</b></summary>

1. Download **AlarmBell.zip** from the [latest release](https://github.com/sivert-io/meitou-alarm-bell/releases/latest).
2. Unzip it into Kenshi's `mods` folder, so you get `Kenshi\mods\AlarmBell\AlarmBell.dll`. With Steam that's usually `C:\Program Files (x86)\Steam\steamapps\common\Kenshi\mods`.
3. Enable it and start with **Main menu**, as above.

To update, close the game and unzip the new release over the old folder. The game locks the mod while it runs.

</details>

<details>
<summary><b>Build from source</b></summary>

Needs the .NET 11 SDK. Run `.\build.ps1`. It builds the mod and copies it to Kenshi's `mods\AlarmBell`. Set `KENSHI_PATH` or pass `-KenshiPath` if Kenshi isn't in Steam's default folder.

</details>

## How to use it

**1. Ring the bell.** Press **N**, or click **Bell** above the Command Dock in the bottom right. Everyone's portrait shows what they do: crossed swords for those who fight, a house for those who hide.

![The Bell button above the Command Dock](images/ab_1_bell.jpg)

**2. Fighters take their posts.** Up to half of them go to your turrets. The rest stand inside the gate closest to the enemy. No gate? They stand outside a house instead. Fighters also put down a backpack that slows them down, and pick it up again after the all clear. Bolts and first aid kits stay on them.

![Two of the fighters waiting at the gate](images/ab_2_gate.jpg)

**3. Everyone else hides.** They spread out over your houses and stay there until the all clear.

![Four workers waiting inside a house](images/ab_3_hiding.jpg)

**4. Pick who fights.** Right-click one of your people and pick **On alarm: fight**, **On alarm: hide** or **On alarm: ignore**. Someone who ignores it keeps working. Their character panel shows what they do. **Make jailer** in the picture comes from my Recruit mod.

![On alarm: hide in the right-click menu](images/ab_4_pick.jpg)

**5. Ring the all clear.** Press **N** again, or click **All clear**, and everyone goes back to work. You get a message when there are no enemies left near your base.

![Portraits with swords on those who fight and a house on those who hide](images/ab_5_all_clear.jpg)

You can change how good someone has to be to fight, turn off turret duty and the backpack part, and mute the bell under **Settings, Mods**. The key is in the game's controls.

## Good to know

- It calls people who are near a building of yours. Squads out travelling keep going, and join in if they come home while the bell rings.
- A fighter keeps the backpack on if the bolts for their crossbow don't fit anywhere else, or if their only weapon is in it.
- No houses? Workers stay where they are, but keep out of the fight.
- More than one town? Everyone stays in their own. A mine or farm without a house or gate uses the closest town, if it isn't too far away.
- If you give someone an order during the alarm, the bell leaves them alone until the all clear.
- People who are knocked out, in bed or carrying someone are called when they're free again.
- **Ring the all clear before you remove the mod.** Otherwise jobs stay switched off, and you have to turn them on yourself.
- Works with the Fiefdom mod. The bell only calls your own squads.

## Something not working?

- Check that the mod is on in the launcher, and that you started with **Main menu**, not **Continue**.
- N does nothing? Something else may already use the key. Click **Bell** instead, or pick another key in the game's controls.
- Still stuck? [Open an issue](https://github.com/sivert-io/meitou-alarm-bell/issues) with your Meitou version and what you see. A screenshot helps a lot.

<details>
<summary><b>Releasing (for maintainers)</b></summary>

- **GitHub:** push a tag like `v0.2.0`. GitHub Actions builds the mod and attaches the zip to a release.
- **Steam Workshop:** run `.\publish.ps1 -Note "What changed"` on Windows. It uploads through the Steam that's running, so there's nothing to sign in to. You need Kenshi installed. The first run creates a private item and saves its id in `workshop/id.txt` (commit it). Add `-Public` to make it public. An optional `workshop/preview.png` (under 1 MB) becomes the Workshop picture.

</details>

## License

[PolyForm Noncommercial 1.0.0](LICENSE.md). Free to use, share and change for anything noncommercial. Commercial use isn't allowed.

## My other mods

Each mod works on its own. [Get them all in one collection.](https://steamcommunity.com/sharedfiles/filedetails/?id=3861093187) Or see them all at [mods.sivert.io](https://mods.sivert.io).

[![Meitou Work Manager](https://raw.githubusercontent.com/sivert-io/meitou-work-manager/main/images/banner.jpg)](https://github.com/sivert-io/meitou-work-manager)

**[Meitou Work Manager](https://github.com/sivert-io/meitou-work-manager)**: Puts everyone in your base on the job they're best at.

[![Meitou Alt Overview](https://raw.githubusercontent.com/sivert-io/meitou-alt-overview/main/images/banner.jpg)](https://github.com/sivert-io/meitou-alt-overview)

**[Meitou Alt Overview](https://github.com/sivert-io/meitou-alt-overview)**: Hold Alt to see what every farm and machine is doing.

[![Meitou Recruit](https://raw.githubusercontent.com/sivert-io/meitou-recruit/main/images/banner.jpg)](https://github.com/sivert-io/meitou-recruit)

**[Meitou Recruit](https://github.com/sivert-io/meitou-recruit)**: Pay people to join, or turn your prisoners into recruits.

[![Meitou Item Finder](https://raw.githubusercontent.com/sivert-io/meitou-item-finder/main/images/banner.jpg)](https://github.com/sivert-io/meitou-item-finder)

**[Meitou Item Finder](https://github.com/sivert-io/meitou-item-finder)**: Type a name, and every chest, machine and person that has it lights up.

[![Meitou Raid Warning](https://raw.githubusercontent.com/sivert-io/meitou-raid-warning/main/images/banner.jpg)](https://github.com/sivert-io/meitou-raid-warning)

**[Meitou Raid Warning](https://github.com/sivert-io/meitou-raid-warning)**: See who's coming to your base, how many they are and when they get there.

[![Meitou Auto Equip](https://raw.githubusercontent.com/sivert-io/meitou-auto-equip/main/images/banner.jpg)](https://github.com/sivert-io/meitou-auto-equip)

**[Meitou Auto Equip](https://github.com/sivert-io/meitou-auto-equip)**: One click, and everyone puts on the best gear you own.

[![Meitou Shop](https://raw.githubusercontent.com/sivert-io/meitou-shop/main/images/banner.jpg)](https://github.com/sivert-io/meitou-shop)

**[Meitou Shop](https://github.com/sivert-io/meitou-shop)**: People from the towns near you come to your base and buy your stuff.

[![Meitou Rescuer](https://raw.githubusercontent.com/sivert-io/meitou-rescuer/main/images/banner.jpg)](https://github.com/sivert-io/meitou-rescuer)

**[Meitou Rescuer](https://github.com/sivert-io/meitou-rescuer)**: Your wounded get carried to a bed.

[![Meitou Stock Warning](https://raw.githubusercontent.com/sivert-io/meitou-stock-warning/main/images/banner.jpg)](https://github.com/sivert-io/meitou-stock-warning)

**[Meitou Stock Warning](https://github.com/sivert-io/meitou-stock-warning)**: Tells you before the food runs out.

[![Meitou Unload](https://raw.githubusercontent.com/sivert-io/meitou-unload/main/images/banner.jpg)](https://github.com/sivert-io/meitou-unload)

**[Meitou Unload](https://github.com/sivert-io/meitou-unload)**: Everyone empties their bags into the right chests.

[![Meitou Sell Junk](https://raw.githubusercontent.com/sivert-io/meitou-sell-junk/main/images/banner.jpg)](https://github.com/sivert-io/meitou-sell-junk)

**[Meitou Sell Junk](https://github.com/sivert-io/meitou-sell-junk)**: Sell all your rusted swords with one click.
