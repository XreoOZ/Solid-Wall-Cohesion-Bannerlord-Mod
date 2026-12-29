# Solid Wall & Morale Realism (`SolidWallCohesion`)

A Mount & Blade II: Bannerlord mod (`v1.5.7`, RBM-compatible) that improves infantry formation discipline, local morale cohesion, and realistic routing.

## Features
- **Main Regiment Anchor (Anti Mini-Gang):** Tracks the densest cluster of each infantry formation. Soldiers or small sub-groups drifting too far from their main regiment lose solid-wall morale bonuses and regroup back to the main body.
- **Shoulder-to-Shoulder Discipline (Non-Charge):** In `Shield Wall`, `Line`, `Advance`, or `Hold`, infantry cannot wander off alone from their main regiment or nearest allies.
- **5m "Gang" Mechanic (`Charge`):** During a `Charge`, infantry fight aggressively when locally balanced (`1v1`, `2v2`), but become wavering and fall back to regroup with their main regiment if locally outnumbered (`1v2` or worse within 5m).
- **AI Formation Width Matching:** AI infantry formations automatically match the width of opposing infantry lines while preserving safe rank depth.
- **Frontline & Global Overwhelm Rout:** Heavily outnumbered troops in the local frontline (`4:1`) or global battle (`100 vs 5`) suffer morale shock and rout instead of fighting suicidally to the last man.
- **Keep Split Regiments on Delegate (F6):** Prevents AI Delegate Command from merging your manually split formations back together.
- **MCM v5 Support:** All thresholds, radii, and toggles are configurable in-game via **Mod Options -> Solid Wall & Morale Realism**.

## Requirements
- **Mod Configuration Menu v5 (`Bannerlord.MBOptionScreen`)** (and its standard dependencies: Harmony, ButterLib, UIExtenderEx)
- Compatible with **Realistic Battle Mod (RBM)** (place `Solid Wall & Morale Realism` below `RBM` in the launcher).

## Installation
Copy the `SolidWallCohesion` folder into your `Mount & Blade II Bannerlord\Modules\` directory and enable **Solid Wall & Morale Realism** in the launcher.
