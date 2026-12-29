using System;
using System.Threading;
using System.Globalization;
using System.IO;
using System.Text;
using HarmonyLib;
using UnityEngine;
using Enemy.StateMachine;

namespace InariChinese
{
    /// <summary>
    /// Left-click melee aim assist: snap attack/facing to nearest living enemy in range.
    /// Does NOT affect right-click kunai / throw aiming (cursor aim stays vanilla).
    /// Mouse cursor still moves freely.
    /// </summary>
    public static class AimAssist
    {
        public static bool Enabled = true;
        /// <summary>World-unit search radius. Default 6; edit aim_assist.cfg.</summary>
        public static float Range = 6f;
        /// <summary>nearest | facing</summary>
        public static string Prefer = "nearest";

        static float? _overrideDir;
        static bool _patched;
        public static bool IsPatched => _patched;
        static string _cfgPath;

        static DateTime _cfgMtimeUtc;
        static Thread _watchThread;
        static volatile bool _watchRunning;

        public static void Init(string baseDir)
        {
            _cfgPath = Path.Combine(baseDir, "aim_assist.cfg");
            LoadConfig();
            WriteDefaultConfigIfMissing();
            RememberMtime();
            Bootstrap.Log("AimAssist init enabled=" + Enabled + " range=" + Range + " prefer=" + Prefer + " (hot-reload on)");
            StartWatch();
        }

        static void RememberMtime()
        {
            try { _cfgMtimeUtc = File.Exists(_cfgPath) ? File.GetLastWriteTimeUtc(_cfgPath) : DateTime.MinValue; }
            catch { _cfgMtimeUtc = DateTime.MinValue; }
        }

        public static void ReloadConfig()
        {
            LoadConfig();
            RememberMtime();
            Bootstrap.Log("AimAssist reloaded enabled=" + Enabled + " range=" + Range + " prefer=" + Prefer);
        }

        static void StartWatch()
        {
            if (_watchRunning) return;
            _watchRunning = true;
            _watchThread = new Thread(WatchLoop) { IsBackground = true, Name = "AimAssistCfgWatch" };
            _watchThread.Start();
        }

        static void WatchLoop()
        {
            while (_watchRunning)
            {
                try
                {
                    if (File.Exists(_cfgPath))
                    {
                        var mt = File.GetLastWriteTimeUtc(_cfgPath);
                        if (mt != _cfgMtimeUtc)
                            ReloadConfig();
                    }
                }
                catch (Exception ex) { Bootstrap.Log("AimAssist watch: " + ex.Message); }
                Thread.Sleep(500);
            }
        }

        static void WriteDefaultConfigIfMissing()
        {
            try
            {
                if (File.Exists(_cfgPath)) return;
                var sb = new StringBuilder();
                sb.AppendLine("# INARI left-click aim assist (melee only; right-click kunai unchanged)");
                sb.AppendLine("# enabled: true/false");
                sb.AppendLine("# range: world-unit radius to search for living enemies (default 6)");
                sb.AppendLine("# prefer: nearest | facing (facing = prefer enemy ahead of player when similar distance)");
                sb.AppendLine("enabled=true");
                sb.AppendLine("range=6");
                sb.AppendLine("prefer=nearest");
                File.WriteAllText(_cfgPath, sb.ToString());
            }
            catch (Exception ex) { Bootstrap.Log("AimAssist write cfg: " + ex.Message); }
        }

        static void LoadConfig()
        {
            try
            {
                if (!File.Exists(_cfgPath)) return;
                foreach (var raw in File.ReadAllLines(_cfgPath))
                {
                    var line = raw.Trim();
                    if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
                    var eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    var key = line.Substring(0, eq).Trim().ToLowerInvariant();
                    var val = line.Substring(eq + 1).Trim();
                    if (key == "enabled")
                        Enabled = val == "1" || val.Equals("true", StringComparison.OrdinalIgnoreCase) || val.Equals("yes", StringComparison.OrdinalIgnoreCase);
                    else if (key == "range" && float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out var r) && r > 0.1f)
                        Range = r;
                    else if (key == "prefer")
                        Prefer = val.ToLowerInvariant();
                }
            }
            catch (Exception ex) { Bootstrap.Log("AimAssist LoadConfig: " + ex.Message); }
        }

