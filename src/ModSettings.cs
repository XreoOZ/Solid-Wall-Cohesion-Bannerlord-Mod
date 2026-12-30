using System;
using Newtonsoft.Json;
using MCM.Abstractions.Attributes;
using MCM.Abstractions.Attributes.v2;
using MCM.Abstractions.Base.Global;

namespace SolidWallCohesion
{
    public sealed class ModSettings : AttributeGlobalSettings<ModSettings>
    {
        public override string Id
        {
            get { return "SolidWallCohesion_v1"; }
        }

        public override string DisplayName
        {
            get { return "Solid Wall & Morale Realism"; }
        }

        public override string FolderName
        {
            get { return "SolidWallCohesion"; }
        }

        public override string FormatType
        {
            get { return "json2"; }
        }

        private bool _enableMod = true;
        private bool _enableRegroupPullBack = true;
        private bool _enableWidthMatching = true;
        private bool _enableAIAutoShieldWall = true;
        private bool _enableOverwhelmRout = true;
        private bool _keepSplitRegimentsOnDelegate = true;
        private bool _enableCombatSpacing = true;
        private bool _showMoraleBar = false;
        private bool _shieldWallStayStill = true;
        private bool _aiInfantryAdvanceInsteadOfCharge = true;
        private bool _aiDepleteProjectilesFirst = true;
        private bool _preferLongestMeleeWeapon = true;
        private bool _aggressiveShieldWallCombat = true;
        private bool _enableBattleWarcries = true;

        // 5. Anti-Charge Wall Superiority (v3.5)
        private bool _enableAntiChargeWall = true;
        private int _wallFrontalDamageReduction = 30;
        private int _wallCounterDamageBonus = 30;
        private int _wallKnockbackChance = 40;
        private float _chargeExhaustionMoraleShock = 1.0f;
        private bool _enableAntiWrapWidthBrace = true;
        private bool _enableOrganicWaveFrontline = true;
        private bool _enableDisadvantageAntiBait = true;
        private bool _enableTacticalWithdrawal = true;

        // 6. Skirmish & Archer Realism
        private bool _enableSkirmishOrderButton = true;
        private bool _enableAIArcherAutoSkirmish = true;
        private bool _enableInfantryAutoSkirmish = true;
        private float _skirmishArcherInfantryDist = 100.0f;
        private float _skirmishArcherCavalryDist = 150.0f;
        private float _skirmishInfantryDist = 12.0f;
        private bool _keepBowOnHoldFire = true;

        private float _closeCohesionRadius = 3.0f;
        private float _supportRadius = 10.0f;
        private float _maxRegimentDrift = 18.0f;
        private float _waveringMoraleFloor = 25.0f;
        private float _solidWallMoraleBonus = 2.0f;

        private float _frontlineRadius = 12.0f;
        private int _frontlineOutnumberRatio = 4;
        private int _frontlineMinEnemies = 12;
        private int _globalRoutMaxAllies = 15;
        private int _globalRoutRatio = 4;

        private float _widthMatchDepthFactor = 0.40f;
        private float _minCombatSpacing = 2.5f;
        private float _shieldWallInfantryTriggerDist = 50.0f;
        private float _shieldWallRangedTriggerDist = 140.0f;

