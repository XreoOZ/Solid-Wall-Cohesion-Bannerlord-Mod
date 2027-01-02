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
        private int _frontlineOutnumberRatio = 4;
        private int _frontlineMinEnemies = 12;
        private int _globalRoutMaxAllies = 15;
        private int _globalRoutRatio = 4;

        private float _widthMatchDepthFactor = 0.40f;
        private float _shieldWallInfantryTriggerDist = 50.0f;
        private float _shieldWallRangedTriggerDist = 140.0f;

        [SettingPropertyBool("Enable Mod", HintText = "Master switch for all mod features.", Order = 0, RequireRestart = false)]
        [SettingPropertyGroup("1. General", GroupOrder = 0)]
        public bool EnableMod
        {
            get { return _enableMod; }
            set { if (_enableMod != value) { _enableMod = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Infantry Regiment Cohesion", HintText = "Keeps infantry with its regiment instead of chasing isolated enemies.", Order = 0, RequireRestart = false)]
        [SettingPropertyGroup("2. Infantry AI", GroupOrder = 1)]
        public bool EnableRegroupPullBack
        {
            get { return _enableRegroupPullBack; }
            set { if (_enableRegroupPullBack != value) { _enableRegroupPullBack = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Match Enemy Infantry Width", HintText = "AI infantry adjusts its line width to the opposing infantry formation.", Order = 1, RequireRestart = false)]
        [SettingPropertyGroup("2. Infantry AI", GroupOrder = 1)]
        public bool EnableWidthMatching
        {
            get { return _enableWidthMatching; }
            set { if (_enableWidthMatching != value) { _enableWidthMatching = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("AI Shield Wall on Threat", HintText = "AI infantry raises Shield Wall under missile threat or near enemy infantry.", Order = 2, RequireRestart = false)]
        [SettingPropertyGroup("2. Infantry AI", GroupOrder = 1)]
        public bool EnableAIAutoShieldWall
        {
            get { return _enableAIAutoShieldWall; }
            set { if (_enableAIAutoShieldWall != value) { _enableAIAutoShieldWall = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Overwhelm Routing", HintText = "Outnumbered frontline infantry may regroup or rout instead of fighting to the last man.", Order = 0, RequireRestart = false)]
        [SettingPropertyGroup("4. Overwhelm & Rout", GroupOrder = 3)]
        public bool EnableOverwhelmRout
        {
            get { return _enableOverwhelmRout; }
            set { if (_enableOverwhelmRout != value) { _enableOverwhelmRout = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Keep Split Formations on F6", HintText = "Prevents Delegate Command from merging manually split player formations.", Order = 3, RequireRestart = false)]
        [SettingPropertyGroup("2. Infantry AI", GroupOrder = 1)]
        public bool KeepSplitRegimentsOnDelegate
        {
            get { return _keepSplitRegimentsOnDelegate; }
            set { if (_keepSplitRegimentsOnDelegate != value) { _keepSplitRegimentsOnDelegate = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Weapon-Reach Spacing", HintText = "Sets infantry engagement distance from their melee weapon reach.", Order = 4, RequireRestart = false)]
        [SettingPropertyGroup("2. Infantry AI", GroupOrder = 1)]
        public bool EnableCombatSpacing
        {
            get { return _enableCombatSpacing; }
            set { if (_enableCombatSpacing != value) { _enableCombatSpacing = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Show Morale Bar", HintText = "Displays the live infantry morale bar during battle.", Order = 0, RequireRestart = false)]
        [SettingPropertyGroup("8. HUD & Audio", GroupOrder = 7)]
        public bool ShowMoraleBar
        {
            get { return _showMoraleBar; }
            set { if (_showMoraleBar != value) { _showMoraleBar = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("AI Infantry: Advance Instead of Charge", HintText = "Keeps AI infantry advancing in formation instead of using Charge orders.", Order = 5, RequireRestart = false)]
        [SettingPropertyGroup("2. Infantry AI", GroupOrder = 1)]
        public bool AIInfantryAdvanceInsteadOfCharge
        {
            get { return _aiInfantryAdvanceInsteadOfCharge; }
            set { if (_aiInfantryAdvanceInsteadOfCharge != value) { _aiInfantryAdvanceInsteadOfCharge = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("AI Infantry Weapon Switching", HintText = "Chooses spears or sidearms based on enemy distance.", Order = 6, RequireRestart = false)]
        [SettingPropertyGroup("2. Infantry AI", GroupOrder = 1)]
        public bool PreferLongestMeleeWeapon
        {
            get { return _preferLongestMeleeWeapon; }
            set { if (_preferLongestMeleeWeapon != value) { _preferLongestMeleeWeapon = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Active Shield Wall Combat", HintText = "Improves melee aggression and allows rear-rank spears to thrust over the front ranks.", Order = 7, RequireRestart = false)]
        [SettingPropertyGroup("2. Infantry AI", GroupOrder = 1)]
        public bool AggressiveShieldWallCombat
        {
            get { return _aggressiveShieldWallCombat; }
            set { if (_aggressiveShieldWallCombat != value) { _aggressiveShieldWallCombat = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Battle Warcries", HintText = "Plays combat shouts as infantry advances and enters melee.", Order = 1, RequireRestart = false)]
        [SettingPropertyGroup("8. HUD & Audio", GroupOrder = 7)]
        public bool EnableBattleWarcries
        {
            get { return _enableBattleWarcries; }
            set { if (_enableBattleWarcries != value) { _enableBattleWarcries = value; OnPropertyChanged(); } }
        }

        [JsonIgnore]
        [SettingPropertyButton("Reset All Settings", Content = "Reset Defaults", Order = 1, RequireRestart = false, HintText = "Restores the recommended default values.")]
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
            FrontlineOutnumberRatio = 4;
            FrontlineMinEnemies = 12;
            GlobalRoutMaxAllies = 15;
            GlobalRoutRatio = 4;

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

        [SettingPropertyFloatingInteger("Close Ally Distance (m)", 1.5f, 6.0f, "0.0 'm'", HintText = "Distance used to identify nearby allies in the same wall.", Order = 0, RequireRestart = false)]
        [SettingPropertyGroup("3. Cohesion & Morale", GroupOrder = 2)]
        public float CloseCohesionRadius
        {
            get { return _closeCohesionRadius; }
            set { if (_closeCohesionRadius != value) { _closeCohesionRadius = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("Ally Support Radius (m)", 5.0f, 20.0f, "0.0 'm'", HintText = "Radius for counting nearby allies toward cohesion and morale.", Order = 1, RequireRestart = false)]
        [SettingPropertyGroup("3. Cohesion & Morale", GroupOrder = 2)]
        public float SupportRadius
        {
            get { return _supportRadius; }
            set { if (_supportRadius != value) { _supportRadius = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("Maximum Regiment Drift (m)", 8.0f, 35.0f, "0.0 'm'", HintText = "Maximum distance from the regiment before a soldier is treated as separated.", Order = 2, RequireRestart = false)]
        [SettingPropertyGroup("3. Cohesion & Morale", GroupOrder = 2)]
        public float MaxRegimentDrift
        {
            get { return _maxRegimentDrift; }
            set { if (_maxRegimentDrift != value) { _maxRegimentDrift = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("Morale Floor", 10.0f, 50.0f, "0.0", HintText = "Lowest morale maintained by cohesion and retreat effects.", Order = 3, RequireRestart = false)]
        [SettingPropertyGroup("3. Cohesion & Morale", GroupOrder = 2)]
        public float WaveringMoraleFloor
        {
            get { return _waveringMoraleFloor; }
            set { if (_waveringMoraleFloor != value) { _waveringMoraleFloor = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("Cohesion Morale Gain", 0.0f, 10.0f, "0.0", HintText = "Morale gained over time while infantry stays tightly formed.", Order = 4, RequireRestart = false)]
        [SettingPropertyGroup("3. Cohesion & Morale", GroupOrder = 2)]
        public float SolidWallMoraleBonus
        {
            get { return _solidWallMoraleBonus; }
            set { if (_solidWallMoraleBonus != value) { _solidWallMoraleBonus = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("Frontline Check Radius (m)", 6.0f, 25.0f, "0.0 'm'", HintText = "Radius used to measure local infantry odds.", Order = 0, RequireRestart = false)]
        [SettingPropertyGroup("4. Overwhelm & Rout", GroupOrder = 3)]
        public float FrontlineRadius
        {
            get { return _frontlineRadius; }
            set { if (_frontlineRadius != value) { _frontlineRadius = value; OnPropertyChanged(); } }
        }

        [SettingPropertyInteger("Frontline Outnumber Ratio", 2, 8, "0'x'", HintText = "Enemy-to-ally ratio required to trigger local overwhelm effects.", Order = 1, RequireRestart = false)]
        [SettingPropertyGroup("4. Overwhelm & Rout", GroupOrder = 3)]
        public int FrontlineOutnumberRatio
        {
            get { return _frontlineOutnumberRatio; }
            set { if (_frontlineOutnumberRatio != value) { _frontlineOutnumberRatio = value; OnPropertyChanged(); } }
        }

        [SettingPropertyInteger("Minimum Frontline Enemies", 5, 30, "0", HintText = "Minimum nearby enemies before local overwhelm effects can trigger.", Order = 2, RequireRestart = false)]
        [SettingPropertyGroup("4. Overwhelm & Rout", GroupOrder = 3)]
        public int FrontlineMinEnemies
        {
            get { return _frontlineMinEnemies; }
            set { if (_frontlineMinEnemies != value) { _frontlineMinEnemies = value; OnPropertyChanged(); } }
        }

        [SettingPropertyInteger("Global Rout: Max Remaining Troops", 5, 30, "0", HintText = "Maximum troops remaining on a side before global rout can trigger.", Order = 3, RequireRestart = false)]
        [SettingPropertyGroup("4. Overwhelm & Rout", GroupOrder = 3)]
        public int GlobalRoutMaxAllies
        {
            get { return _globalRoutMaxAllies; }
            set { if (_globalRoutMaxAllies != value) { _globalRoutMaxAllies = value; OnPropertyChanged(); } }
        }

        [SettingPropertyInteger("Global Rout: Enemy Ratio", 2, 8, "0'x'", HintText = "Enemy-to-ally ratio required to trigger a global rout.", Order = 4, RequireRestart = false)]
        [SettingPropertyGroup("4. Overwhelm & Rout", GroupOrder = 3)]
        public int GlobalRoutRatio
        {
            get { return _globalRoutRatio; }
            set { if (_globalRoutRatio != value) { _globalRoutRatio = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("Maximum Infantry Line Width", 0.25f, 0.85f, "0.00", HintText = "Maximum fraction of formation width used while matching enemy infantry.", Order = 0, RequireRestart = false)]
        [SettingPropertyGroup("5. Formations & Defense", GroupOrder = 4)]
        public float WidthMatchDepthFactor
        {
            get { return _widthMatchDepthFactor; }
            set { if (_widthMatchDepthFactor != value) { _widthMatchDepthFactor = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("Shield Wall: Infantry Range (m)", 20.0f, 120.0f, "0 'm'", HintText = "Distance at which AI infantry prepares Shield Wall against infantry.", Order = 1, RequireRestart = false)]
        [SettingPropertyGroup("5. Formations & Defense", GroupOrder = 4)]
        public float ShieldWallInfantryTriggerDist
        {
            get { return _shieldWallInfantryTriggerDist; }
            set { if (_shieldWallInfantryTriggerDist != value) { _shieldWallInfantryTriggerDist = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("Shield Wall: Archer Range (m)", 60.0f, 220.0f, "0 'm'", HintText = "Distance at which AI infantry prepares Shield Wall against enemy archers.", Order = 2, RequireRestart = false)]
        [SettingPropertyGroup("5. Formations & Defense", GroupOrder = 4)]
        public float ShieldWallRangedTriggerDist
        {
            get { return _shieldWallRangedTriggerDist; }
            set { if (_shieldWallRangedTriggerDist != value) { _shieldWallRangedTriggerDist = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Enable Anti-Charge Wall", HintText = "Reduces the effectiveness of frontal cavalry charges against a braced infantry wall.", Order = 0, RequireRestart = false)]
        [SettingPropertyGroup("6. Frontline Tactics", GroupOrder = 5)]
        public bool EnableAntiChargeWall
        {
            get { return _enableAntiChargeWall; }
            set { if (_enableAntiChargeWall != value) { _enableAntiChargeWall = value; OnPropertyChanged(); } }
        }

        [SettingPropertyInteger("Frontal Charge Damage Reduction (%)", 0, 50, "0'%'", HintText = "Damage reduction for a braced wall hit from the front.", Order = 1, RequireRestart = false)]
        [SettingPropertyGroup("6. Frontline Tactics", GroupOrder = 5)]
        public int WallFrontalDamageReduction
        {
            get { return _wallFrontalDamageReduction; }
            set { if (_wallFrontalDamageReduction != value) { _wallFrontalDamageReduction = value; OnPropertyChanged(); } }
        }

        [SettingPropertyInteger("Wall Counter-Strike Bonus (%)", 0, 50, "0'%'", HintText = "Extra damage dealt by braced infantry to a frontal charger.", Order = 2, RequireRestart = false)]
        [SettingPropertyGroup("6. Frontline Tactics", GroupOrder = 5)]
        public int WallCounterDamageBonus
        {
            get { return _wallCounterDamageBonus; }
            set { if (_wallCounterDamageBonus != value) { _wallCounterDamageBonus = value; OnPropertyChanged(); } }
        }

        [SettingPropertyInteger("Charge Knockback Chance (%)", 0, 80, "0'%'", HintText = "Chance for a braced wall strike to knock back a frontal charger.", Order = 3, RequireRestart = false)]
        [SettingPropertyGroup("6. Frontline Tactics", GroupOrder = 5)]
        public int WallKnockbackChance
        {
            get { return _wallKnockbackChance; }
            set { if (_wallKnockbackChance != value) { _wallKnockbackChance = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("Charge Exhaustion Morale Drain", 0.0f, 4.0f, "0.0", HintText = "Morale drain on chargers stalled against a braced wall.", Order = 4, RequireRestart = false)]
        [SettingPropertyGroup("6. Frontline Tactics", GroupOrder = 5)]
        public float ChargeExhaustionMoraleShock
        {
            get { return _chargeExhaustionMoraleShock; }
            set { if (_chargeExhaustionMoraleShock != value) { _chargeExhaustionMoraleShock = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Brace Against Infantry Flanks", HintText = "AI Shield Walls widen against nearby infantry while keeping multiple ranks.", Order = 3, RequireRestart = false)]
        [SettingPropertyGroup("5. Formations & Defense", GroupOrder = 4)]
        public bool EnableAntiWrapWidthBrace
        {
            get { return _enableAntiWrapWidthBrace; }
            set { if (_enableAntiWrapWidthBrace != value) { _enableAntiWrapWidthBrace = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Organic Frontline Movement", HintText = "Allows the engaged frontline to bend around local gaps and flanks.", Order = 4, RequireRestart = false)]
        [SettingPropertyGroup("5. Formations & Defense", GroupOrder = 4)]
        public bool EnableOrganicWaveFrontline
        {
            get { return _enableOrganicWaveFrontline; }
            set { if (_enableOrganicWaveFrontline != value) { _enableOrganicWaveFrontline = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Outnumbered AI Holds Against Bait", HintText = "Prevents clearly weaker AI infantry from chasing a retreating enemy unless under missile fire.", Order = 5, RequireRestart = false)]
        [SettingPropertyGroup("6. Frontline Tactics", GroupOrder = 5)]
        public bool EnableDisadvantageAntiBait
        {
            get { return _enableDisadvantageAntiBait; }
            set { if (_enableDisadvantageAntiBait != value) { _enableDisadvantageAntiBait = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("AI Tactical Withdrawal", HintText = "Allows limited withdrawals when infantry is flanked or losing heavily.", Order = 6, RequireRestart = false)]
        [SettingPropertyGroup("6. Frontline Tactics", GroupOrder = 5)]
        public bool EnableTacticalWithdrawal
        {
            get { return _enableTacticalWithdrawal; }
            set { if (_enableTacticalWithdrawal != value) { _enableTacticalWithdrawal = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Show Skirmish Order Button", HintText = "Adds a Skirmish toggle beside Fire at Will in battle orders.", Order = 0, RequireRestart = false)]
        [SettingPropertyGroup("7. Archers & Skirmish", GroupOrder = 6)]
        public bool EnableSkirmishOrderButton
        {
            get { return _enableSkirmishOrderButton; }
            set { if (_enableSkirmishOrderButton != value) { _enableSkirmishOrderButton = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("AI Archer Auto-Skirmish", HintText = "AI ranged formations maintain distance while they have ammunition.", Order = 1, RequireRestart = false)]
        [SettingPropertyGroup("7. Archers & Skirmish", GroupOrder = 6)]
        public bool EnableAIArcherAutoSkirmish
        {
            get { return _enableAIArcherAutoSkirmish; }
            set { if (_enableAIArcherAutoSkirmish != value) { _enableAIArcherAutoSkirmish = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Infantry Auto-Skirmish", HintText = "Infantry with throwing weapons skirmish until their ammunition runs out.", Order = 2, RequireRestart = false)]
        [SettingPropertyGroup("7. Archers & Skirmish", GroupOrder = 6)]
        public bool EnableInfantryAutoSkirmish
        {
            get { return _enableInfantryAutoSkirmish; }
            set { if (_enableInfantryAutoSkirmish != value) { _enableInfantryAutoSkirmish = value; OnPropertyChanged(); } }
        }

        [SettingPropertyDropdown("Archer Retreat Distance", HintText = "Sets the distance archers keep from infantry and cavalry.", Order = 3, RequireRestart = false)]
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