        static void PatchOne(Harmony harmony, System.Reflection.MethodInfo method, string label, HarmonyMethod prefix = null, HarmonyMethod postfix = null)
        {
            if (method == null)
            {
                Bootstrap.Log("AimAssist skip " + label + " (method null)");
                return;
            }
            try
            {
                harmony.Patch(method, prefix: prefix, postfix: postfix);
                Bootstrap.Log("AimAssist patched " + label);
            }
            catch (Exception ex)
            {
                Bootstrap.Log("AimAssist patch failed " + label + ": " + ex.Message);
            }
        }

        public static void TryPatch(Harmony harmony)
        {
            if (_patched) return;
            if (!Enabled) { Bootstrap.Log("AimAssist disabled by config"); return; }
            try
            {
                // Prefer hooks that do not JIT PlayerAttackPattern.Enter / AnimationParameter.
                // Acquire on left-click Attack input; direction overrides feed AttackMovement / JumpAttack.
                var handleAttack = AccessTools.Method(typeof(PlayerInputController), "HandleAttackPerformed");
                var getDir = AccessTools.Method(typeof(PlayerStateMachine), "GetDirectionInput");
                var getAtk = AccessTools.Method(typeof(PlayerStateMachine), "GetAttackDirection");
                var applyMove = AccessTools.Method(typeof(PlayerAttackPattern), "ApplyAttackMovement",
                    new[] { typeof(PlayerStateMachine), typeof(PlayerState) });
                // Root fix: do NOT patch PlayerAttackPattern.Exit — it calls UnityEngine.Time.get_time (internal).
                // Early Harmony patch of that method caused MissingMethodException and stuck Loading.
                // Confirmed 2026-12-26 on Windows: BaseExit+JumpExit clears override; game reaches main menu.
                var baseExit = AccessTools.Method(typeof(PlayerPattern), "Exit",
                    new[] { typeof(PlayerStateMachine), typeof(PlayerState) });
                var jumpExit = AccessTools.Method(typeof(PlayerJumpAttackPattern), "Exit",
                    new[] { typeof(PlayerStateMachine), typeof(PlayerState) });

                Bootstrap.Log("AimAssist methods HandleAttack=" + (handleAttack != null) +
                    " GetDir=" + (getDir != null) + " GetAtk=" + (getAtk != null) +
                    " ApplyMove=" + (applyMove != null) + " BaseExit=" + (baseExit != null) +
                    " JumpExit=" + (jumpExit != null) + " (skip PlayerAttackPattern.Exit)");

                PatchOne(harmony, handleAttack, "HandleAttackPerformed",
                    postfix: new HarmonyMethod(typeof(AimAssistPatches), nameof(AimAssistPatches.HandleAttackPerformedPostfix)));
                PatchOne(harmony, getDir, "GetDirectionInput",
                    prefix: new HarmonyMethod(typeof(AimAssistPatches), nameof(AimAssistPatches.GetDirectionInputPrefix)));
                PatchOne(harmony, getAtk, "GetAttackDirection",
                    prefix: new HarmonyMethod(typeof(AimAssistPatches), nameof(AimAssistPatches.GetAttackDirectionPrefix)));
                PatchOne(harmony, applyMove, "ApplyAttackMovement",
                    prefix: new HarmonyMethod(typeof(AimAssistPatches), nameof(AimAssistPatches.ApplyAttackMovementPrefix)));
                PatchOne(harmony, baseExit, "PlayerPattern.Exit",
                    postfix: new HarmonyMethod(typeof(AimAssistPatches), nameof(AimAssistPatches.AttackExitPostfix)));
                PatchOne(harmony, jumpExit, "PlayerJumpAttackPattern.Exit",
                    postfix: new HarmonyMethod(typeof(AimAssistPatches), nameof(AimAssistPatches.AttackExitPostfix)));

                _patched = true;
                Bootstrap.Log("AimAssist TryPatch done");
            }
            catch (Exception ex)
            {
                Bootstrap.Log("AimAssist TryPatch failed: " + ex);
            }
        }

