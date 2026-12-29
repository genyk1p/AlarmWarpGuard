# AlarmWarpGuard

The stock alarm clock no longer lets the time warp run through an alarm that should stop it, and no ship misses its maneuver while you fly another one.

Forum thread: https://forum.kerbalspaceprogram.com/topic/232240-112x-alarm-warp-guard-020-the-stock-alarm-clock-no-longer-lets-the-warp-run-through-an-alarm/

## The problem

The stock alarm clock of Kerbal Space Program 1.12 can let the time warp run straight through an alarm that should stop it.
With an «SOI change» alarm set to stop the warp, a vessel warping at ×100 000 to an encounter with Minmus entered Minmus'
sphere of influence at ×100 000, flew through the periapsis, and the alarm went off only before the exit.

What happens in the stock game:

- An alarm of an orbit's event (SOI change, apoapsis, periapsis) takes the event's time from the vessel's patched orbit anew
  every frame. At high warp the patched conics may lose an encounter for a moment (the trajectory shows no encounter for about
  a hundred frames). The alarm jumps to the end of the orbit, nothing lowers the warp, and once the vessel is in the new sphere
  of influence the alarm takes its exit.
- The warp is lowered only in the last ~1.2 s of real time before an alarm, one step at a time, waiting for each smooth step.

## What it does

- **While the warp runs on rails and the vessel's trajectory shows no SOI change at all (the encounter lost), an SOI alarm keeps
  its time.** An encounter the solver does report, later than before, is followed — an orbit may change on rails (persistent
  thrust of KSP Interstellar Extended), and at ×1 or in physics warp the alarm follows its event as before (a burn may move it).
  Apoapsis and periapsis alarms are not held this way: the lost encounter does not move them.
- **An alarm whose time has passed in one step of warp fires at once** instead of moving on to the next event.
- **Before an alarm that stops the warp or pauses the game, the warp on rails is brought down at once, step by step,** so that the
  time left always takes at least 2 s of real time: from ×100 000 the vessel stops at ×1 a few seconds of game time before the
  alarm. The physics warp is left alone, the warp is never raised, and the stock «warp to» heading for a moment before the alarm
  (a maneuver node, an apsis, a point on the map) is left to stop there itself.
- With the author's Homestead mod installed, the warp comes down at the pace of Homestead's autopauses
  instead. It is found by name at runtime; nothing else is needed without it.

## Maneuvers of all your ships (0.3.0)

Did you plan a maneuver and go to another ship? The stock game says nothing when its time comes. The mod watches the maneuvers of all ships, no alarm is needed:

- **Before the burn.** Three minutes before the engine has to start, the warp stops, the game pauses, and a window offers to go to the ship. The start of the burn is the one the game
  counts itself while you fly the ship; when the game has not counted the ship's delta-v, the mod counts by the engines that are on. It is remembered. A probe with a weak engine that has to burn for two hours is told of 72 minutes before the maneuver, not at it.
- **A missed maneuver.** It is in the past and was not flown: the game pauses, and you go to the ship, delete the maneuver, or leave it (then it is never spoken of again).
- **The ship you fly:** before the burn only a line on the screen, and only when the warp carries you past the moment; if you warp past the maneuver itself, the same window without «go».

It keeps silent while the burn runs, while MechJeb carries the maneuver out (unless MechJeb has not lit the engine a minute after the burn should have begun: then the game pauses and says so), when a stock «warp to» goes to that very maneuver, when the maneuver is flown but not deleted (5 % or 1 m/s is
left), and when a stock alarm on the maneuver will stop the time anyway.

The game counts the start of a burn only for the first maneuver of a ship, and only while you fly it. The second and later ones, and those of ships you have not flown since you installed the
mod, are told of three minutes before the maneuver itself: set a stock alarm for a long burn there.

**Settings:** the difficulty settings, page «Alarm Warp Guard» — watch the maneuvers (yes), stop before the burn (yes), how many minutes before (3).

KSP.log lines start with `[AlarmWarpGuard]`.

## Requirements

- KSP 1.12.x
- Harmony 2.2.1 or newer (`000_Harmony`)

## Installation

- **CKAN:** search for "Alarm Warp Guard".
- **By hand:** download the zip from [Releases](https://github.com/genyk1p/AlarmWarpGuard/releases) and copy
  `GameData/AlarmWarpGuard` into the game's `GameData` folder. Install Harmony 2 as well if you do not have it yet.

Safe to add to or remove from an existing save: the mod adds no part modules, alarms stay stock alarms. The save gets one small node, `ALARM_WARP_GUARD` (what was said of the
maneuvers); without the mod the game drops it.

## Similar mods

- [Kerbal Alarm Clock](https://github.com/linuxgurugamer/KerbalAlarmClock) is a separate alarm system with its own warp handling; it
  does not change the stock alarm clock.
- [Alarm Enhancements](https://github.com/severedsolo/AlarmEnhancements) adds features to the stock alarm clock, an alarm on a maneuver of the ship you fly among them; it does not
  touch how the warp comes down before an alarm and says nothing of a maneuver already missed.

None known that fixes the overshoot itself.

## Building

```
dotnet build src -c Release
```

The build references the game's own assemblies; the KSP install path defaults to the Steam location, override it with the
`KSPDIR` environment variable or `-p:KSPDIR=...`. The DLL lands in `GameData/AlarmWarpGuard/Plugins`.

## AI disclosure

This mod was written in collaboration with **Claude Code** (Anthropic), models **Claude Opus 5.5** and **Claude Opus 5.6**. The code and documentation
were generated by the AI; the author defined the idea and requirements, reviewed the design and tested it in game.

## License

MIT, see [LICENSE](LICENSE). Author: Geny.

## По-русски

Стоковый будильник KSP 1.12 на большом ускорении времени может проскочить событие: будильник «смена сферы влияния» на
×100 000 срабатывал уже на выходе из сферы Минмуса. Мод:

- держит время будильника смены сферы влияния, пока траектория на ускорении на миг теряет встречу с телом;
- будильник, чьё время проскочило за один шаг ускорения, срабатывает сразу;
- заранее и по ступеням снижает ускорение перед будильником, который останавливает варп или ставит паузу, — не меньше 2 с
  реального времени до него;
- с модом Homestead того же автора снижает ускорение в темпе его автопауз;
- следит за манёврами всех кораблей (0.3.0): за три минуты до начала разгона ставит игру на паузу и предлагает перейти к кораблю, о пропущенном манёвре тоже говорит. Настройки — на странице
  «Alarm Warp Guard» настроек сложности.

Мод написан в соавторстве с **Claude Code** (Anthropic), модели **Claude Opus 5.5** и **Claude Opus 5.6**: код и документацию сгенерировал ИИ, автор
задал идею и требования, проверил архитектуру и протестировал в игре.
