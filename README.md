# Solid Wall & Morale Realism (`SolidWallCohesion`)

A single-player Mount & Blade II: Bannerlord mod focused on infantry cohesion, morale, and coordinated battle behavior. Realistic Battle Mod (RBM) support is optional.

## Features
- **Infantry cohesion and morale:** Tracks each regiment's main body, discourages isolated soldiers from chasing bait, and applies morale and regrouping behavior to separated or locally overwhelmed infantry.
- **Disciplined AI infantry:** Advances in formation instead of making chaotic charges, adjusts formation width and rank depth, raises Shield Wall when threatened, and uses weapon spacing and spear/sword selection.
- **Frontline defense:** Adds anti-charge wall effects, anti-wrap width bracing, organic frontline movement, and capped tactical withdrawals when infantry is flanked or losing badly.
- **Coordinated infantry wings:** Smaller infantry formations escort and protect the main line, intercept threats to its flanks, and exploit openings after the frontline engages.
- **Archer and projectile tactics:** Coordinates archer volleys and Fire-at-Will releases, screens archers with infantry, manages archer skirmish distance and retreat, and prevents infantry with thrown weapons from kiting.
- **Morale and routing:** Supports local frontline overwhelm effects and global rout conditions, with related settings exposed in Mod Configuration Menu (MCM).
- **Battle orders and HUD:** Adds an infantry skirmish order toggle, Fire-at-Will behavior support, and an optional infantry morale bar.
- **Delegate command (F6):** Preserves manually split player regiments while delegated, and keeps AI infantry tactics and retreat behavior working with RBM.

## Recent Updates

### 2026-12-31

- Fixed RBM `TacticDwell` retreat handling under Delegate Command (F6).
- Disabled default player-infantry auto-skirmishing and prevented javelin infantry from kiting.
- Enabled earlier archer deployment (up to 200 m), adjusted archer retreat distances to 55 m / 85 m, and synchronized Fire-at-Will salvos.
- Fixed an AI spawn freeze by limiting `ArcherVolleyDuel` to effective bow range and adding an escape from prolonged hill stalls.
- Fixed Hold Fire movement freezes and manual Fire order handling; improved equal-strength defender advance and six-scenario flank-wing coordination.

## Source Layout

The launcher still loads one module and one DLL. All AI logic lives under `src/AIBehavior`: `Coordinator` schedules feature services, `InfantryBehavior` and `ArcherBehavior` hold their role-specific behavior, and `Shared`, `Tactics`, `Morale`, and `Audio` contain cross-role systems. `Configuration` and `Integration` remain separate because they serve the whole module.

## Requirements
- **Mod Configuration Menu v5** (`Bannerlord.MBOptionScreen`) and its standard dependencies.
- **Harmony** (loaded before this module).
- **Realistic Battle Mod (RBM)** is optional; when installed, place this module after RBM in the launcher.

## Configuration

Open **Mod Options -> Solid Wall & Morale Realism**. Settings are grouped by feature: Infantry AI, Cohesion & Morale, Overwhelm & Rout, Formations & Defense, Frontline Tactics, Archers & Skirmish, and HUD & Audio. Not every internal threshold is exposed as a setting.

## Installation
Place the `SolidWallCohesion` module folder in `Mount & Blade II Bannerlord\Modules\` and enable **Solid Wall & Morale Realism** in the launcher.
