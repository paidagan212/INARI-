using System.Globalization;
using System.Text;

namespace InariHomeMenu;

internal sealed class AimAssistConfig
{
    public bool Enabled { get; set; } = true;
    public float Range { get; set; } = 14f;
    public string Prefer { get; set; } = "nearest";
}

internal sealed class BridgeConfig
{
    // GameSettingData-aligned keys (written for prepared plugin; overlay does not touch encrypted saves)
    public float? Brightness { get; set; }
    public float? MasterVolume { get; set; }
    public float? MusicVolume { get; set; }
    public float? AmbienceVolume { get; set; }
    public float? SfxVolume { get; set; }
    public bool? VSyncOn { get; set; }
    public string? FrameLimit { get; set; } // None | Limit30 | Limit60 | Limit120 etc.
    public float? CameraShakeLevel { get; set; }
    public string? CameraShakeSetting { get; set; } // Full | Reduced | Off (names as in game)
    public float? GamepadVibeAmount { get; set; }
    public float? GamePadDeadZoneSensitivity { get; set; }
    public float? GamePadAimAssistStrength { get; set; }
    public float? GamePadAimSnapStrength { get; set; }
    public bool? ShowDeathCount { get; set; }
    public bool? MouseDirAttack { get; set; }
    public string? ScreenMode { get; set; }
    public int? ScreenResolutionIndex { get; set; }
    public string? LanguageCode { get; set; }
    public bool ApplyRequested { get; set; }
}


internal sealed class AttributeConfig
{
    public float PlayerMoveSpeed { get; set; } = 6f;
    public float PlayerMaxHealth { get; set; } = 1f;
    public float PlayerAttackDamage { get; set; } = 1f;
    public float PlayerKunaiCooldown { get; set; } = 0.5f;
    public float PlayerExplosiveCooldown { get; set; } = 2f;
    public float EnemyAttackRange { get; set; } = 4f;
    public bool EnemyCanAttack { get; set; } = true;
    public float? EnemyMaxHealth { get; set; }
    public bool ApplyRequested { get; set; }
}

