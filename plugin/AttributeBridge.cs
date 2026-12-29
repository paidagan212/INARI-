using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using UnityEngine;

namespace InariChinese
{
    /// <summary>
    /// Applies player/enemy attribute overrides from attribute_bridge.cfg written by InariHomeMenu.
    /// Uses real Inari.Runtime fields: StatType, PlayerCombatProfile, EnemyProfile, BaseSkillData.
    /// </summary>
    public static class AttributeBridge
    {
        static string _path;
        static Thread _thread;
        static volatile bool _running;
        static bool _patched;
        static volatile bool _gameReady;
        static int _patchAttempts;
        static readonly object _patchLock = new object();

        public static bool EnemyCanAttack = true;

        // Last applied values (null = do not force)
        static float? _playerMoveSpeed;
        static float? _playerMaxHealth;
        static float? _playerAttackDamage;
        static float? _kunaiCooldown;
        static float? _explosiveCooldown;
        static float? _enemyAttackRange;
        static float? _enemyMaxHealth;

        public static void Init(string baseDir)
        {
            _path = Path.Combine(baseDir, "attribute_bridge.cfg");
            WriteDefaultIfMissing();
            _running = true;
            _thread = new Thread(Loop) { IsBackground = true, Name = "HomeMenuAttributeBridge" };
            _thread.Start();
            Bootstrap.Log("AttributeBridge watching " + _path);
        }

        /// <summary>
        /// Called on the main thread from MainMenuUI.TakeFocus / ChangeLanguage, i.e. once the main menu is up.
        /// Enemy types are only touched from here on. Touching EnemyStateMachine earlier runs its static
        /// constructor (Shader.PropertyToID) before the engine is ready and breaks startup.
        /// </summary>
        public static void OnGameReady(Harmony harmony, string source)
        {
            if (!_gameReady)
            {
                _gameReady = true;
                Bootstrap.Log("AttributeBridge game ready (" + source + "); enemy attributes enabled from now on");
            }
            TryPatch(harmony);
        }

        // Resolves enemy types by name only when called, and is only called after the main menu is up.
        public static void TryPatch(Harmony harmony)
        {
            if (_patched || harmony == null || !_gameReady) return;
            lock (_patchLock)
            {
                if (_patched) return;
                _patchAttempts++;
                try
                {
                    var esm = AccessTools.TypeByName("Enemy.StateMachine.EnemyStateMachine");
                    var baseGet = esm == null ? null : AccessTools.PropertyGetter(esm, "CanPromoteToAttack");
                    if (baseGet != null)
                    {
                        harmony.Patch(baseGet, prefix: new HarmonyMethod(typeof(AttributeBridge), nameof(CanPromotePrefix)));
                        Bootstrap.Log("AttributeBridge patched EnemyStateMachine.CanPromoteToAttack (after menu)");
                    }

                    var fighter = AccessTools.TypeByName("Enemy.EnemyFighter");
                    if (fighter != null)
                    {
                        var fighterGet = AccessTools.PropertyGetter(fighter, "CanPromoteToAttack");
                        if (fighterGet != null && fighterGet.DeclaringType == fighter)
                        {
                            harmony.Patch(fighterGet, prefix: new HarmonyMethod(typeof(AttributeBridge), nameof(CanPromotePrefix)));
                            Bootstrap.Log("AttributeBridge patched EnemyFighter.CanPromoteToAttack (after menu)");
                        }
                    }

                    _patched = baseGet != null;
                    if (!_patched) Bootstrap.Log("AttributeBridge enemy getter not found (attempt " + _patchAttempts + ")");
                }
                catch (Exception ex)
                {
                    Bootstrap.Log("AttributeBridge TryPatch (after menu, attempt " + _patchAttempts + "): " + ex);
                    if (_patchAttempts >= 3) _patched = true; // stop retrying
                }
            }
        }

