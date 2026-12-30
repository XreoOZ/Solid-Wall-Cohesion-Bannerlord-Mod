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
        private bool _enableWidthMatching = false;
        private bool _enableAIAutoShieldWall = true;
        private bool _enableOverwhelmRout = true;
        private bool _keepSplitRegimentsOnDelegate = true;
        private bool _enableCombatSpacing = true;
        private bool _showMoraleBar = true;
        private bool _shieldWallStayStill = true;
        private bool _aiInfantryAdvanceInsteadOfCharge = true;
        private bool _aiDepleteProjectilesFirst = true;
        private bool _keepTwoHandedInfantryInRearRanks = false;
        private bool _preferLongestMeleeWeapon = false;

        private float _closeCohesionRadius = 3.0f;
        private float _gangRadius = 5.0f;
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
        private float _minCombatSpacing = 1.8f;
        private float _shieldWallInfantryTriggerDist = 50.0f;
        private float _shieldWallRangedTriggerDist = 140.0f;

        [SettingPropertyBool("Enable Mod", HintText = "Master switch to enable or disable Solid Wall & Morale Realism.", Order = 0, RequireRestart = false)]
        [SettingPropertyGroup("1. General", GroupOrder = 0)]
        public bool EnableMod
        {
            get { return _enableMod; }
            set { if (_enableMod != value) { _enableMod = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Enable Regroup / Pull-Back", HintText = "Pulls isolated or 1v2 outnumbered infantry back to their main regiment cluster.", Order = 1, RequireRestart = false)]
        [SettingPropertyGroup("1. General", GroupOrder = 0)]
        public bool EnableRegroupPullBack
        {
            get { return _enableRegroupPullBack; }
            set { if (_enableRegroupPullBack != value) { _enableRegroupPullBack = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Enable Width Matching", HintText = "AI infantry formations match the width of opposing infantry lines when not heavily outnumbered.", Order = 2, RequireRestart = false)]
        [SettingPropertyGroup("1. General", GroupOrder = 0)]
        public bool EnableWidthMatching
        {
            get { return _enableWidthMatching; }
            set { if (_enableWidthMatching != value) { _enableWidthMatching = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("AI Infantry Auto-ShieldWall", HintText = "Encourages AI infantry formations to hold Shield Wall instead of messy loose lines.", Order = 3, RequireRestart = false)]
        [SettingPropertyGroup("1. General", GroupOrder = 0)]
        public bool EnableAIAutoShieldWall
        {
            get { return _enableAIAutoShieldWall; }
            set { if (_enableAIAutoShieldWall != value) { _enableAIAutoShieldWall = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Enable Overwhelm Rout", HintText = "Forces outnumbered units in the frontline or global battle to rout realistically.", Order = 4, RequireRestart = false)]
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

        [SettingPropertyBool("Enable Combat / Spear Spacing", HintText = "Keeps ~1.2m breathing room between opposing frontlines instead of clipping chests together.", Order = 6, RequireRestart = false)]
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

        [SettingPropertyBool("AI Infantry: Advance Instead of Charge", HintText = "Prevents AI commanders from breaking infantry formations into chaotic Charge, forcing them to advance and fight in disciplined formation like the player.", Order = 9, RequireRestart = false)]
        [SettingPropertyGroup("1. General", GroupOrder = 0)]
        public bool AIInfantryAdvanceInsteadOfCharge
        {
            get { return _aiInfantryAdvanceInsteadOfCharge; }
            set { if (_aiInfantryAdvanceInsteadOfCharge != value) { _aiInfantryAdvanceInsteadOfCharge = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("AI: Deplete Projectiles Before Advancing", HintText = "AI infantry holds fire/position until throwing weapons or allied archers deplete their ammo (unless enemies close in).", Order = 10, RequireRestart = false)]
        [SettingPropertyGroup("1. General", GroupOrder = 0)]
        public bool AIDepleteProjectilesFirst
        {
            get { return _aiDepleteProjectilesFirst; }
            set { if (_aiDepleteProjectilesFirst != value) { _aiDepleteProjectilesFirst = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("Keep Two-Handed Infantry in Rear Ranks", HintText = "Prevents mixed two-handed infantry formations from switching into Shield Wall. No scripted rank movement is used.", Order = 11, RequireRestart = false)]
        [SettingPropertyGroup("1. General", GroupOrder = 0)]
        public bool KeepTwoHandedInfantryInRearRanks
        {
            get { return _keepTwoHandedInfantryInRearRanks; }
            set { if (_keepTwoHandedInfantryInRearRanks != value) { _keepTwoHandedInfantryInRearRanks = value; OnPropertyChanged(); } }
        }

        [SettingPropertyBool("AI Infantry Prefer Longest Melee Weapon", HintText = "AI infantry exhaust all throwable weapons by formation, then prefer the longest available melee weapon, such as spears and polearms.", Order = 12, RequireRestart = false)]
        [SettingPropertyGroup("1. General", GroupOrder = 0)]
        public bool PreferLongestMeleeWeapon
        {
            get { return _preferLongestMeleeWeapon; }
            set { if (_preferLongestMeleeWeapon != value) { _preferLongestMeleeWeapon = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("Close Cohesion Radius (m)", 1.5f, 6.0f, "0.0 'm'", HintText = "Shoulder-to-shoulder distance to nearest ally.", Order = 0, RequireRestart = false)]
        [SettingPropertyGroup("2. Cohesion & Regiment", GroupOrder = 1)]
        public float CloseCohesionRadius
        {
            get { return _closeCohesionRadius; }
            set { if (_closeCohesionRadius != value) { _closeCohesionRadius = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("Charge Gang Radius (m)", 3.0f, 10.0f, "0.0 'm'", HintText = "Radius used during Charge to check 1v1 vs 1v2 local odds.", Order = 1, RequireRestart = false)]
        [SettingPropertyGroup("2. Cohesion & Regiment", GroupOrder = 1)]
        public float GangRadius
        {
            get { return _gangRadius; }
            set { if (_gangRadius != value) { _gangRadius = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("Support Radius (m)", 5.0f, 20.0f, "0.0 'm'", HintText = "Radius to count nearby allies for Solid Wall morale bonus (5+ allies).", Order = 2, RequireRestart = false)]
        [SettingPropertyGroup("2. Cohesion & Regiment", GroupOrder = 1)]
        public float SupportRadius
        {
            get { return _supportRadius; }
            set { if (_supportRadius != value) { _supportRadius = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("Max Regiment Drift (m)", 8.0f, 35.0f, "0.0 'm'", HintText = "Max distance from the main regiment cluster before a unit/mini-gang is treated as separated.", Order = 3, RequireRestart = false)]
        [SettingPropertyGroup("2. Cohesion & Regiment", GroupOrder = 1)]
        public float MaxRegimentDrift
        {
            get { return _maxRegimentDrift; }
            set { if (_maxRegimentDrift != value) { _maxRegimentDrift = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("Wavering Morale Floor", 10.0f, 50.0f, "0.0", HintText = "Lowest morale from isolation alone (prevents instant map-edge routing when regrouping).", Order = 4, RequireRestart = false)]
        [SettingPropertyGroup("2. Cohesion & Regiment", GroupOrder = 1)]
        public float WaveringMoraleFloor
        {
            get { return _waveringMoraleFloor; }
            set { if (_waveringMoraleFloor != value) { _waveringMoraleFloor = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("Solid Wall Morale Bonus", 0.0f, 10.0f, "0.0", HintText = "Morale gained per 0.5s when tightly formed in the main regiment.", Order = 5, RequireRestart = false)]
        [SettingPropertyGroup("2. Cohesion & Regiment", GroupOrder = 1)]
        public float SolidWallMoraleBonus
        {
            get { return _solidWallMoraleBonus; }
            set { if (_solidWallMoraleBonus != value) { _solidWallMoraleBonus = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("Frontline Check Radius (m)", 6.0f, 25.0f, "0.0 'm'", HintText = "Local frontline radius to check overwhelming enemy odds.", Order = 0, RequireRestart = false)]
        [SettingPropertyGroup("3. Overwhelm & Rout", GroupOrder = 2)]
        public float FrontlineRadius
        {
            get { return _frontlineRadius; }
            set { if (_frontlineRadius != value) { _frontlineRadius = value; OnPropertyChanged(); } }
        }

        [SettingPropertyInteger("Frontline Outnumber Ratio", 2, 8, "0'x'", HintText = "Enemy-to-ally ratio in frontline radius to trigger morale shock (e.g. 4x = 4:1).", Order = 1, RequireRestart = false)]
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

        [SettingPropertyFloatingInteger("Width Match Max Factor", 0.25f, 0.85f, "0.00", HintText = "Max fraction of MaximumWidth AI infantry can stretch to (0.40 keeps ~2.5-3 ranks deep instead of a thin 1-rank line).", Order = 0, RequireRestart = false)]
        [SettingPropertyGroup("4. Width Matching", GroupOrder = 3)]
        public float WidthMatchDepthFactor
        {
            get { return _widthMatchDepthFactor; }
            set { if (_widthMatchDepthFactor != value) { _widthMatchDepthFactor = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("Base Combat / Spear Spacing (m)", 1.0f, 5.0f, "0.0 'm'", HintText = "Base center-to-center spacing. Actual distance is scaled by each unit's and the enemy's weapon reach.", Order = 1, RequireRestart = false)]
        [SettingPropertyGroup("4. Width Matching", GroupOrder = 3)]
        public float MinCombatSpacing
        {
            get { return _minCombatSpacing; }
            set { if (_minCombatSpacing != value) { _minCombatSpacing = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("ShieldWall Trigger: Infantry Dist (m)", 20.0f, 120.0f, "0 'm'", HintText = "AI infantry switches to Shield Wall when enemy infantry is within this distance.", Order = 2, RequireRestart = false)]
        [SettingPropertyGroup("4. Width Matching", GroupOrder = 3)]
        public float ShieldWallInfantryTriggerDist
        {
            get { return _shieldWallInfantryTriggerDist; }
            set { if (_shieldWallInfantryTriggerDist != value) { _shieldWallInfantryTriggerDist = value; OnPropertyChanged(); } }
        }

        [SettingPropertyFloatingInteger("ShieldWall Trigger: Archer Range (m)", 60.0f, 220.0f, "0 'm'", HintText = "AI infantry switches to Shield Wall when enemy archers/horse archers are within this range.", Order = 3, RequireRestart = false)]
        [SettingPropertyGroup("4. Width Matching", GroupOrder = 3)]
        public float ShieldWallRangedTriggerDist
        {
            get { return _shieldWallRangedTriggerDist; }
            set { if (_shieldWallRangedTriggerDist != value) { _shieldWallRangedTriggerDist = value; OnPropertyChanged(); } }
        }
    }
}
