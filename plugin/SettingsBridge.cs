using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using HarmonyLib;

namespace InariChinese
{
    /// <summary>
    /// Reads home_menu_bridge.cfg from InariHomeMenu and applies GameSettingData in-process.
    /// Does not open ES3 save files directly. Uses private fields + selective runtime calls
    /// to avoid the SettingChanged → SaveGameSettingData path when possible.
    /// </summary>
    public static class SettingsBridge
    {
        static string _path;
        static Thread _thread;
        static volatile bool _running;

        public static void Init(string baseDir)
        {
            _path = Path.Combine(baseDir, "home_menu_bridge.cfg");
            _running = true;
            _thread = new Thread(Loop) { IsBackground = true, Name = "HomeMenuSettingsBridge" };
            _thread.Start();
            Bootstrap.Log("SettingsBridge watching " + _path);
        }

        static void Loop()
        {
            while (_running)
            {
                try { PollOnce(); }
                catch (Exception ex) { Bootstrap.Log("SettingsBridge: " + ex.Message); }
                Thread.Sleep(500);
            }
        }

        static void PollOnce()
        {
            if (!File.Exists(_path)) return;
            bool apply = false;
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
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
            if (!apply) return;

            if (!TryApply(map))
            {
                Bootstrap.Log("SettingsBridge apply deferred (GameSettingManager not ready)");
                return;
            }

            try
            {
                map["apply"] = "false";
                using (var sw = new StreamWriter(_path, false))
                {
                    sw.WriteLine("# cleared apply after successful consume by SettingsBridge");
                    foreach (var kv in map)
                        sw.WriteLine(kv.Key + "=" + kv.Value);
                }
            }
            catch (Exception ex) { Bootstrap.Log("SettingsBridge clear apply: " + ex.Message); }
        }

        static bool TryApply(Dictionary<string, string> map)
        {
            object gsm;
            object data;
            try
            {
                var gmType = AccessTools.TypeByName("GameManager");
                var singleton = FindSingletonType();
                if (gmType == null || singleton == null) return false;
                var closed = singleton.MakeGenericType(gmType);
                var gm = AccessTools.Property(closed, "Instance")?.GetValue(null);
                if (gm == null) return false;
                gsm = AccessTools.Property(gm.GetType(), "GameSettingManager")?.GetValue(gm);
                if (gsm == null) return false;
                data = AccessTools.Property(gsm.GetType(), "GameSettingData")?.GetValue(gsm);
                if (data == null) return false;
            }
            catch (Exception ex)
            {
                Bootstrap.Log("SettingsBridge resolve: " + ex.Message);
                return false;
            }

            SetField(data, "brightness", map, "brightness");
            SetField(data, "masterVolume", map, "masterVolume");
            SetField(data, "musicVolume", map, "musicVolume");
            SetField(data, "ambienceVolume", map, "ambienceVolume");
            SetField(data, "sfxVolume", map, "sfxVolume");
            SetFieldBool(data, "vSyncOn", map, "vSyncOn");
            SetFieldBool(data, "showDeathCount", map, "showDeathCount");
            SetFieldBool(data, "mouseDirAttack", map, "mouseDirAttack");
            SetField(data, "cameraShakeLevel", map, "cameraShakeLevel");
            SetField(data, "gamepadVibeAmount", map, "gamepadVibeAmount");
            SetField(data, "gamePadDeadZoneSensitivity", map, "gamePadDeadZoneSensitivity");
            SetField(data, "gamePadAimAssistStrength", map, "gamePadAimAssistStrength");
            SetField(data, "gamePadAimSnapStrength", map, "gamePadAimSnapStrength");
            SetFieldInt(data, "screenResolutionIndex", map, "screenResolutionIndex");
            SetFieldString(data, "languageCode", map, "languageCode");
            SetEnumField(data, "frameLimit", map, "frameLimit", "FrameLimit");
            SetEnumField(data, "screenMode", map, "screenMode", "ScreenMode");
            SetEnumField(data, "cameraShakeSetting", map, "cameraShakeSetting", "CameraShakeSetting");

            try
            {
                float master = GetFloatField(data, "masterVolume", 0.7f);
                float music = GetFloatField(data, "musicVolume", 0.7f);
                float amb = GetFloatField(data, "ambienceVolume", 0.7f);
                float sfx = GetFloatField(data, "sfxVolume", 0.7f);
                float bright = GetFloatField(data, "brightness", 0.5f);

                CallSingletonMethod("BGMManager", "SetBGMVolume", music * master);
                CallSingletonMethod("BGMManager", "SetAmbienceVolume", amb * master);
                CallSingletonMethod("FmodSfxPool", "SetSFXVolume", sfx * master);

                AccessTools.Method(gsm.GetType(), "SetBrightness", new[] { typeof(float) })
                    ?.Invoke(gsm, new object[] { bright });

                bool vSync = GetBoolField(data, "vSyncOn", true);
                var frame = GetFieldValue(data, "frameLimit");
                var applyFr = AccessTools.Method(gsm.GetType(), "ApplyFrameRate");
                if (applyFr != null && frame != null)
                {
                    var ps = applyFr.GetParameters();
                    if (ps.Length >= 2)
                        applyFr.Invoke(gsm, new object[] { vSync, frame });
                }
            }
            catch (Exception ex) { Bootstrap.Log("SettingsBridge runtime apply: " + ex.Message); }

            Bootstrap.Log("SettingsBridge applied bridge keys");
            return true;
        }