        // Harmony prefix: when enemy attacks disabled, force false.
        public static bool CanPromotePrefix(ref bool __result)
        {
            if (EnemyCanAttack) return true;
            __result = false;
            return false;
        }

        static void WriteDefaultIfMissing()
        {
            try
            {
                if (File.Exists(_path)) return;
                File.WriteAllText(_path,
                    "# INARI attribute bridge (Home Menu)\n" +
                    "# apply=true asks plugin to consume once\n" +
                    "apply=false\n" +
                    "player_move_speed=6\n" +
                    "player_max_health=1\n" +
                    "player_attack_damage=1\n" +
                    "player_kunai_cooldown=0.5\n" +
                    "player_explosive_cooldown=2\n" +
                    "enemy_attack_range=4\n" +
                    "enemy_can_attack=true\n" +
                    "enemy_max_health=\n");
            }
            catch (Exception ex) { Bootstrap.Log("AttributeBridge write default: " + ex.Message); }
        }

        static void Loop()
        {
            while (_running)
            {
                try { PollOnce(); }
                catch (Exception ex) { Bootstrap.Log("AttributeBridge: " + ex.Message); }
                Thread.Sleep(500);
            }
        }

        static void PollOnce()
        {
            if (!File.Exists(_path)) return;
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            bool apply = false;
            foreach (var raw in File.ReadAllLines(_path))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
                var eq = line.IndexOf('=');
                if (eq <= 0) continue;
                var key = line.Substring(0, eq).Trim();
                var val = line.Substring(eq + 1).Trim();
                map[key] = val;
                if (key.Equals("apply", StringComparison.OrdinalIgnoreCase))
                    apply = val == "1" || val.Equals("true", StringComparison.OrdinalIgnoreCase);
            }

            // Always keep enemy_can_attack live even without apply pulse
            if (map.TryGetValue("enemy_can_attack", out var canAtk))
                EnemyCanAttack = !(canAtk == "0" || canAtk.Equals("false", StringComparison.OrdinalIgnoreCase) || canAtk.Equals("no", StringComparison.OrdinalIgnoreCase));

            if (!apply) return;

            // Never touch Unity objects / game types from this background thread before the main menu is up.
            if (!_gameReady) return;

            ParseOptionalFloat(map, "player_move_speed", ref _playerMoveSpeed);
            ParseOptionalFloat(map, "player_max_health", ref _playerMaxHealth);
            ParseOptionalFloat(map, "player_attack_damage", ref _playerAttackDamage);
            ParseOptionalFloat(map, "player_kunai_cooldown", ref _kunaiCooldown);
            ParseOptionalFloat(map, "player_explosive_cooldown", ref _explosiveCooldown);
            ParseOptionalFloat(map, "enemy_attack_range", ref _enemyAttackRange);
            ParseOptionalFloat(map, "enemy_max_health", ref _enemyMaxHealth);

            if (!TryApply())
            {
                Bootstrap.Log("AttributeBridge apply deferred (player/enemies not ready)");
                return;
            }

            try
            {
                map["apply"] = "false";
                using (var sw = new StreamWriter(_path, false))
                {
                    sw.WriteLine("# cleared apply after AttributeBridge consume");
                    foreach (var kv in map)
                        sw.WriteLine(kv.Key + "=" + kv.Value);
                }
            }
            catch (Exception ex) { Bootstrap.Log("AttributeBridge clear apply: " + ex.Message); }
        }