internal static class ConfigIO
{
    public static string AppDir => AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    public static (string chineseDir, string aimCfg, string bridgeCfg, string attrCfg) ResolvePaths()
    {
        var ini = Path.Combine(AppDir, "paths.ini");
        string chinese = @"C:\Program Files (x86)\Steam\steamapps\common\INARI Playtest\InariChinese";
        string? aim = null;
        string? bridge = null;
        string? attr = null;
        if (File.Exists(ini))
        {
            foreach (var raw in File.ReadAllLines(ini, Encoding.UTF8))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
                var eq = line.IndexOf('=');
                if (eq <= 0) continue;
                var key = line[..eq].Trim().ToLowerInvariant();
                var val = line[(eq + 1)..].Trim();
                if (key is "game_inari_chinese" or "inari_chinese") chinese = val;
                else if (key == "aim_assist_cfg") aim = val;
                else if (key == "bridge_cfg") bridge = val;
                else if (key is "attribute_cfg" or "attr_cfg") attr = val;
            }
        }
        aim ??= Path.Combine(chinese, "aim_assist.cfg");
        bridge ??= Path.Combine(chinese, "home_menu_bridge.cfg");
        attr ??= Path.Combine(chinese, "attribute_bridge.cfg");
        return (chinese, aim, bridge, attr);
    }

    public static AimAssistConfig LoadAim(string path)
    {
        var cfg = new AimAssistConfig();
        if (!File.Exists(path)) return cfg;
        foreach (var raw in File.ReadAllLines(path, Encoding.UTF8))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
            var eq = line.IndexOf('=');
            if (eq <= 0) continue;
            var key = line[..eq].Trim().ToLowerInvariant();
            var val = line[(eq + 1)..].Trim();
            if (key == "enabled")
                cfg.Enabled = val is "1" || val.Equals("true", StringComparison.OrdinalIgnoreCase) || val.Equals("yes", StringComparison.OrdinalIgnoreCase);
            else if (key == "range" && float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out var r) && r > 0.1f)
                cfg.Range = r;
            else if (key == "prefer")
                cfg.Prefer = val.ToLowerInvariant();
        }
        return cfg;
    }

    public static void SaveAim(string path, AimAssistConfig cfg)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var sb = new StringBuilder();
        sb.AppendLine("# INARI left-click aim assist (melee only; right-click kunai unchanged)");
        sb.AppendLine("# Written by InariHomeMenu. Current installed plugin reads this at startup.");
        sb.AppendLine("# Prepared plugin_update can hot-reload while the game runs (not installed by default).");
        sb.AppendLine("# enabled: true/false");
        sb.AppendLine("# range: world-unit radius (default was 6; user set 14)");
        sb.AppendLine("# prefer: nearest | facing");
        sb.AppendLine("enabled=" + (cfg.Enabled ? "true" : "false"));
        sb.AppendLine("range=" + cfg.Range.ToString("0.###", CultureInfo.InvariantCulture));
        sb.AppendLine("prefer=" + (cfg.Prefer is "facing" ? "facing" : "nearest"));
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    public static BridgeConfig LoadBridge(string path)
    {
        var cfg = new BridgeConfig();
        if (!File.Exists(path)) return cfg;
        foreach (var raw in File.ReadAllLines(path, Encoding.UTF8))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
            var eq = line.IndexOf('=');
            if (eq <= 0) continue;
            var key = line[..eq].Trim().ToLowerInvariant();
            var val = line[(eq + 1)..].Trim();
            switch (key)
            {
                case "brightness" when TryF(val, out var b): cfg.Brightness = b; break;
                case "mastervolume" when TryF(val, out var m): cfg.MasterVolume = m; break;
                case "musicvolume" when TryF(val, out var mu): cfg.MusicVolume = mu; break;
                case "ambiencevolume" when TryF(val, out var a): cfg.AmbienceVolume = a; break;
                case "sfxvolume" when TryF(val, out var s): cfg.SfxVolume = s; break;
                case "vsyncon": cfg.VSyncOn = IsTruthy(val); break;
                case "framelimit": cfg.FrameLimit = val; break;
                case "camerashakelevel" when TryF(val, out var c): cfg.CameraShakeLevel = c; break;
                case "camerashakesetting": cfg.CameraShakeSetting = val; break;
                case "gamepadvibeamount" when TryF(val, out var g): cfg.GamepadVibeAmount = g; break;
                case "gamepaddeadzonesensitivity" when TryF(val, out var d): cfg.GamePadDeadZoneSensitivity = d; break;
                case "gamepadaimassiststrength" when TryF(val, out var aa): cfg.GamePadAimAssistStrength = aa; break;
                case "gamepadaimsnapstrength" when TryF(val, out var sn): cfg.GamePadAimSnapStrength = sn; break;
                case "showdeathcount": cfg.ShowDeathCount = IsTruthy(val); break;
                case "mousedirattack": cfg.MouseDirAttack = IsTruthy(val); break;
                case "screenmode": cfg.ScreenMode = val; break;
                case "screenresolutionindex" when int.TryParse(val, out var idx): cfg.ScreenResolutionIndex = idx; break;
                case "languagecode": cfg.LanguageCode = val; break;
                case "apply": cfg.ApplyRequested = IsTruthy(val); break;
            }
        }
        return cfg;
    }

    public static void SaveBridge(string path, BridgeConfig cfg)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var sb = new StringBuilder();
        sb.AppendLine("# INARI Home Menu → game settings bridge");
        sb.AppendLine("# Overlay writes this file. Prepared plugin_update applies it in-process.");
        sb.AppendLine("# Does NOT directly edit encrypted ES3 saves under AppData\\LocalLow\\Inari.");
        sb.AppendLine("# apply=true asks the prepared plugin to consume once, then it clears apply.");
        void W(string k, string? v) { if (v != null) sb.AppendLine(k + "=" + v); }
        void WF(string k, float? v) { if (v.HasValue) W(k, v.Value.ToString("0.###", CultureInfo.InvariantCulture)); }
        void WB(string k, bool? v) { if (v.HasValue) W(k, v.Value ? "true" : "false"); }
        WF("brightness", cfg.Brightness);
        WF("masterVolume", cfg.MasterVolume);
        WF("musicVolume", cfg.MusicVolume);
        WF("ambienceVolume", cfg.AmbienceVolume);
        WF("sfxVolume", cfg.SfxVolume);
        WB("vSyncOn", cfg.VSyncOn);
        W("frameLimit", cfg.FrameLimit);
        WF("cameraShakeLevel", cfg.CameraShakeLevel);
        W("cameraShakeSetting", cfg.CameraShakeSetting);
        WF("gamepadVibeAmount", cfg.GamepadVibeAmount);
        WF("gamePadDeadZoneSensitivity", cfg.GamePadDeadZoneSensitivity);
        WF("gamePadAimAssistStrength", cfg.GamePadAimAssistStrength);
        WF("gamePadAimSnapStrength", cfg.GamePadAimSnapStrength);
        WB("showDeathCount", cfg.ShowDeathCount);
        WB("mouseDirAttack", cfg.MouseDirAttack);
        W("screenMode", cfg.ScreenMode);
        if (cfg.ScreenResolutionIndex.HasValue) W("screenResolutionIndex", cfg.ScreenResolutionIndex.Value.ToString(CultureInfo.InvariantCulture));
        W("languageCode", cfg.LanguageCode);
        W("apply", cfg.ApplyRequested ? "true" : "false");
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
    }


    public static AttributeConfig LoadAttributes(string path)
    {
        var cfg = new AttributeConfig();
        if (!File.Exists(path)) return cfg;
        foreach (var raw in File.ReadAllLines(path, Encoding.UTF8))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
            var eq = line.IndexOf('=');
            if (eq <= 0) continue;
            var key = line[..eq].Trim().ToLowerInvariant();
            var val = line[(eq + 1)..].Trim();
            switch (key)
            {
                case "player_move_speed" when TryF(val, out var ms): cfg.PlayerMoveSpeed = ms; break;
                case "player_max_health" when TryF(val, out var mh): cfg.PlayerMaxHealth = mh; break;
                case "player_attack_damage" when TryF(val, out var ad): cfg.PlayerAttackDamage = ad; break;
                case "player_kunai_cooldown" when TryF(val, out var kc): cfg.PlayerKunaiCooldown = kc; break;
                case "player_explosive_cooldown" when TryF(val, out var ec): cfg.PlayerExplosiveCooldown = ec; break;
                case "enemy_attack_range" when TryF(val, out var er): cfg.EnemyAttackRange = er; break;
                case "enemy_can_attack": cfg.EnemyCanAttack = IsTruthy(val); break;
                case "enemy_max_health" when TryF(val, out var eh): cfg.EnemyMaxHealth = eh; break;
                case "apply": cfg.ApplyRequested = IsTruthy(val); break;
            }
        }
        return cfg;
    }

    public static void SaveAttributes(string path, AttributeConfig cfg)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var sb = new StringBuilder();
        sb.AppendLine("# INARI Home Menu → player/enemy attribute bridge");
        sb.AppendLine("# Written by InariHomeMenu. Plugin AttributeBridge applies in-process.");
        sb.AppendLine("# Fields map to real Inari.Runtime: StatType.MoveSpeed/MaxHealth/AttackDamage,");
        sb.AppendLine("# PlayerCombatProfile.ThrowShurikenCoolTime / BaseSkillData.MaxCoolTime,");
        sb.AppendLine("# EnemyProfile.AttackRange / f_maximumHealth, CanPromoteToAttack.");
        sb.AppendLine("# apply=true asks the plugin to consume once, then it clears apply.");
        void W(string k, string v) => sb.AppendLine(k + "=" + v);
        void WF(string k, float v) => W(k, v.ToString("0.###", CultureInfo.InvariantCulture));
        WF("player_move_speed", cfg.PlayerMoveSpeed);
        WF("player_max_health", cfg.PlayerMaxHealth);
        WF("player_attack_damage", cfg.PlayerAttackDamage);
        WF("player_kunai_cooldown", cfg.PlayerKunaiCooldown);
        WF("player_explosive_cooldown", cfg.PlayerExplosiveCooldown);
        WF("enemy_attack_range", cfg.EnemyAttackRange);
        W("enemy_can_attack", cfg.EnemyCanAttack ? "true" : "false");
        if (cfg.EnemyMaxHealth.HasValue) WF("enemy_max_health", cfg.EnemyMaxHealth.Value);
        else W("enemy_max_health", "");
        W("apply", cfg.ApplyRequested ? "true" : "false");
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
    }

    static bool TryF(string val, out float f) =>
        float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out f);

    static bool IsTruthy(string val) =>
        val is "1" || val.Equals("true", StringComparison.OrdinalIgnoreCase) || val.Equals("yes", StringComparison.OrdinalIgnoreCase);
}