        static Type FindSingletonType()
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type[] types;
                try { types = asm.GetTypes(); }
                catch { continue; }
                foreach (var t in types)
                {
                    if (t.IsGenericTypeDefinition && t.Name.StartsWith("Singleton", StringComparison.Ordinal))
                        return t;
                }
            }
            return null;
        }

        static void CallSingletonMethod(string typeName, string method, float value)
        {
            var ty = AccessTools.TypeByName(typeName);
            var singleton = FindSingletonType();
            if (ty == null || singleton == null) return;
            var closed = singleton.MakeGenericType(ty);
            var inst = AccessTools.Property(closed, "Instance")?.GetValue(null);
            if (inst == null) return;
            AccessTools.Method(ty, method, new[] { typeof(float) })?.Invoke(inst, new object[] { value });
        }

        static void SetField(object data, string field, Dictionary<string, string> map, string key)
        {
            if (!map.TryGetValue(key, out var val)) return;
            if (!float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out var f)) return;
            AccessTools.Field(data.GetType(), field)?.SetValue(data, f);
        }

        static void SetFieldInt(object data, string field, Dictionary<string, string> map, string key)
        {
            if (!map.TryGetValue(key, out var val)) return;
            if (!int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i)) return;
            AccessTools.Field(data.GetType(), field)?.SetValue(data, i);
        }

        static void SetFieldBool(object data, string field, Dictionary<string, string> map, string key)
        {
            if (!map.TryGetValue(key, out var val)) return;
            bool b = val == "1" || val.Equals("true", StringComparison.OrdinalIgnoreCase);
            AccessTools.Field(data.GetType(), field)?.SetValue(data, b);
        }

        static void SetFieldString(object data, string field, Dictionary<string, string> map, string key)
        {
            if (!map.TryGetValue(key, out var val)) return;
            AccessTools.Field(data.GetType(), field)?.SetValue(data, val);
        }

        static void SetEnumField(object data, string field, Dictionary<string, string> map, string key, string enumTypeName)
        {
            if (!map.TryGetValue(key, out var val)) return;
            var et = AccessTools.TypeByName(enumTypeName);
            if (et == null || !et.IsEnum) return;
            try
            {
                var parsed = Enum.Parse(et, val, true);
                AccessTools.Field(data.GetType(), field)?.SetValue(data, parsed);
            }
            catch { }
        }

        static float GetFloatField(object data, string field, float fallback)
        {
            var fi = AccessTools.Field(data.GetType(), field);
            if (fi == null) return fallback;
            try { return Convert.ToSingle(fi.GetValue(data)); } catch { return fallback; }
        }

        static bool GetBoolField(object data, string field, bool fallback)
        {
            var fi = AccessTools.Field(data.GetType(), field);
            if (fi == null) return fallback;
            try { return Convert.ToBoolean(fi.GetValue(data)); } catch { return fallback; }
        }

        static object GetFieldValue(object data, string field)
        {
            return AccessTools.Field(data.GetType(), field)?.GetValue(data);
        }
    }
}