        static void ParseOptionalFloat(Dictionary<string, string> map, string key, ref float? target)
        {
            if (!map.TryGetValue(key, out var val) || string.IsNullOrWhiteSpace(val)) return;
            if (float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out var f))
                target = f;
        }

        static bool TryApply()
        {
            try
            {
                var sm = AimAssist.GetPlayer();
                if (sm == null) return false;

                var entity = AccessTools.Property(sm.GetType(), "Entity")?.GetValue(sm);
                if (entity == null) return false;
                var stat = AccessTools.Property(entity.GetType(), "StatComponent")?.GetValue(entity);
                if (stat == null) return false;

                var physics = AccessTools.Property(sm.GetType(), "PhysicsProfile")?.GetValue(sm);
                var combat = AccessTools.Property(sm.GetType(), "CombatProfile")?.GetValue(sm);

                if (_playerMoveSpeed.HasValue)
                {
                    SetBaseStat(stat, "MoveSpeed", _playerMoveSpeed.Value);
                    SetFloatField(physics, "moveSpeed", _playerMoveSpeed.Value);
                    Bootstrap.Log("AttributeBridge player moveSpeed=" + _playerMoveSpeed.Value);
                }

                if (_playerMaxHealth.HasValue)
                {
                    SetBaseStat(stat, "MaxHealth", _playerMaxHealth.Value);
                    // Refill current HP via PlayerRunTimeData if present
                    try
                    {
                        var rtd = AccessTools.Property(sm.GetType(), "PlayerRunTimeData")?.GetValue(sm);
                        var hpProp = AccessTools.Property(rtd?.GetType(), "Hp");
                        if (hpProp != null && hpProp.CanWrite)
                            hpProp.SetValue(rtd, (int)Math.Max(1, Math.Round(_playerMaxHealth.Value)));
                    }
                    catch { }
                    Bootstrap.Log("AttributeBridge player maxHealth=" + _playerMaxHealth.Value);
                }

                if (_playerAttackDamage.HasValue)
                {
                    SetBaseStat(stat, "AttackDamage", _playerAttackDamage.Value);
                    SetFloatField(combat, "ShurikenDamage", _playerAttackDamage.Value);
                    ScaleMeleeDamage(combat, _playerAttackDamage.Value);
                    Bootstrap.Log("AttributeBridge player attackDamage=" + _playerAttackDamage.Value);
                }

                if (_kunaiCooldown.HasValue)
                {
                    SetFloatField(combat, "ThrowShurikenCoolTime", _kunaiCooldown.Value);
                    ApplySkillCoolTime(sm, "ProjectileShuriken", _kunaiCooldown.Value);
                    ApplySkillCoolTime(sm, "GuidedShuriken", _kunaiCooldown.Value);
                    ApplySkillCoolTime(sm, "NormalShuriken", _kunaiCooldown.Value);
                    Bootstrap.Log("AttributeBridge kunai cooldown=" + _kunaiCooldown.Value);
                }

                if (_explosiveCooldown.HasValue)
                {
                    ApplySkillCoolTime(sm, "ExplosiveShuriken", _explosiveCooldown.Value);
                    Bootstrap.Log("AttributeBridge explosive cooldown=" + _explosiveCooldown.Value);
                }

                ApplyEnemyOverrides();
                return true;
            }
            catch (Exception ex)
            {
                Bootstrap.Log("AttributeBridge TryApply: " + ex.Message);
                return false;
            }
        }

        static void ApplyEnemyOverrides()
        {
            if (!_gameReady) return;
            UnityEngine.Object[] enemies;
            try
            {
                var esm = AccessTools.TypeByName("Enemy.StateMachine.EnemyStateMachine");
                if (esm == null) return;
                enemies = UnityEngine.Object.FindObjectsOfType(esm);
            }
            catch { return; }
            if (enemies == null) return;

            int n = 0;
            foreach (var e in enemies)
            {
                if (e == null) continue;
                try
                {
                    var profile = AccessTools.Property(e.GetType(), "Profile")?.GetValue(e)
                                  ?? AccessTools.Field(e.GetType(), "enemyProfile")?.GetValue(e);
                    var ent = AccessTools.Property(e.GetType(), "Entity")?.GetValue(e);
                    var stat = ent == null ? null : AccessTools.Property(ent.GetType(), "StatComponent")?.GetValue(ent);

                    if (_enemyAttackRange.HasValue && profile != null)
                    {
                        var fi = AccessTools.Field(profile.GetType(), "AttackRange");
                        if (fi != null)
                        {
                            var cur = fi.GetValue(profile);
                            if (cur is Vector2 v)
                            {
                                float y = v.x > 0.01f ? v.y * (_enemyAttackRange.Value / v.x) : _enemyAttackRange.Value;
                                fi.SetValue(profile, new Vector2(_enemyAttackRange.Value, y));
                            }
                            else
                            {
                                fi.SetValue(profile, new Vector2(_enemyAttackRange.Value, _enemyAttackRange.Value));
                            }
                        }
                    }

                    if (_enemyMaxHealth.HasValue)
                    {
                        if (stat != null)
                            SetBaseStat(stat, "MaxHealth", _enemyMaxHealth.Value);
                        if (profile != null)
                            SetFloatField(profile, "f_maximumHealth", _enemyMaxHealth.Value);
                        // Keep full health at new max when raising, clamp when lowering
                        if (ent != null)
                        {
                            var hpProp = AccessTools.Property(ent.GetType(), "Health");
                            if (hpProp != null && hpProp.CanWrite)
                            {
                                float cur = Convert.ToSingle(hpProp.GetValue(ent) ?? 0f);
                                float next = Math.Min(cur, _enemyMaxHealth.Value);
                                if (cur <= 0.01f || cur > _enemyMaxHealth.Value)
                                    next = _enemyMaxHealth.Value;
                                // If originally at full-ish, refill
                                if (cur >= _enemyMaxHealth.Value * 0.95f || cur <= 0.01f)
                                    next = _enemyMaxHealth.Value;
                                hpProp.SetValue(ent, next);
                            }
                        }
                    }

                    n++;
                }
                catch (Exception ex)
                {
                    Bootstrap.Log("AttributeBridge enemy: " + ex.Message);
                }
            }
            Bootstrap.Log("AttributeBridge enemies touched=" + n
                + " range=" + (_enemyAttackRange.HasValue ? _enemyAttackRange.Value.ToString(CultureInfo.InvariantCulture) : "-")
                + " hp=" + (_enemyMaxHealth.HasValue ? _enemyMaxHealth.Value.ToString(CultureInfo.InvariantCulture) : "-")
                + " canAttack=" + EnemyCanAttack);
        }

        static void ScaleMeleeDamage(object combat, float damage)
        {
            if (combat == null) return;
            try
            {
                var atkProfile = AccessTools.Field(combat.GetType(), "AttackProfile")?.GetValue(combat);
                if (atkProfile == null) return;
                var infos = AccessTools.Field(atkProfile.GetType(), "AttackInfo")?.GetValue(atkProfile);
                if (infos == null) return;
                var listField = AccessTools.Field(infos.GetType(), "AttackInfos");
                var list = listField?.GetValue(infos) as System.Collections.IList;
                if (list == null) return;
                foreach (var item in list)
                {
                    if (item == null) continue;
                    SetFloatField(item, "Damage", damage);
                }
                // Also jump / stamina drain lists if present
                foreach (var name in new[] { "JumpAttackInfos", "StaminaDrainAttackInfos" })
                {
                    var lf = AccessTools.Field(infos.GetType(), name)?.GetValue(infos) as System.Collections.IList;
                    if (lf == null) continue;
                    foreach (var item in lf)
                        if (item != null) SetFloatField(item, "Damage", damage);
                }
            }
            catch (Exception ex) { Bootstrap.Log("AttributeBridge ScaleMeleeDamage: " + ex.Message); }
        }

        static void ApplySkillCoolTime(object sm, string skillTypeName, float cool)
        {
            try
            {
                // BoundSkillRegistry / SkillSlotManager patterns hold BaseSkillData with MaxCoolTime
                var slots = AccessTools.Property(sm.GetType(), "SkillSlotManager")?.GetValue(sm);
                if (slots != null)
                {
                    var get = AccessTools.Method(slots.GetType(), "Get", new[] { typeof(int) });
                    if (get != null)
                    {
                        var pattern = get.Invoke(slots, new object[] { 0 });
                        SetSkillCoolFromPattern(pattern, skillTypeName, cool);
                    }
                }

                var bound = AccessTools.Property(sm.GetType(), "BoundSkillRegistry")?.GetValue(sm);
                if (bound != null)
                {
                    // Reflect over fields/properties looking for BaseSkillData
                    foreach (var fi in bound.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                    {
                        object val = null;
                        try { val = fi.GetValue(bound); } catch { continue; }
                        TouchSkillData(val, skillTypeName, cool);
                    }
                }

                // Also scan loaded BaseSkillData assets of matching type
                var dataType = AccessTools.TypeByName(skillTypeName + "BaseSkillData")
                               ?? AccessTools.TypeByName(skillTypeName);
                if (dataType != null && typeof(UnityEngine.Object).IsAssignableFrom(dataType))
                {
                    var arr = UnityEngine.Resources.FindObjectsOfTypeAll(dataType);
                    if (arr != null)
                    {
                        foreach (var o in arr)
                            SetFloatField(o, "MaxCoolTime", cool);
                    }
                }
            }
            catch (Exception ex) { Bootstrap.Log("AttributeBridge skill cool (" + skillTypeName + "): " + ex.Message); }
        }

        static void SetSkillCoolFromPattern(object pattern, string skillTypeName, float cool)
        {
            if (pattern == null) return;
            try
            {
                var st = AccessTools.Property(pattern.GetType(), "SkillType")?.GetValue(pattern);
                if (st != null && !st.ToString().Equals(skillTypeName, StringComparison.OrdinalIgnoreCase))
                    return;
                var runtime = AccessTools.Property(pattern.GetType(), "Runtime")?.GetValue(pattern)
                              ?? AccessTools.Field(pattern.GetType(), "Runtime")?.GetValue(pattern);
                var baseData = runtime == null ? null : AccessTools.Field(runtime.GetType(), "BaseData")?.GetValue(runtime);
                if (baseData != null)
                    SetFloatField(baseData, "MaxCoolTime", cool);
                // Some patterns keep data directly
                foreach (var name in new[] { "Data", "SkillData", "_data" })
                {
                    var d = AccessTools.Field(pattern.GetType(), name)?.GetValue(pattern)
                            ?? AccessTools.Property(pattern.GetType(), name)?.GetValue(pattern);
                    if (d != null) SetFloatField(d, "MaxCoolTime", cool);
                }
            }
            catch { }
        }

        static void TouchSkillData(object val, string skillTypeName, float cool)
        {
            if (val == null) return;
            if (val is System.Collections.IEnumerable en && !(val is string))
            {
                foreach (var item in en)
                    TouchSkillData(item, skillTypeName, cool);
                return;
            }
            var t = val.GetType().Name;
            if (t.IndexOf("Shuriken", StringComparison.OrdinalIgnoreCase) >= 0
                || t.IndexOf(skillTypeName, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                SetFloatField(val, "MaxCoolTime", cool);
            }
        }

        static void SetBaseStat(object statComponent, string typeName, float value)
        {
            var enumType = AccessTools.TypeByName("StatType");
            if (enumType == null) return;
            object enumVal;
            try { enumVal = Enum.Parse(enumType, typeName); }
            catch { return; }
            var m = AccessTools.Method(statComponent.GetType(), "SetBaseStat");
            m?.Invoke(statComponent, new[] { enumVal, value });
        }

        static void SetFloatField(object obj, string field, float value)
        {
            if (obj == null) return;
            var fi = AccessTools.Field(obj.GetType(), field);
            if (fi == null) return;
            try
            {
                if (fi.FieldType == typeof(int))
                    fi.SetValue(obj, (int)Math.Round(value));
                else if (fi.FieldType == typeof(float))
                    fi.SetValue(obj, value);
                else
                    fi.SetValue(obj, Convert.ChangeType(value, fi.FieldType, CultureInfo.InvariantCulture));
            }
            catch { }
        }
    }
}
