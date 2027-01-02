# Solid Wall & Morale Realism (`SolidWallCohesion`)

A single-player Mount & Blade II: Bannerlord mod focused on infantry cohesion, morale, and coordinated battle behavior. Realistic Battle Mod (RBM) support is optional.

## Features
- **Infantry cohesion and morale:** Tracks each regiment's main body, discourages isolated soldiers from chasing bait, and applies morale and regrouping behavior to separated or locally overwhelmed infantry.
- **Disciplined AI infantry:** Advances in formation instead of making chaotic charges, adjusts formation width and rank depth, raises Shield Wall when threatened, and uses weapon spacing and spear/sword selection.
- **Frontline defense:** Adds anti-charge wall effects, anti-wrap width bracing, organic frontline movement, and capped tactical withdrawals when infantry is flanked or losing badly.
- **Three-role infantry groups:** Eligible infantry form a Frontliner/Anchor, one Skirmisher regiment, and up to two Flanker regiments. Roles form at deployment for AI teams and when the player delegates with F6. Flankers stage on opposite Anchor wings and only maneuver after the friendly and enemy infantry Anchors make contact; Skirmishers close to throwable range, keep throwing while moving away from immediate threats, then transfer roles when out of ammo.
- **Infantry AI diagnostics:** Shows a movable, read-only status panel for both sides' infantry regiments and role labels above role formation counts on battlefield markers.
- **Archer and projectile tactics:** Coordinates archer volleys and Fire-at-Will releases, screens archers with infantry, manages archer skirmish distance and retreat, and prevents infantry with thrown weapons from kiting.
- **Morale and routing:** Supports local frontline overwhelm effects and global rout conditions, with related settings exposed in Mod Configuration Menu (MCM).
- **Battle orders and HUD:** Adds an infantry skirmish order toggle, Fire-at-Will behavior support, and an optional infantry morale bar.
- **Delegate command (F6):** Preserves manually split player regiments while delegated, and keeps AI infantry tactics and retreat behavior working with RBM.

## Recent Updates

### 2027-01-02

- Added deployment-time Anchor, Skirmisher, and Flanker roles driven by local infantry power.
- Kept Flankers on the Anchor's wings until Anchor-vs-Anchor contact; made Skirmishers approach throwable range before evading close threats while keeping Fire-at-Will active.
- Moved infantry engagement spacing 0.75 m closer, included side-wide troop-count parity in role allocation, and added regiment action/status markers.

### 2026-12-31

- Fixed RBM `TacticDwell` retreat handling under Delegate Command (F6).
- Disabled default player-infantry auto-skirmishing and prevented javelin infantry from kiting.
- Enabled earlier archer deployment (up to 200 m), adjusted archer retreat distances to 55 m / 85 m, and synchronized Fire-at-Will salvos.
- Fixed an AI spawn freeze by limiting `ArcherVolleyDuel` to effective bow range and adding an escape from prolonged hill stalls.
- Fixed Hold Fire movement freezes and manual Fire order handling; improved equal-strength defender advance.

## Source Layout

The launcher still loads one module and one DLL. All AI logic lives under `src/AIBehavior`: `Coordinator` schedules feature services, `InfantryBehavior` and `ArcherBehavior` hold their role-specific behavior, and `Shared`, `Tactics`, `Morale`, and `Audio` contain cross-role systems. `Configuration` and `Integration` remain separate because they serve the whole module.

## Requirements
- **Mod Configuration Menu v5** (`Bannerlord.MBOptionScreen`) and its standard dependencies.
- **Harmony** (loaded before this module).
- **Realistic Battle Mod (RBM)** is optional; when installed, place this module after RBM in the launcher.

## Configuration

Open **Mod Options -> Solid Wall & Morale Realism**. Each setting's MCM tooltip explains what it changes and how it interacts with the related settings. With **Use Longest Weapon Reach** enabled, **Weapon-Reach Spacing** uses the longest equipped melee weapon in each sampled front-line soldier's kit and advances to the strike distance at which at least 80% of the sample can attack. When disabled, it uses currently wielded melee weapons instead. Vanilla or RBM remains responsible for drawing and switching weapons. The same spacing logic is used for AI and player-directed infantry. In brief, **Frontline Outnumber Ratio** and **Minimum Frontline Enemies** govern local morale shock/regrouping around each infantry soldier; **Global Rout** is separate and can rout a whole side only after its active, non-retreating troop count falls below the configured maximum and the opponent meets the configured ratio. Settings are grouped by feature: General, Infantry AI, Cohesion & Morale, Overwhelm & Rout, Formations & Defense, Frontline Tactics, Archers & Skirmish, and HUD & Audio.

## Local Advantage / Disadvantage

`FormationAdvantageSystem` is the shared source of truth for infantry AI power decisions. It compares nearby friendly melee power with nearby enemy melee power, using formation melee power with formation power and troop count as fallbacks. A friendly-to-enemy ratio of **1.00 or higher** is even or advantageous; **below 0.80** is a clear disadvantage used by anti-bait behavior. Role allocation uses the greater of local melee-power ratio and the whole-side infantry-count ratio, so equal troop counts qualify even when the local power estimate is slightly below parity. Role formation requires a Frontliner/Anchor with at least **25 eligible infantry**: at parity, about 20% of eligible troops can form auxiliary roles; above parity, the role pool grows with the surplus (`max(20%, 1 - 1 / ratio)`, so 2:1 yields 50%). The pool is divided between throwable-weapon Skirmishers and Flankers as eligible units and free formation slots allow. Skirmishers are limited to one regiment and Flankers to two; if a role cannot be formed, its troops go to the other feasible role or remain with the Frontliner. A Skirmisher advances to throwable range first, keeps Fire-at-Will active while evading only immediate threats away from their location, and transfers to a Flanker if possible or back to the Frontliner when out of throwables. Flankers hold on opposite sides of the Frontliner without Shield Wall until physical contact between the friendly and enemy infantry Anchors, then maneuver toward their assigned enemy wing in Shield Wall; they regroup instead of making a dangerous deep attack when local power advantage is lost. Melee engagement spacing is reduced by 0.75 m from the measured weapon reach to bring short weapons into contact sooner. Advantage uses a 0.35-second no-hit delay; other ratios use 1.2 seconds. Enemy/friendly power ratios up to 1.25 keep full anti-charge wall pressure, which tapers smoothly to 0.25 at a 2.75 ratio. Advantage also spreads an eligible line toward its maximum width, but the two-rank cap always remains in force.

## Installation
Place the `SolidWallCohesion` module folder in `Mount & Blade II Bannerlord\Modules\` and enable **Solid Wall & Morale Realism** in the launcher.