        public static void ClearOverride()
        {
            _overrideDir = null;
        }

        public static bool TryGetOverride(out float dir)
        {
            if (_overrideDir.HasValue)
            {
                dir = _overrideDir.Value;
                return true;
            }
            dir = 0f;
            return false;
        }

        public static bool AcquireAndFace(PlayerStateMachine sm)
        {
            if (!Enabled || sm == null) return false;
            try
            {
                if (!TryFindTarget(sm, out float dir, out string name))
                {
                    ClearOverride();
                    return false;
                }
                _overrideDir = dir;
                sm.Flip(dir);
                Bootstrap.Log("AimAssist snap -> " + name + " dir=" + dir);
                return true;
            }
            catch (Exception ex)
            {
                Bootstrap.Log("AimAssist AcquireAndFace: " + ex.Message);
                return false;
            }
        }

        static bool TryFindTarget(PlayerStateMachine sm, out float dir, out string name)
        {
            dir = 0f;
            name = null;
            Vector3 playerPos = sm.Collision2D.GetCenter();
            float face = sm.GetFaceDirection();
            float rangeSq = Range * Range;

            EnemyStateMachine[] enemies = UnityEngine.Object.FindObjectsOfType<EnemyStateMachine>();
            if (enemies == null || enemies.Length == 0) return false;

            EnemyStateMachine best = null;
            float bestScore = float.MaxValue;

            for (int i = 0; i < enemies.Length; i++)
            {
                var e = enemies[i];
                if (e == null || !e.IsSpawned) continue;
                var entity = e.Entity;
                if (entity == null || entity.IsDead) continue;

                Vector3 ep = ((Component)e).transform.position;
                try
                {
                    if (e.Collision2D != null)
                        ep = e.Collision2D.GetCenter();
                }
                catch { }

                float dx = ep.x - playerPos.x;
                float dy = ep.y - playerPos.y;
                float distSq = dx * dx + dy * dy;
                if (distSq > rangeSq) continue;

                float score = distSq;
                if (Prefer == "facing")
                {
                    float side = Mathf.Sign(dx == 0f ? face : dx);
                    if (side != 0f && Mathf.Sign(face) != 0f && side != Mathf.Sign(face))
                        score += rangeSq;
                }

                if (score < bestScore)
                {
                    bestScore = score;
                    best = e;
                    dir = dx == 0f ? (face == 0f ? 1f : face) : Mathf.Sign(dx);
                    if (dir == 0f) dir = 1f;
                    name = ((Component)e).name;
                }
            }

            return best != null;
        }

        public static PlayerStateMachine GetPlayer()
        {
            try
            {
                var gm = Singleton<GameManager>.Instance;
                if (gm == null) return null;
                return gm.PlayerStateMachine;
            }
            catch { return null; }
        }
    }

    public static class AimAssistPatches
    {
        // Left click only (HandleThrowPerformed is separate — kunai untouched).
        public static void HandleAttackPerformedPostfix()
        {
            var sm = AimAssist.GetPlayer();
            if (sm != null)
                AimAssist.AcquireAndFace(sm);
        }

        public static void ApplyAttackMovementPrefix(PlayerStateMachine stateMachine)
        {
            if (!AimAssist.TryGetOverride(out float dir))
                AimAssist.AcquireAndFace(stateMachine);
            else
                stateMachine.Flip(dir);
        }

        public static bool GetDirectionInputPrefix(ref float __result)
        {
            if (AimAssist.TryGetOverride(out float dir))
            {
                __result = dir;
                return false;
            }
            return true;
        }

        public static bool GetAttackDirectionPrefix(ref float __result)
        {
            if (AimAssist.TryGetOverride(out float dir))
            {
                __result = dir;
                return false;
            }
            return true;
        }

        public static void AttackExitPostfix()
        {
            AimAssist.ClearOverride();
        }
    }
}
