using System;
using Newtonsoft.Json;
using MCM.Abstractions.Attributes;
using MCM.Abstractions.Attributes.v2;
using MCM.Abstractions.Base.Global;
using MCM.Common;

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
        private bool _aiInfantryAdvanceInsteadOfCharge = true;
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
        private Dropdown<string> _archerSkirmishDistanceMode = new Dropdown<string>(new string[]
        {
            "Close (35m Inf / 60m Cav)",
            "Medium (65m Inf / 100m Cav)",
            "Far (100m Inf / 150m Cav)"
        }, 0);

        private float _closeCohesionRadius = 3.0f;
        private float _supportRadius = 10.0f;
        private float _maxRegimentDrift = 18.0f;
        private float _waveringMoraleFloor = 25.0f;
        private float _solidWallMoraleBonus = 2.0f;

        private float _frontlineRadius = 12.0f;
        private int _frontlineOutnumberRatio = 2;
        private int _frontlineMinEnemies = 12;
        private int _globalRoutMaxAllies = 15;
        private int _globalRoutRatio = 3;

        private float _widthMatchDepthFactor = 1.0f;
        private float _shieldWallInfantryTriggerDist = 50.0f;
        private float _shieldWallRangedTriggerDist = 140.0f;

        [SettingPropertyBool("Enable Mod", HintText = "Master switch for this mod's custom AI and battle systems. Turn it off to disable the mod's behavior updates; it does not uninstall the module.", Order = 0, RequireRestart = false)]
        [SettingPropertyGroup("1. General", GroupOrder = 0)]
        public bool EnableMod
        {
            get { return _enableMod; }
            set { if (_enableMod != value) { _enableMod = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Infantry Regiment Cohesion", HintText = "ON: custom infantry AI drops distant target locks and returns stragglers to their formation. OFF: disables that leash/regroup logic; morale and other infantry options remain controlled separately.", Order = 0, RequireRestart = false)]
        [SettingPropertyGroup("2. Infantry AI", GroupOrder = 1)]
        public bool EnableRegroupPullBack
        {
            get { return _enableRegroupPullBack; }
            set { if (_enableRegroupPullBack != value) { _enableRegroupPullBack = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Match Enemy Infantry Width", HintText = "ON: AI line width tracks the largest opposing infantry line, capped to keep at least two ranks. If local melee power is equal or higher, it spreads to the widest two-rank width. OFF: leaves width to native AI.", Order = 1, RequireRestart = false)]
        [SettingPropertyGroup("2. Infantry AI", GroupOrder = 1)]
        public bool EnableWidthMatching
        {
            get { return _enableWidthMatching; }
            set { if (_enableWidthMatching != value) { _enableWidthMatching = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("AI Shield Wall on Threat", HintText = "ON: AI infantry prepares Shield Wall when enemy infantry reaches its configured range or ranged fire/nearby archers threaten it. OFF: disables this automatic stance change.", Order = 2, RequireRestart = false)]
        [SettingPropertyGroup("2. Infantry AI", GroupOrder = 1)]
        public bool EnableAIAutoShieldWall
        {
            get { return _enableAIAutoShieldWall; }
            set { if (_enableAIAutoShieldWall != value) { _enableAIAutoShieldWall = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Overwhelm Routing", HintText = "ON: enables local frontline morale shock/regrouping and the separate whole-side global-rout check. OFF: disables these outnumbering effects, but not cohesion morale bonuses.", Order = 0, RequireRestart = false)]
        [SettingPropertyGroup("4. Overwhelm & Rout", GroupOrder = 3)]
        public bool EnableOverwhelmRout
        {
            get { return _enableOverwhelmRout; }
            set { if (_enableOverwhelmRout != value) { _enableOverwhelmRout = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Keep Split Formations on F6", HintText = "During F6 Delegate Command, keeps player-created formations separate instead of letting team AI merge or reassign them. It does not create splits automatically.", Order = 3, RequireRestart = false)]
        [SettingPropertyGroup("2. Infantry AI", GroupOrder = 1)]
        public bool KeepSplitRegimentsOnDelegate
        {
            get { return _keepSplitRegimentsOnDelegate; }
            set { if (_keepSplitRegimentsOnDelegate != value) { _keepSplitRegimentsOnDelegate = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Weapon-Reach Spacing", HintText = "ON: infantry formations advance to calculated melee reach. If no melee hit lands after reaching it, they press closer to about 0.35 m after a short delay. Retreat, skirmish, archer-screen, and anti-bait behavior still take priority. Applies to AI and player-directed infantry. OFF: disables this custom spacing.", Order = 4, RequireRestart = false)]
        [SettingPropertyGroup("2. Infantry AI", GroupOrder = 1)]
        public bool EnableCombatSpacing
        {
            get { return _enableCombatSpacing; }
            set { if (_enableCombatSpacing != value) { _enableCombatSpacing = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Show Morale Bar", HintText = "Displays allied/enemy infantry average morale and wavering counts during battle. With Anti-Charge Wall enabled, it also shows braced walls and chargers stalled against them. Visual only.", Order = 0, RequireRestart = false)]
        [SettingPropertyGroup("8. HUD & Audio", GroupOrder = 7)]
        public bool ShowMoraleBar
        {
            get { return _showMoraleBar; }
            set { if (_showMoraleBar != value) { _showMoraleBar = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("AI Infantry: Advance Instead of Charge", HintText = "Custom AI infantry approaches with movement orders while maintaining facing and ranks instead of charging as a group. This does not change player-issued orders.", Order = 5, RequireRestart = false)]
        [SettingPropertyGroup("2. Infantry AI", GroupOrder = 1)]
        public bool AIInfantryAdvanceInsteadOfCharge
        {
            get { return _aiInfantryAdvanceInsteadOfCharge; }
            set { if (_aiInfantryAdvanceInsteadOfCharge != value) { _aiInfantryAdvanceInsteadOfCharge = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Use Longest Weapon Reach", HintText = "ON: calculate formation spacing from each sampled front-rank soldier's longest equipped melee weapon, even if Bannerlord currently has another weapon drawn. The chosen reach lets at least 80% of the sampled front line attack from that distance. OFF: use the currently wielded melee weapon, or the longest carried melee weapon if none is drawn. Bannerlord still chooses and switches weapons.", Order = 6, RequireRestart = false)]
        [SettingPropertyGroup("2. Infantry AI", GroupOrder = 1)]
        public bool PreferLongestMeleeWeapon
        {
            get { return _preferLongestMeleeWeapon; }
            set { if (_preferLongestMeleeWeapon != value) { _preferLongestMeleeWeapon = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Active Shield Wall Combat", HintText = "Lets shield-wall infantry engage enemies at weapon reach and adjusts rank aggression so rear-rank spears can thrust. Shield use is relaxed only when a nearby melee/thrown attack is possible.", Order = 7, RequireRestart = false)]
        [SettingPropertyGroup("2. Infantry AI", GroupOrder = 1)]
        public bool AggressiveShieldWallCombat
        {
            get { return _aggressiveShieldWallCombat; }
            set { if (_aggressiveShieldWallCombat != value) { _aggressiveShieldWallCombat = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Battle Warcries", HintText = "Enables staggered infantry shouts: an opening roar as enemy lines close to about 20 m, then repeated battle cries when they fight within about 11 m. Each soldier has a cooldown; this is audio only.", Order = 1, RequireRestart = false)]
        [SettingPropertyGroup("8. HUD & Audio", GroupOrder = 7)]
        public bool EnableBattleWarcries
        {
            get { return _enableBattleWarcries; }
            set { if (_enableBattleWarcries != value) { _enableBattleWarcries = value; OnPropertyChanged(); } }
        }

        [JsonIgnore]
        [SettingPropertyButton("Reset All Settings", Content = "Reset Defaults", Order = 1, RequireRestart = false, HintText = "Restores every setting on this page to its recommended default value, including toggles, sliders, and dropdowns. Does not change battle state.")]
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
            AIInfantryAdvanceInsteadOfCharge = true;
            PreferLongestMeleeWeapon = true;
            AggressiveShieldWallCombat = true;
            EnableBattleWarcries = true;

            CloseCohesionRadius = 3.0f;
            SupportRadius = 10.0f;
            MaxRegimentDrift = 18.0f;
            WaveringMoraleFloor = 25.0f;
            SolidWallMoraleBonus = 2.0f;

            FrontlineRadius = 12.0f;
            FrontlineOutnumberRatio = 2;
            FrontlineMinEnemies = 12;
            GlobalRoutMaxAllies = 15;
            GlobalRoutRatio = 3;

            WidthMatchDepthFactor = 0.40f;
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
            if (_archerSkirmishDistanceMode != null)
            {
                _archerSkirmishDistanceMode.SelectedIndex = 0;
                OnPropertyChanged("ArcherSkirmishDistanceMode");
            }
        }

        [SettingPropertyFloatingInteger("Close Ally Distance (m)", 1.5f, 6.0f, "0.0 'm'", HintText = "Distance for counting close same-formation neighbors used by shoulder support and wall discipline. Lower values require tighter ranks; higher values count allies standing farther apart.", Order = 0, RequireRestart = false)]
        [SettingPropertyGroup("3. Cohesion & Morale", GroupOrder = 2)]
        public float CloseCohesionRadius
        {
            get { return _closeCohesionRadius; }
            set { if (_closeCohesionRadius != value) { _closeCohesionRadius = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("Ally Support Radius (m)", 5.0f, 20.0f, "0.0 'm'", HintText = "Range for counting nearby friendly infantry toward cohesion, wall support, and morale checks. Higher values let more distant allies contribute.", Order = 1, RequireRestart = false)]
        [SettingPropertyGroup("3. Cohesion & Morale", GroupOrder = 2)]
        public float SupportRadius
        {
            get { return _supportRadius; }
            set { if (_supportRadius != value) { _supportRadius = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("Maximum Regiment Drift (m)", 8.0f, 35.0f, "0.0 'm'", HintText = "Base distance a soldier may drift from the formation's main cluster before being treated as separated. Higher values allow more chasing; wide formations receive some extra allowance.", Order = 2, RequireRestart = false)]
        [SettingPropertyGroup("3. Cohesion & Morale", GroupOrder = 2)]
        public float MaxRegimentDrift
        {
            get { return _maxRegimentDrift; }
            set { if (_maxRegimentDrift != value) { _maxRegimentDrift = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("Morale Floor", 10.0f, 50.0f, "0.0", HintText = "Lower limit for morale lost to local overwhelm or a charger stalled at a braced wall. Higher values soften these specific morale penalties; other game morale effects still apply.", Order = 3, RequireRestart = false)]
        [SettingPropertyGroup("3. Cohesion & Morale", GroupOrder = 2)]
        public float WaveringMoraleFloor
        {
            get { return _waveringMoraleFloor; }
            set { if (_waveringMoraleFloor != value) { _waveringMoraleFloor = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("Cohesion Morale Gain", 0.0f, 10.0f, "0.0", HintText = "Morale added at each cohesion update when infantry is supported, not charging, and near its regiment. Set to 0 to disable this gain; the bonus stops at the morale cap.", Order = 4, RequireRestart = false)]
        [SettingPropertyGroup("3. Cohesion & Morale", GroupOrder = 2)]
        public float SolidWallMoraleBonus
        {
            get { return _solidWallMoraleBonus; }
            set { if (_solidWallMoraleBonus != value) { _solidWallMoraleBonus = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("Frontline Check Radius (m)", 6.0f, 25.0f, "0.0 'm'", HintText = "Enemies inside this radius are counted for each soldier's local-overwhelm check. The supporting-ally zone is automatically the larger of 2x this radius or 25 m.", Order = 0, RequireRestart = false)]
        [SettingPropertyGroup("4. Overwhelm & Rout", GroupOrder = 3)]
        public float FrontlineRadius
        {
            get { return _frontlineRadius; }
            set { if (_frontlineRadius != value) { _frontlineRadius = value; OnPropertyChanged(); } }
        }

        [SettingPropertyInteger("Frontline Outnumber Ratio", 2, 8, "0'x'", HintText = "Local overwhelm requires enemies inside the check radius to be at least this multiple of BOTH close allies and all allies in the wider support zone. Minimum Frontline Enemies must also be met; success drains morale and may force regrouping.", Order = 1, RequireRestart = false)]
        [SettingPropertyGroup("4. Overwhelm & Rout", GroupOrder = 3)]
        public int FrontlineOutnumberRatio
        {
            get { return _frontlineOutnumberRatio; }
            set { if (_frontlineOutnumberRatio != value) { _frontlineOutnumberRatio = value; OnPropertyChanged(); } }
        }

        [SettingPropertyInteger("Minimum Frontline Enemies", 5, 30, "0", HintText = "Minimum enemy soldiers inside Frontline Check Radius before the outnumber ratio is evaluated. If both checks pass, the soldier loses morale and tries to regroup; with no healthy formation, morale can fall to panic/retreat.", Order = 2, RequireRestart = false)]
        [SettingPropertyGroup("4. Overwhelm & Rout", GroupOrder = 3)]
        public int FrontlineMinEnemies
        {
            get { return _frontlineMinEnemies; }
            set { if (_frontlineMinEnemies != value) { _frontlineMinEnemies = value; OnPropertyChanged(); } }
        }

        [SettingPropertyInteger("Global Rout: Max Remaining Troops", 5, 30, "0", HintText = "Global rout is considered only when one side has this many or fewer active, non-retreating troops left. The opposing side must also meet the ratio setting and have at least 20 active troops.", Order = 3, RequireRestart = false)]
        [SettingPropertyGroup("4. Overwhelm & Rout", GroupOrder = 3)]
        public int GlobalRoutMaxAllies
        {
            get { return _globalRoutMaxAllies; }
            set { if (_globalRoutMaxAllies != value) { _globalRoutMaxAllies = value; OnPropertyChanged(); } }
        }

        [SettingPropertyInteger("Global Rout: Enemy Ratio", 2, 8, "0'x'", HintText = "Once a side is at or below Max Remaining Troops, the other side must have at least this multiple of its active, non-retreating troops (and at least 20 total). If so, the weaker side is routed.", Order = 4, RequireRestart = false)]
        [SettingPropertyGroup("4. Overwhelm & Rout", GroupOrder = 3)]
        public int GlobalRoutRatio
        {
            get { return _globalRoutRatio; }
            set { if (_globalRoutRatio != value) { _globalRoutRatio = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("Maximum Infantry Line Width", 0.25f, 1.0f, "0.00", HintText = "Maximum fraction of available formation width used for enemy-width matching. The two-rank cap still applies; with local melee advantage, the line spreads to that cap. Used only when Match Enemy Infantry Width is on.", Order = 0, RequireRestart = false)]
        [SettingPropertyGroup("5. Formations & Defense", GroupOrder = 4)]
        public float WidthMatchDepthFactor
        {
            get { return _widthMatchDepthFactor; }
            set { if (_widthMatchDepthFactor != value) { _widthMatchDepthFactor = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("Shield Wall: Infantry Range (m)", 20.0f, 120.0f, "0 'm'", HintText = "Edge distance at which AI infantry prepares Shield Wall as enemy infantry approaches. Higher values make the formation brace earlier/farther away; used only when AI Shield Wall on Threat is on.", Order = 1, RequireRestart = false)]
        [SettingPropertyGroup("5. Formations & Defense", GroupOrder = 4)]
        public float ShieldWallInfantryTriggerDist
        {
            get { return _shieldWallInfantryTriggerDist; }
            set { if (_shieldWallInfantryTriggerDist != value) { _shieldWallInfantryTriggerDist = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("Shield Wall: Archer Range (m)", 60.0f, 220.0f, "0 'm'", HintText = "Range for treating nearby enemy archers as a threat and preparing Shield Wall; incoming/recent ranged attacks can also trigger it. Higher values brace earlier; used only when AI Shield Wall on Threat is on.", Order = 2, RequireRestart = false)]
        [SettingPropertyGroup("5. Formations & Defense", GroupOrder = 4)]
        public float ShieldWallRangedTriggerDist
        {
            get { return _shieldWallRangedTriggerDist; }
            set { if (_shieldWallRangedTriggerDist != value) { _shieldWallRangedTriggerDist = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Enable Anti-Charge Wall", HintText = "Enables wall bracing against frontal cavalry charges: identifies disciplined walls, reduces charge impact, and applies counter-damage, knockback, and stalled-charger morale settings below. Those sliders have no effect when this is off.", Order = 0, RequireRestart = false)]
        [SettingPropertyGroup("6. Frontline Tactics", GroupOrder = 5)]
        public bool EnableAntiChargeWall
        {
            get { return _enableAntiChargeWall; }
            set { if (_enableAntiChargeWall != value) { _enableAntiChargeWall = value; OnPropertyChanged(); } }
        }

        [SettingPropertyInteger("Frontal Charge Damage Reduction (%)", 0, 50, "0'%'", HintText = "Percent of impact damage prevented when a qualifying charger hits a braced wall from the front. 0 disables this reduction; requires Enable Anti-Charge Wall.", Order = 1, RequireRestart = false)]
        [SettingPropertyGroup("6. Frontline Tactics", GroupOrder = 5)]
        public int WallFrontalDamageReduction
        {
            get { return _wallFrontalDamageReduction; }
            set { if (_wallFrontalDamageReduction != value) { _wallFrontalDamageReduction = value; OnPropertyChanged(); } }
        }

        [SettingPropertyInteger("Wall Counter-Strike Bonus (%)", 0, 50, "0'%'", HintText = "Extra damage dealt by disciplined wall infantry to a qualifying frontal charger. 0 disables the bonus; requires Enable Anti-Charge Wall.", Order = 2, RequireRestart = false)]
        [SettingPropertyGroup("6. Frontline Tactics", GroupOrder = 5)]
        public int WallCounterDamageBonus
        {
            get { return _wallCounterDamageBonus; }
            set { if (_wallCounterDamageBonus != value) { _wallCounterDamageBonus = value; OnPropertyChanged(); } }
        }

        [SettingPropertyInteger("Charge Knockback Chance (%)", 0, 80, "0'%'", HintText = "Chance that a qualifying frontal collision with a braced wall knocks the charger back. 0 disables knockback; requires Enable Anti-Charge Wall.", Order = 3, RequireRestart = false)]
        [SettingPropertyGroup("6. Frontline Tactics", GroupOrder = 5)]
        public int WallKnockbackChance
        {
            get { return _wallKnockbackChance; }
            set { if (_wallKnockbackChance != value) { _wallKnockbackChance = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("Charge Exhaustion Morale Drain", 0.0f, 4.0f, "0.0", HintText = "Morale removed from a reckless charger while it is actually stalled against at least three braced wall defenders. 0 disables this penalty; it cannot lower morale below Morale Floor.", Order = 4, RequireRestart = false)]
        [SettingPropertyGroup("6. Frontline Tactics", GroupOrder = 5)]
        public float ChargeExhaustionMoraleShock
        {
            get { return _chargeExhaustionMoraleShock; }
            set { if (_chargeExhaustionMoraleShock != value) { _chargeExhaustionMoraleShock = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Brace Against Infantry Flanks", HintText = "When a large enemy infantry formation charges nearby, lets the AI Shield Wall widen to resist being wrapped around the flanks while keeping at least two ranks. Separate from width matching.", Order = 3, RequireRestart = false)]
        [SettingPropertyGroup("5. Formations & Defense", GroupOrder = 4)]
        public bool EnableAntiWrapWidthBrace
        {
            get { return _enableAntiWrapWidthBrace; }
            set { if (_enableAntiWrapWidthBrace != value) { _enableAntiWrapWidthBrace = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Organic Frontline Movement", HintText = "During an active melee clash, lets the frontline follow local contact and gaps instead of rigidly rotating the whole rectangular formation. This helps the line curve around the fight.", Order = 4, RequireRestart = false)]
        [SettingPropertyGroup("5. Formations & Defense", GroupOrder = 4)]
        public bool EnableOrganicWaveFrontline
        {
            get { return _enableOrganicWaveFrontline; }
            set { if (_enableOrganicWaveFrontline != value) { _enableOrganicWaveFrontline = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Outnumbered AI Holds Against Bait", HintText = "When AI infantry has less than 80% of the enemy formation's local power, it holds its wall rather than chasing a retreating enemy. Recent missile fire can override the hold; disabling this allows normal pursuit.", Order = 5, RequireRestart = false)]
        [SettingPropertyGroup("6. Frontline Tactics", GroupOrder = 5)]
        public bool EnableDisadvantageAntiBait
        {
            get { return _enableDisadvantageAntiBait; }
            set { if (_enableDisadvantageAntiBait != value) { _enableDisadvantageAntiBait = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("AI Tactical Withdrawal", HintText = "Allows eligible AI infantry formations (12+ troops) to retreat to a safer position after heavy losses or when flanked while losing trades. Withdrawals are limited per battle and have a cooldown.", Order = 6, RequireRestart = false)]
        [SettingPropertyGroup("6. Frontline Tactics", GroupOrder = 5)]
        public bool EnableTacticalWithdrawal
        {
            get { return _enableTacticalWithdrawal; }
            set { if (_enableTacticalWithdrawal != value) { _enableTacticalWithdrawal = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Show Skirmish Order Button", HintText = "Adds/removes the Skirmish toggle beside Fire at Will in the battle order UI. This controls the button's visibility, not whether AI auto-skirmish is enabled.", Order = 0, RequireRestart = false)]
        [SettingPropertyGroup("7. Archers & Skirmish", GroupOrder = 6)]
        public bool EnableSkirmishOrderButton
        {
            get { return _enableSkirmishOrderButton; }
            set { if (_enableSkirmishOrderButton != value) { _enableSkirmishOrderButton = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("AI Archer Auto-Skirmish", HintText = "Automatically enables Skirmish for AI archer formations with ammunition and can re-enable it after 8 seconds out of melee, unless manually disabled. Active Skirmish makes archers kite at the selected retreat distances.", Order = 1, RequireRestart = false)]
        [SettingPropertyGroup("7. Archers & Skirmish", GroupOrder = 6)]
        public bool EnableAIArcherAutoSkirmish
        {
            get { return _enableAIArcherAutoSkirmish; }
            set { if (_enableAIArcherAutoSkirmish != value) { _enableAIArcherAutoSkirmish = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Infantry Auto-Skirmish", HintText = "Automatically enables Skirmish for AI infantry with throwing ammunition. They hold position to throw rather than archer-kite, and stop skirmishing when ammunition runs out or melee begins.", Order = 2, RequireRestart = false)]
        [SettingPropertyGroup("7. Archers & Skirmish", GroupOrder = 6)]
        public bool EnableInfantryAutoSkirmish
        {
            get { return _enableInfantryAutoSkirmish; }
            set { if (_enableInfantryAutoSkirmish != value) { _enableInfantryAutoSkirmish = value; OnPropertyChanged(); } }
        }

        [SettingPropertyDropdown("Archer Retreat Distance", HintText = "Sets the safe distance archers try to keep: Close = 35 m from infantry / 60 m from cavalry; Medium = 65/100 m; Far = 100/150 m. Far retreats sooner and uses longer escape moves.", Order = 3, RequireRestart = false)]
        [SettingPropertyGroup("7. Archers & Skirmish", GroupOrder = 6)]
        public Dropdown<string> ArcherSkirmishDistanceMode
        {
            get { return _archerSkirmishDistanceMode; }
            set { if (_archerSkirmishDistanceMode != value && value != null) { _archerSkirmishDistanceMode = value; OnPropertyChanged(); } }
        }

        public float GetArcherInfantrySkirmishDist()
        {
            int idx = _archerSkirmishDistanceMode != null ? _archerSkirmishDistanceMode.SelectedIndex : 0;
            if (idx == 2) return 100.0f;
            if (idx == 1) return 65.0f;
            return 35.0f;
        }

        public float GetArcherCavalrySkirmishDist()
        {
            int idx = _archerSkirmishDistanceMode != null ? _archerSkirmishDistanceMode.SelectedIndex : 0;
            if (idx == 2) return 150.0f;
            if (idx == 1) return 100.0f;
            return 60.0f;
        }

        public float GetArcherPanicEscapeDist()
        {
            int idx = _archerSkirmishDistanceMode != null ? _archerSkirmishDistanceMode.SelectedIndex : 0;
            if (idx == 2) return 26.0f;
            if (idx == 1) return 22.0f;
            return 18.0f;
        }

        public float GetArcherScootEscapeDist()
        {
            int idx = _archerSkirmishDistanceMode != null ? _archerSkirmishDistanceMode.SelectedIndex : 0;
            if (idx == 2) return 22.0f;
            if (idx == 1) return 18.0f;
            return 14.0f;
        }
    }
}
