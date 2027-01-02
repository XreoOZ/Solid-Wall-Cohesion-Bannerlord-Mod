# Solid Wall & Morale Realism (`SolidWallCohesion`)

A single-player Mount & Blade II: Bannerlord mod focused on infantry cohesion, morale, and coordinated battle behavior. Realistic Battle Mod (RBM) support is optional.

## Features
- **Infantry cohesion and morale:** Tracks each regiment's main body, discourages isolated soldiers from chasing bait, and applies morale and regrouping behavior to separated or locally overwhelmed infantry.
- **Disciplined AI infantry:** Advances in formation instead of making chaotic charges, adjusts formation width and rank depth, raises Shield Wall when threatened, and uses weapon spacing and spear/sword selection.
- **Frontline defense:** Adds anti-charge wall effects, anti-wrap width bracing, organic frontline movement, and capped tactical withdrawals when infantry is flanked or losing badly.
- **Infantry behavior groups:** Eligible infantry use a Frontliner/Anchor and up to two Flankers; there is no separate Skirmisher regiment. Allocation ignores enemy troop counts and targets 90% Frontliner and 10% Flankers, rounded to whole troops and split across available Flanker formations. Enemy roles split at deployment; player roles split only after Delegate Command (F6) gives the formation to AI. The Frontliner targets the enemy Frontliner first and falls back to another enemy formation only if none exists.
- **Infantry battle phases:** Throwable carriers keep the Shield Wall and begin volleys only when every carrier, including rear ranks, is within its own estimated throw range. Fall Back keeps the formation facing the enemy in Shield Wall. The anti-charge damage bonus is suppressed when both Frontliners are in Shield Wall.
- **Infantry ranks:** Active infantry lines are kept at three ranks minimum when troop count and formation constraints allow; shield users are sorted ahead of non-shield users.
- **Infantry AI diagnostics:** Shows a movable, read-only status panel for both sides' infantry regiments and role labels above role formation counts on battlefield markers.
- **Archer and projectile tactics:** Coordinates archer volleys and Fire-at-Will releases, screens archers with infantry, manages archer skirmish distance and retreat, and prevents infantry with thrown weapons from kiting.
- **Morale and routing:** Supports local frontline overwhelm effects and global rout conditions, with related settings exposed in Mod Configuration Menu (MCM).
- **Battle orders and HUD:** Adds an infantry skirmish order toggle, Fire-at-Will behavior support, and an optional infantry morale bar.
- **Delegate command (F6):** Keeps split role regiments delegated and separate, including after the player is incapacitated, while preserving AI infantry tactics and retreat behavior with RBM.

## Recent Updates

### 2027-01-02

- Limited custom infantry roles to Frontliner and Flanker, with fixed 90/10 Frontliner-to-Flanker allocation regardless of enemy troop count.
- Kept Flankers at the Anchor's wings until Anchor contact, then advanced them in Shield Wall to attack the enemy line's front corner.
- Enforced three-rank infantry lines, shield-first rank sorting, and reduced repeated per-agent movement-order lookups.
- Used each carrier's throw range to position volleys for the whole formation, including rear ranks; tied melee approach spacing to equipped weapon reach.
- Widened the regiment action/status panel.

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

Open **Mod Options -> Solid Wall & Morale Realism**. Each setting's MCM tooltip explains what it changes and how it interacts with the related settings. With **Use Longest Weapon Reach** enabled, melee approach spacing uses sampled equipped-weapon reach; when disabled, it uses currently wielded melee weapons instead. Vanilla or RBM remains responsible for choosing which weapon to wield. Throwing approach uses each eligible carrier's estimated range, so the farthest carrier governs when the formation is ready to throw. Infantry movement does not stop at an added 5–8 m melee threshold: melee hits and the advantage-based no-hit timing govern when the formation holds or presses again. **Frontline Outnumber Ratio** governs local morale shock/regrouping based on nearby and support-zone ally counts; **Global Rout: Enemy Ratio** can rout a whole side when the opposing side has the configured multiple of active, non-retreating troops. Settings are grouped by feature: General, Infantry AI, Cohesion & Morale, Overwhelm & Rout, Formations & Defense, Frontline Tactics, Archers & Skirmish, and HUD & Audio.

## Local Advantage / Disadvantage

`FormationAdvantageSystem` compares nearby friendly melee power with nearby enemy melee power for combat behavior only; troop-count mismatch never blocks role splitting or changes the allocation. The target is **90% Frontliner and 10% Flankers**, rounded to whole troops and split across available Flanker formations while retaining at least one Frontliner. If a formation slot is unavailable, troops that cannot be assigned remain with the Frontliner. Enemy roles split at deployment; player roles split after Delegate Command (F6). Flankers hold on the Anchor's wings until physical contact between the friendly and enemy Anchors, then advance in Shield Wall to attack the enemy formation's front corner and regroup instead of making a dangerous deep attack when local power advantage is lost. Infantry lines are kept at three ranks minimum when possible, with shield users sorted to the front. Close-combat holds use actual melee-hit signals and the advantage-based no-hit delay instead of a fixed melee-distance cutoff. Advantage uses a 0.35-second no-hit delay; other ratios use 1.2 seconds. Enemy/friendly power ratios up to 1.25 keep full anti-charge wall pressure, which tapers smoothly to 0.25 at a 2.75 ratio.

## Installation
Place the `SolidWallCohesion` module folder in `Mount & Blade II Bannerlord\Modules\` and enable **Solid Wall & Morale Realism** in the launcher.