        [SettingPropertyBool("Enable Mod", HintText = "Master switch to enable or disable Solid Wall & Morale Realism.", Order = 0, RequireRestart = false)]
        [SettingPropertyGroup("1. General", GroupOrder = 0)]
        public bool EnableMod
        {
            get { return _enableMod; }
            set { if (_enableMod != value) { _enableMod = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Strict 1-Regiment Discipline (Anti-Bait)", HintText = "Prevents non-charging infantry from breaking formation to chase bait or stragglers.", Order = 1, RequireRestart = false)]
        [SettingPropertyGroup("1. General", GroupOrder = 0)]
        public bool EnableRegroupPullBack
        {
            get { return _enableRegroupPullBack; }
            set { if (_enableRegroupPullBack != value) { _enableRegroupPullBack = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Enable Width Matching", HintText = "AI infantry formations match opposing infantry line width (ON by default).", Order = 2, RequireRestart = false)]
        [SettingPropertyGroup("1. General", GroupOrder = 0)]
        public bool EnableWidthMatching
        {
            get { return _enableWidthMatching; }
            set { if (_enableWidthMatching != value) { _enableWidthMatching = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("AI Infantry Auto-ShieldWall", HintText = "AI infantry automatically raises Shield Wall when taking missile fire or closing into combat distance.", Order = 3, RequireRestart = false)]
        [SettingPropertyGroup("1. General", GroupOrder = 0)]
        public bool EnableAIAutoShieldWall
        {
            get { return _enableAIAutoShieldWall; }
            set { if (_enableAIAutoShieldWall != value) { _enableAIAutoShieldWall = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Enable Overwhelm Rout", HintText = "Forces heavily outnumbered infantry to join healthy allied regiments or rout realistically.", Order = 4, RequireRestart = false)]
        [SettingPropertyGroup("1. General", GroupOrder = 0)]
        public bool EnableOverwhelmRout
        {
            get { return _enableOverwhelmRout; }
            set { if (_enableOverwhelmRout != value) { _enableOverwhelmRout = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Keep Split Regiments on Delegate (F6)", HintText = "Prevents AI Delegate Command from merging your manually split formations back into one.", Order = 5, RequireRestart = false)]
        [SettingPropertyGroup("1. General", GroupOrder = 0)]
        public bool KeepSplitRegimentsOnDelegate
        {
            get { return _keepSplitRegimentsOnDelegate; }
            set { if (_keepSplitRegimentsOnDelegate != value) { _keepSplitRegimentsOnDelegate = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Enable Combat / Spear Spacing", HintText = "Keeps realistic weapon-reach spacing between frontlines (spears hold spear reach; swords close into sword reach).", Order = 6, RequireRestart = false)]
        [SettingPropertyGroup("1. General", GroupOrder = 0)]
        public bool EnableCombatSpacing
        {
            get { return _enableCombatSpacing; }
            set { if (_enableCombatSpacing != value) { _enableCombatSpacing = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Show Morale Bar HUD", HintText = "Displays a live Infantry Morale bar window during battle.", Order = 7, RequireRestart = false)]
        [SettingPropertyGroup("1. General", GroupOrder = 0)]
        public bool ShowMoraleBar
        {
            get { return _showMoraleBar; }
            set { if (_showMoraleBar != value) { _showMoraleBar = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("ShieldWall Stay Still in Rank", HintText = "In Shield Wall, soldiers hold their ground and fight from their rank instead of stepping forward and running back.", Order = 8, RequireRestart = false)]
        [SettingPropertyGroup("1. General", GroupOrder = 0)]
        public bool ShieldWallStayStill
        {
            get { return _shieldWallStayStill; }
            set { if (_shieldWallStayStill != value) { _shieldWallStayStill = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("AI Infantry: Advance Instead of Charge", HintText = "Prevents AI commanders from picking chaotic Charge/TacticalCharge for infantry, keeping them advancing in disciplined formation.", Order = 9, RequireRestart = false)]
        [SettingPropertyGroup("1. General", GroupOrder = 0)]
        public bool AIInfantryAdvanceInsteadOfCharge
        {
            get { return _aiInfantryAdvanceInsteadOfCharge; }
            set { if (_aiInfantryAdvanceInsteadOfCharge != value) { _aiInfantryAdvanceInsteadOfCharge = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("AI: Deplete Projectiles Before Advancing", HintText = "AI infantry holds in Line to throw javelins in effective range until depleted or inactive, then raises Shield Wall and advances.", Order = 10, RequireRestart = false)]
        [SettingPropertyGroup("1. General", GroupOrder = 0)]
        public bool AIDepleteProjectilesFirst
        {
            get { return _aiDepleteProjectilesFirst; }
            set { if (_aiDepleteProjectilesFirst != value) { _aiDepleteProjectilesFirst = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("AI Infantry Smart Spear/Sword Switch", HintText = "Switches dynamically between long spears, medium spears, and short sidearms by enemy distance without interrupting animations.", Order = 11, RequireRestart = false)]
        [SettingPropertyGroup("1. General", GroupOrder = 0)]
        public bool PreferLongestMeleeWeapon
        {
            get { return _preferLongestMeleeWeapon; }
            set { if (_preferLongestMeleeWeapon != value) { _preferLongestMeleeWeapon = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Aggressive ShieldWall & Rank 2-3 Spears", HintText = "Raises Shield Wall melee attack intensity (fixes passive turtling) and lets Rank 2/3 long spears thrust over shoulders while holding rank.", Order = 12, RequireRestart = false)]
        [SettingPropertyGroup("1. General", GroupOrder = 0)]
        public bool AggressiveShieldWallCombat
        {
            get { return _aggressiveShieldWallCombat; }
            set { if (_aggressiveShieldWallCombat != value) { _aggressiveShieldWallCombat = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Battle Warcries & Combat Shouts", HintText = "Plays built-in Bannerlord warcries and combat shouts when infantry walls advance into clash and fight face-to-face.", Order = 13, RequireRestart = false)]
        [SettingPropertyGroup("1. General", GroupOrder = 0)]
        public bool EnableBattleWarcries
        {
            get { return _enableBattleWarcries; }
            set { if (_enableBattleWarcries != value) { _enableBattleWarcries = value; OnPropertyChanged(); } }
        }

        [JsonIgnore]
        [SettingPropertyButton("Reset All Settings to Default", Content = "Reset Defaults", Order = 14, RequireRestart = false, HintText = "Resets every slider and toggle back to the latest recommended default values.")]
        [SettingPropertyGroup("1. General", GroupOrder = 0)]
        public Action ResetToDefaults
        {
            get { return PerformResetToDefaults; }
            set { }
        }

        private void PerformResetToDefaults()
        {
            EnableMod = true;
            EnableRegroupPullBack = true;
            EnableWidthMatching = true;
            EnableAIAutoShieldWall = true;
            EnableOverwhelmRout = true;
            KeepSplitRegimentsOnDelegate = true;
            EnableCombatSpacing = true;
            ShowMoraleBar = false;
            ShieldWallStayStill = true;
            AIInfantryAdvanceInsteadOfCharge = true;
            AIDepleteProjectilesFirst = true;
            PreferLongestMeleeWeapon = true;
            AggressiveShieldWallCombat = true;
            EnableBattleWarcries = true;

            CloseCohesionRadius = 3.0f;
            SupportRadius = 10.0f;
            MaxRegimentDrift = 18.0f;
            WaveringMoraleFloor = 25.0f;
            SolidWallMoraleBonus = 2.0f;

            FrontlineRadius = 12.0f;
            FrontlineOutnumberRatio = 4;
            FrontlineMinEnemies = 12;
            GlobalRoutMaxAllies = 15;
            GlobalRoutRatio = 4;

            WidthMatchDepthFactor = 0.40f;
            MinCombatSpacing = 2.5f;
            ShieldWallInfantryTriggerDist = 50.0f;
            ShieldWallRangedTriggerDist = 140.0f;

            EnableAntiChargeWall = true;
            WallFrontalDamageReduction = 30;
            WallCounterDamageBonus = 30;
            WallKnockbackChance = 40;
            ChargeExhaustionMoraleShock = 1.0f;
            EnableAntiWrapWidthBrace = true;
            EnableOrganicWaveFrontline = true;
            EnableDisadvantageAntiBait = true;
            EnableTacticalWithdrawal = true;

            EnableSkirmishOrderButton = true;
            EnableAIArcherAutoSkirmish = true;
            EnableInfantryAutoSkirmish = true;
            SkirmishArcherInfantryDist = 100.0f;
            SkirmishArcherCavalryDist = 150.0f;
            SkirmishInfantryDist = 12.0f;
            KeepBowOnHoldFire = true;
        }

        [SettingPropertyFloatingInteger("Close Cohesion Radius (m)", 1.5f, 6.0f, "0.0 'm'", HintText = "Shoulder-to-shoulder distance to nearest ally.", Order = 0, RequireRestart = false)]
        [SettingPropertyGroup("2. Cohesion & Regiment", GroupOrder = 1)]
        public float CloseCohesionRadius
        {
            get { return _closeCohesionRadius; }
            set { if (_closeCohesionRadius != value) { _closeCohesionRadius = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("Support Radius (m)", 5.0f, 20.0f, "0.0 'm'", HintText = "Radius to count nearby allies for Solid Wall morale bonus (5+ allies).", Order = 1, RequireRestart = false)]
        [SettingPropertyGroup("2. Cohesion & Regiment", GroupOrder = 1)]
        public float SupportRadius
        {
            get { return _supportRadius; }
            set { if (_supportRadius != value) { _supportRadius = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("Max Regiment Drift (m)", 8.0f, 35.0f, "0.0 'm'", HintText = "Base max distance from the main regiment cluster before a soldier is treated as separated.", Order = 2, RequireRestart = false)]
        [SettingPropertyGroup("2. Cohesion & Regiment", GroupOrder = 1)]
        public float MaxRegimentDrift
        {
            get { return _maxRegimentDrift; }
            set { if (_maxRegimentDrift != value) { _maxRegimentDrift = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("Wavering Morale Floor", 10.0f, 50.0f, "0.0", HintText = "Morale threshold used when orderly-retreating into a healthy allied regiment.", Order = 3, RequireRestart = false)]
        [SettingPropertyGroup("2. Cohesion & Regiment", GroupOrder = 1)]
        public float WaveringMoraleFloor
        {
            get { return _waveringMoraleFloor; }
            set { if (_waveringMoraleFloor != value) { _waveringMoraleFloor = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("Solid Wall Morale Bonus", 0.0f, 10.0f, "0.0", HintText = "Morale gained per 0.5s when tightly formed in the main regiment.", Order = 4, RequireRestart = false)]
        [SettingPropertyGroup("2. Cohesion & Regiment", GroupOrder = 1)]
        public float SolidWallMoraleBonus
        {
            get { return _solidWallMoraleBonus; }
            set { if (_solidWallMoraleBonus != value) { _solidWallMoraleBonus = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("Frontline Check Radius (m)", 6.0f, 25.0f, "0.0 'm'", HintText = "Local frontline radius to check overwhelming enemy odds (paired with a 25m allied support zone).", Order = 0, RequireRestart = false)]
        [SettingPropertyGroup("3. Overwhelm & Rout", GroupOrder = 2)]
        public float FrontlineRadius
        {
            get { return _frontlineRadius; }
            set { if (_frontlineRadius != value) { _frontlineRadius = value; OnPropertyChanged(); } }
        }

        [SettingPropertyInteger("Frontline Outnumber Ratio", 2, 8, "0'x'", HintText = "Enemy-to-ally ratio in frontline radius to trigger overwhelm shock (e.g. 4x = 4:1).", Order = 1, RequireRestart = false)]
        [SettingPropertyGroup("3. Overwhelm & Rout", GroupOrder = 2)]
        public int FrontlineOutnumberRatio
        {
            get { return _frontlineOutnumberRatio; }
            set { if (_frontlineOutnumberRatio != value) { _frontlineOutnumberRatio = value; OnPropertyChanged(); } }
        }

        [SettingPropertyInteger("Frontline Min Enemies", 5, 30, "0", HintText = "Minimum enemies in frontline radius before overwhelm shock triggers.", Order = 2, RequireRestart = false)]
        [SettingPropertyGroup("3. Overwhelm & Rout", GroupOrder = 2)]
        public int FrontlineMinEnemies
        {
            get { return _frontlineMinEnemies; }
            set { if (_frontlineMinEnemies != value) { _frontlineMinEnemies = value; OnPropertyChanged(); } }
        }

        [SettingPropertyInteger("Global Rout Max Allies", 5, 30, "0", HintText = "Maximum remaining active troops on a side for Global Rout (e.g. 100 vs 5).", Order = 3, RequireRestart = false)]
        [SettingPropertyGroup("3. Overwhelm & Rout", GroupOrder = 2)]
        public int GlobalRoutMaxAllies
        {
            get { return _globalRoutMaxAllies; }
            set { if (_globalRoutMaxAllies != value) { _globalRoutMaxAllies = value; OnPropertyChanged(); } }
        }

        [SettingPropertyInteger("Global Rout Ratio", 2, 8, "0'x'", HintText = "Global enemy-to-ally ratio to trigger full side rout.", Order = 4, RequireRestart = false)]
        [SettingPropertyGroup("3. Overwhelm & Rout", GroupOrder = 2)]
        public int GlobalRoutRatio
        {
            get { return _globalRoutRatio; }
            set { if (_globalRoutRatio != value) { _globalRoutRatio = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("Width Match Max Factor", 0.25f, 0.85f, "0.00", HintText = "Max fraction of MaximumWidth AI infantry can stretch to when Width Matching is enabled.", Order = 0, RequireRestart = false)]
        [SettingPropertyGroup("4. Spacing & Formations", GroupOrder = 3)]
        public float WidthMatchDepthFactor
        {
            get { return _widthMatchDepthFactor; }
            set { if (_widthMatchDepthFactor != value) { _widthMatchDepthFactor = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("Max Spear Spacing Cap (m)", 1.0f, 5.0f, "0.0 'm'", HintText = "Upper cap on spear combat gap (automatically clamped to weapon reach so soldiers always strike).", Order = 1, RequireRestart = false)]
        [SettingPropertyGroup("4. Spacing & Formations", GroupOrder = 3)]
        public float MinCombatSpacing
        {
            get { return _minCombatSpacing; }
            set { if (_minCombatSpacing != value) { _minCombatSpacing = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("ShieldWall Trigger: Infantry Dist (m)", 20.0f, 120.0f, "0 'm'", HintText = "AI infantry switches to Shield Wall when enemy infantry is within this distance.", Order = 2, RequireRestart = false)]
        [SettingPropertyGroup("4. Spacing & Formations", GroupOrder = 3)]
        public float ShieldWallInfantryTriggerDist
        {
            get { return _shieldWallInfantryTriggerDist; }
            set { if (_shieldWallInfantryTriggerDist != value) { _shieldWallInfantryTriggerDist = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("ShieldWall Trigger: Archer Range (m)", 60.0f, 220.0f, "0 'm'", HintText = "AI infantry also raises Shield Wall when taking missile hits or when enemy archers are within this range.", Order = 3, RequireRestart = false)]
        [SettingPropertyGroup("4. Spacing & Formations", GroupOrder = 3)]
        public float ShieldWallRangedTriggerDist
        {
            get { return _shieldWallRangedTriggerDist; }
            set { if (_shieldWallRangedTriggerDist != value) { _shieldWallRangedTriggerDist = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Enable Anti-Charge Wall Superiority", HintText = "Punishes reckless frontal Charge (F1+F3) slamming into a disciplined infantry wall with frontal brace mitigation, counter-strike bonus, knockback, and charge exhaustion morale shock. Flanking sides/rear bypasses the frontal brace!", Order = 0, RequireRestart = false)]
        [SettingPropertyGroup("5. Anti-Charge Wall Realism", GroupOrder = 4)]
        public bool EnableAntiChargeWall
        {
            get { return _enableAntiChargeWall; }
            set { if (_enableAntiChargeWall != value) { _enableAntiChargeWall = value; OnPropertyChanged(); } }
        }

        [SettingPropertyInteger("Wall Frontal Brace Mitigation (%)", 0, 50, "0'%'", HintText = "Base melee damage reduced when a reckless Charger hits a braced wall frontally (+5% extra in Shield Wall). Scales down to 0% if the wall is outnumbered 2:1!", Order = 1, RequireRestart = false)]
        [SettingPropertyGroup("5. Anti-Charge Wall Realism", GroupOrder = 4)]
        public int WallFrontalDamageReduction
        {
            get { return _wallFrontalDamageReduction; }
            set { if (_wallFrontalDamageReduction != value) { _wallFrontalDamageReduction = value; OnPropertyChanged(); } }
        }

        [SettingPropertyInteger("Wall Counter-Strike Bonus (%)", 0, 50, "0'%'", HintText = "Base extra melee damage dealt by a braced wall soldier striking a reckless Charger (+8% extra with spears/polearms). Scales down to 0% if outnumbered 2:1!", Order = 2, RequireRestart = false)]
        [SettingPropertyGroup("5. Anti-Charge Wall Realism", GroupOrder = 4)]
        public int WallCounterDamageBonus
        {
            get { return _wallCounterDamageBonus; }
            set { if (_wallCounterDamageBonus != value) { _wallCounterDamageBonus = value; OnPropertyChanged(); } }
        }

        [SettingPropertyInteger("Wall Anti-Charge Knockback (%)", 0, 80, "0'%'", HintText = "Base chance a solid strike from a braced wall knocks back a reckless Charger (+10% with spears/polearms). Scales down when outnumbered!", Order = 3, RequireRestart = false)]
        [SettingPropertyGroup("5. Anti-Charge Wall Realism", GroupOrder = 4)]
        public int WallKnockbackChance
        {
            get { return _wallKnockbackChance; }
            set { if (_wallKnockbackChance != value) { _wallKnockbackChance = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("Charge Exhaustion Morale Drain", 0.0f, 4.0f, "0.0", HintText = "Gentle morale wear per 0.5s on reckless Chargers grinding against a braced wall (capped at Wavering floor so they fight and bleed instead of instant-routing).", Order = 4, RequireRestart = false)]
        [SettingPropertyGroup("5. Anti-Charge Wall Realism", GroupOrder = 4)]
        public float ChargeExhaustionMoraleShock
        {
            get { return _chargeExhaustionMoraleShock; }
            set { if (_chargeExhaustionMoraleShock != value) { _chargeExhaustionMoraleShock = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("AI Wall Anti-Wrap Width Brace", HintText = "When an enemy infantry mob charges within 45m, AI Shield Walls smoothly widen (keeping >= 2 ranks deep) to block wrap-around flanking.", Order = 5, RequireRestart = false)]
        [SettingPropertyGroup("5. Anti-Charge Wall Realism", GroupOrder = 4)]
        public bool EnableAntiWrapWidthBrace
        {
            get { return _enableAntiWrapWidthBrace; }
            set { if (_enableAntiWrapWidthBrace != value) { _enableAntiWrapWidthBrace = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Organic Waving Frontline in Clash", HintText = "Once walls engage in melee, lets the frontline organically bend, wave, and curve around pockets/flanks (within a tight leash) instead of forcing a rigid straight ruler that crosses into an X.", Order = 6, RequireRestart = false)]
        [SettingPropertyGroup("5. Anti-Charge Wall Realism", GroupOrder = 4)]
        public bool EnableOrganicWaveFrontline
        {
            get { return _enableOrganicWaveFrontline; }
            set { if (_enableOrganicWaveFrontline != value) { _enableOrganicWaveFrontline = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Outnumbered AI: Refuse FallBack Bait", HintText = "When AI infantry is at a clear power disadvantage (fewer/weaker troops), it refuses to blindly chase a superior enemy who uses FallBack to bait them — holding ground in Shield Wall instead (unless forced by missile fire). When AI has the advantage, it presses live with zero hesitation!", Order = 7, RequireRestart = false)]
        [SettingPropertyGroup("5. Anti-Charge Wall Realism", GroupOrder = 4)]
        public bool EnableDisadvantageAntiBait
        {
            get { return _enableDisadvantageAntiBait; }
            set { if (_enableDisadvantageAntiBait != value) { _enableDisadvantageAntiBait = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("AI Orderly Tactical Withdrawal", HintText = "AI infantry pulls back ~16-20m in Shield Wall to safer/higher ground or nearby allies if flanked or losing the kill-trade badly (e.g. 15 losses vs 5 kills). Strictly capped (28s cooldown, max 2x) so they never kite to the map edge.", Order = 8, RequireRestart = false)]
        [SettingPropertyGroup("5. Anti-Charge Wall Realism", GroupOrder = 4)]
        public bool EnableTacticalWithdrawal
        {
            get { return _enableTacticalWithdrawal; }
            set { if (_enableTacticalWithdrawal != value) { _enableTacticalWithdrawal = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Enable Skirmish Toggle Button (Order Menu)", HintText = "Adds an ON/OFF Skirmish button right next to Fire at Will in the battle order menu for shoot-and-scoot kiting.", Order = 0, RequireRestart = false)]
        [SettingPropertyGroup("6. Skirmish & Archer Realism", GroupOrder = 5)]
        public bool EnableSkirmishOrderButton
        {
            get { return _enableSkirmishOrderButton; }
            set { if (_enableSkirmishOrderButton != value) { _enableSkirmishOrderButton = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("AI Archers: Auto-Skirmish Kiting", HintText = "AI archer/crossbow formations automatically keep safe distance (default 100m vs infantry, 150m vs cavalry) while they still have ammo.", Order = 1, RequireRestart = false)]
        [SettingPropertyGroup("6. Skirmish & Archer Realism", GroupOrder = 5)]
        public bool EnableAIArcherAutoSkirmish
        {
            get { return _enableAIArcherAutoSkirmish; }
            set { if (_enableAIArcherAutoSkirmish != value) { _enableAIArcherAutoSkirmish = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Infantry: Auto-Skirmish Until Out of Projectiles", HintText = "Infantry formations carrying thrown weapons (javelins/axes/etc.) start with Skirmish ON so they deplete their projectiles before advancing into melee, and automatically turn Skirmish OFF when empty.", Order = 2, RequireRestart = false)]
        [SettingPropertyGroup("6. Skirmish & Archer Realism", GroupOrder = 5)]
        public bool EnableInfantryAutoSkirmish
        {
            get { return _enableInfantryAutoSkirmish; }
            set { if (_enableInfantryAutoSkirmish != value) { _enableInfantryAutoSkirmish = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("Skirmish Distance: Archers vs Infantry", 35.0f, 160.0f, "0 'm'", HintText = "Distance at which skirmishing archer/crossbow formations shoot-and-scoot away from approaching infantry.", Order = 3, RequireRestart = false)]
        [SettingPropertyGroup("6. Skirmish & Archer Realism", GroupOrder = 5)]
        public float SkirmishArcherInfantryDist
        {
            get { return _skirmishArcherInfantryDist; }
            set { if (_skirmishArcherInfantryDist != value) { _skirmishArcherInfantryDist = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("Skirmish Distance: Archers vs Cavalry", 50.0f, 220.0f, "0 'm'", HintText = "Distance at which skirmishing archer/crossbow formations shoot-and-scoot away from approaching cavalry/horse archers.", Order = 4, RequireRestart = false)]
        [SettingPropertyGroup("6. Skirmish & Archer Realism", GroupOrder = 5)]
        public float SkirmishArcherCavalryDist
        {
            get { return _skirmishArcherCavalryDist; }
            set { if (_skirmishArcherCavalryDist != value) { _skirmishArcherCavalryDist = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("Skirmish Distance: Infantry Skirmishers", 6.0f, 40.0f, "0 'm'", HintText = "Closer safe distance for infantry skirmishers (javelin/thrown) when Skirmish is ON (cavalry triggers at 1.6x this distance, ~19m).", Order = 5, RequireRestart = false)]
        [SettingPropertyGroup("6. Skirmish & Archer Realism", GroupOrder = 5)]
        public float SkirmishInfantryDist
        {
            get { return _skirmishInfantryDist; }
            set { if (_skirmishInfantryDist != value) { _skirmishInfantryDist = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Hold Fire: Keep Bows Drawn (No Melee Swap)", HintText = "When Fire at Will is OFF, archers and crossbowmen keep holding their bow/crossbow ready (unless an enemy closes within 6.5m) instead of swapping to melee weapons.", Order = 6, RequireRestart = false)]
        [SettingPropertyGroup("6. Skirmish & Archer Realism", GroupOrder = 5)]
        public bool KeepBowOnHoldFire
        {
            get { return _keepBowOnHoldFire; }
            set { if (_keepBowOnHoldFire != value) { _keepBowOnHoldFire = value; OnPropertyChanged(); } }
        }
    }
}
