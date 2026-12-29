# Changelog

## 0.3.2 — 2026-12-29

- No more «MechJeb is late» days before a maneuver, and no stop a day too early. With propellant for more than 100 000 seconds (weak ion engines with a big tank) the game gives up counting the
  delta-v of the ship and takes the start of every burn a day too early; engines it has not counted at all «start» at the maneuver itself. The mod now checks the game's number and, when it says
  nothing, counts the start by the engines that are on, their limiters, the mass and the propellant.
- With the engines off the last known start of the burn stays, so MechJeb that waits for an engine nobody has switched on is told of.
- When the start of a burn turns out to be more than half an hour later than was thought, the word before it is said anew.

## 0.3.1 — 2026-12-28

- Says nothing about the maneuvers that Relay Formation (0.4.0 and later) flies by itself, ship after ship: it goes to the ships and stops the time where it has to. All others are watched as before.

## 0.3.0 — 2026-12-28

- Watches the maneuvers of all ships, no alarm needed: the time stops three minutes before a burn starts and when a maneuver has passed without being flown; the game pauses, and a window
  offers to go to the ship, to delete the maneuver or to leave it. Before the burn of the ship you fly there is a line on the screen instead.
- The start of the burn is remembered, so a ship with a weak engine is told of in time.
- MechJeb flies the maneuver and has not lit the engine a minute after the burn should have begun: the game pauses and says so. MechJeb counts a long burn by all engines of the
  stage, lit or not, and can begin hours late.
- Silent while a burn runs, while MechJeb flies the maneuver in time, when it is flown but not deleted, and when a stock alarm on it will stop the time.
- Settings: the difficulty settings, page «Alarm Warp Guard». The save gets one node, `ALARM_WARP_GUARD`.

## 0.2.0 — 2026-11-27

First public release (0.1.0 was not published; its entry is in CHANGELOG.md). What the mod does:
- an SOI alarm keeps its time while the trajectory loses the encounter for a moment on rails;
- an alarm whose time passed in one step of warp fires at once;
- before an alarm that stops the warp or pauses the game, the warp on rails comes down step by step, at least 2 s of real time
  ahead.

New in 0.2.0 — only with the author's Homestead mod installed (not released yet); without it nothing changes:
- With Homestead installed, the warp comes down before an alarm at the pace of Homestead's autopauses: its rule
  (`Homestead.Autopause.Core.WarpLimit.MaxIndex` — the stock lead to ×1 divided by N) with its setting «faster by N»
  (`Homestead.Autopause.Autopauses.WarpFaster`) read live; found by reflection, no reference to Homestead's DLL. Measured on the
  save of the SOI overshoot (×100 000 to a Minmus encounter): N = 5 — ×1 in 4.4 s of real time, N = 1 — 23.6 s; 0.1.0 and the
  stock alarm clock took 35 s or more.
- With that pace, on rails, the stock alarm clock's own lowering (AlarmClockScenario.HandleWarpActions: a step once the alarm is
  1.2 s of real time ahead) is skipped: it came before the faster pace at every step. The alarm itself fires as before.
- With that pace a floor of its own: never a rate at which two of the longest frames (the game's «Max Physics Delta-Time») reach
  the alarm — whatever Homestead's rule answers (a larger N, a changed rule); a warning once a scene when it bites. At 0.04 s it
  never does. The alarm clock's «warp changed» sign is kept as the stock method sets it.
- Without Homestead, or with its rule not found or failing: the 0.1.0 pace (2 s of real time ahead), the stock lowering kept,
  one line in KSP.log.
- For tests: `HomesteadPace.Use` (off — the 0.1.0 pace with Homestead too), `HomesteadPace.RulesType` / `SettingType` and
  `HomesteadPace.Reload()` (the «not found» path); the trace line has the real time and the pace.

## 0.1.0 — 2026-11-26
- An SOI alarm seen ahead keeps its time (and its saved node time) while the warp runs on rails and the vessel's patch is FINAL:
  the patched conics losing an encounter for a moment no longer moves it to the end of the orbit (and then to the SOI's exit). A
  later encounter the solver reports is followed (KSPIE's persistent thrust changes orbits on rails).
- An orbit alarm whose time passed in one step of warp fires at once instead of moving on to the next event.
- Before the nearest alarm that stops the warp or pauses the game, the warp on rails is lowered at once to the highest rate that
  still needs 2 s of real time to reach it — never raised; a stock «warp to» whose target comes first is left alone.
- For tests: `Guard.Enabled` (the lowering) and `Guard.Hold` (the alarm kept) — off: as in the stock game; `Guard.Trace` — a
  KSP.log line each frame near such an alarm.
