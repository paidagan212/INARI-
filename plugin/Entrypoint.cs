using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Metadata;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;

namespace Doorstop
{
    public static class Entrypoint
    {
        public static void Start()
        {
            try
            {
                var dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? ".";
                InariChinese.Bootstrap.Init(dir);
            }
            catch (Exception ex)
            {
                try
                {
                    var dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? ".";
                    File.AppendAllText(Path.Combine(dir, "inari_chinese_boot.log"), "FATAL " + ex + "\n");
                }
                catch { }
            }
        }
    }
}

namespace InariChinese
{
    public static class Bootstrap
    {
        internal static string BaseDir;
        internal static Dictionary<long, string> ById = new Dictionary<long, string>();
        internal static Dictionary<string, string> ByKey = new Dictionary<string, string>(StringComparer.Ordinal);
        internal static Locale ZhLocale;
        internal static bool LocaleReady;
        internal static bool PatchedLoc;
        internal static bool PatchedRuntime;
        internal static bool FontsReady;
        internal static readonly object LogLock = new object();
        static Harmony _harmony;
        internal static Harmony HarmonyInstance => _harmony;

        public static void Init(string dir)
        {
            BaseDir = dir;
            try { File.WriteAllText(Path.Combine(BaseDir, "inari_chinese_boot.log"), DateTime.Now.ToString("s") + " Init\n"); } catch { }
            LoadTranslations();
            AimAssist.Init(BaseDir);
            SettingsBridge.Init(BaseDir);
            AttributeBridge.Init(BaseDir);
            StartHomeMenu();
            Log("translations by_id=" + ById.Count + " by_key=" + ByKey.Count);
            _harmony = new Harmony("inari.chinese.localization");
            TryPatchLocalization();
            TryPatchRuntime();
            AppDomain.CurrentDomain.AssemblyLoad += (sender, args) =>
            {
                var name = args.LoadedAssembly.GetName().Name;
                if (name == "Unity.Localization" || name == "UnityEngine.CoreModule")
                    TryPatchLocalization();
                if (name == "Inari.Runtime")
                    TryPatchRuntime();
                if (name == "Unity.TextMeshPro")
                    TryPatchLocalization();
            };
            var t = new Thread(PatchWatchThread) { IsBackground = true, Name = "InariChinesePatchWatch" };
            t.Start();
        }


        static void StartHomeMenu()
        {
            try
            {
                foreach (var proc in System.Diagnostics.Process.GetProcessesByName("InariHomeMenu"))
                {
                    Log("Home menu already running pid=" + proc.Id);
                    return;
                }
                var exe = Path.GetFullPath(Path.Combine(BaseDir, "..", "InariHomeMenu", "overlay", "bin", "Release", "net8.0-windows", "InariHomeMenu.exe"));
                if (!File.Exists(exe))
                {
                    Log("Home menu exe missing: " + exe);
                    return;
                }
                var psi = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = exe,
                    WorkingDirectory = Path.GetDirectoryName(exe),
                    UseShellExecute = true,
                };
                System.Diagnostics.Process.Start(psi);
                Log("Home menu started: " + exe);
            }
            catch (Exception ex)
            {
                Log("Home menu start failed: " + ex.Message);
            }
        }

        static void PatchWatchThread()
        {
            for (int i = 0; i < 600 && !(PatchedLoc && PatchedRuntime); i++)
            {
                try { TryPatchLocalization(); TryPatchRuntime(); }
                catch (Exception ex) { if (i % 50 == 0) Log("patch watch: " + ex.Message); }
                Thread.Sleep(50);
            }
            Log("patch watch done. loc=" + PatchedLoc + " runtime=" + PatchedRuntime);
        }

        static bool HasAssembly(string name)
        {
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                if (a.GetName().Name == name) return true;
            return false;
        }

        internal static void TryPatchLocalization()
        {
            if (PatchedLoc) return;
            if (!HasAssembly("Unity.Localization") || !HasAssembly("UnityEngine.CoreModule")) return;
            try
            {
                var addLocale = AccessTools.Method(typeof(LocalesProvider), "AddLocale", new[] { typeof(Locale) });
                var gen = AccessTools.Method(typeof(LocalizedStringDatabase), "GenerateLocalizedString");
                var getSelected = AccessTools.PropertyGetter(typeof(LocalizationSettings), "SelectedLocale");
                var setSelected = AccessTools.PropertySetter(typeof(LocalizationSettings), "SelectedLocale");
                Log("methods addLocale=" + (addLocale != null) + " gen=" + (gen != null) + " getSel=" + (getSelected != null) + " setSel=" + (setSelected != null));
                if (addLocale != null)
                    _harmony.Patch(addLocale, postfix: new HarmonyMethod(typeof(Patches), nameof(Patches.AddLocalePostfix)));
                if (gen != null)
                {
                    _harmony.Patch(gen, prefix: new HarmonyMethod(typeof(Patches), nameof(Patches.GenerateLocalizedStringPrefix)));
                    _harmony.Patch(gen, postfix: new HarmonyMethod(typeof(Patches), nameof(Patches.GenerateLocalizedStringPostfix)));
                }
                if (getSelected != null)
                    _harmony.Patch(getSelected, postfix: new HarmonyMethod(typeof(Patches), nameof(Patches.SelectedLocalePostfix)));
                if (setSelected != null)
                    _harmony.Patch(setSelected, postfix: new HarmonyMethod(typeof(Patches), nameof(Patches.SelectedLocaleSetPostfix)));
                var untranslated = AccessTools.Method(typeof(LocalizedStringDatabase), "ProcessUntranslatedText");
                Log("ProcessUntranslatedText=" + (untranslated != null));
                if (untranslated != null)
                    _harmony.Patch(untranslated, prefix: new HarmonyMethod(typeof(Patches), nameof(Patches.ProcessUntranslatedTextPrefix)));

                // Font hooks (optional if TMP not loaded yet — retry later)
                TryPatchFonts();

                PatchedLoc = true;
                Log("Localization patches applied");
            }
            catch (Exception ex) { Log("TryPatchLocalization failed: " + ex); }
        }

        internal static void TryPatchFonts()
        {
            try
            {
                if (!HasAssembly("Unity.TextMeshPro") || !HasAssembly("Inari.Runtime")) return;
                var getFont = AccessTools.Method(typeof(LocalizedUtil), "GetFont", new[] { typeof(string) });
                var getDlg = AccessTools.Method(typeof(LocalizedUtil), "GetDialogueFont");
                var getUi = AccessTools.Method(typeof(LocalizedUtil), "GetUIFont", new[] { typeof(bool) });
                Log("font methods GetFont=" + (getFont != null) + " GetDialogueFont=" + (getDlg != null) + " GetUIFont=" + (getUi != null));
                if (getFont != null)
                    _harmony.Patch(getFont, prefix: new HarmonyMethod(typeof(Patches), nameof(Patches.GetFontPrefix)));
                if (getDlg != null)
                    _harmony.Patch(getDlg, prefix: new HarmonyMethod(typeof(Patches), nameof(Patches.GetDialogueFontPrefix)));
                if (getUi != null)
                    _harmony.Patch(getUi, prefix: new HarmonyMethod(typeof(Patches), nameof(Patches.GetUIFontPrefix)));
            }
            catch (Exception ex) { Log("TryPatchFonts: " + ex); }
        }

        internal static void TryPatchRuntime()
        {
            if (PatchedRuntime) return;
            if (!HasAssembly("Inari.Runtime")) return;
            try
            {
                var takeFocus = AccessTools.Method(typeof(MainMenuUI), "TakeFocus");
                var changeLang = AccessTools.Method(typeof(MainMenuUI), "ChangeLanguage", new[] { typeof(int) });
                Log("runtime methods TakeFocus=" + (takeFocus != null) + " ChangeLanguage=" + (changeLang != null));
                if (takeFocus != null)
                    _harmony.Patch(takeFocus, prefix: new HarmonyMethod(typeof(Patches), nameof(Patches.MainMenuTakeFocusPrefix)));
                if (changeLang != null)
                    _harmony.Patch(changeLang, postfix: new HarmonyMethod(typeof(Patches), nameof(Patches.ChangeLanguagePostfix)));
                TryPatchFonts();
                AimAssist.TryPatch(_harmony);
                // Do NOT touch EnemyStateMachine / EnemyFighter here: startup is too early.
                // AttributeBridge patches enemy getters from MainMenuUI.TakeFocus instead.
                PatchedRuntime = true;
                Log("Runtime patches applied");
            }
            catch (Exception ex) { Log("TryPatchRuntime failed: " + ex); }
        }

        static void LoadTranslations()
        {
            try
            {
                string path = Path.Combine(BaseDir, "translations.json");
                if (!File.Exists(path)) { Log("MISSING " + path); return; }
                JObject root = JObject.Parse(File.ReadAllText(path));
                JObject byId = root["by_id"] as JObject;
                if (byId != null)
                    foreach (var prop in byId)
                        if (long.TryParse(prop.Key, out long id))
                            ById[id] = prop.Value.ToString();
                JObject byKey = root["by_key"] as JObject;
                if (byKey != null)
                    foreach (var prop in byKey)
                        ByKey[prop.Key] = prop.Value.ToString();
            }
            catch (Exception ex) { Log("LoadTranslations: " + ex); }
        }

        internal static void Log(string msg)
        {
            try
            {
                lock (LogLock)
                    File.AppendAllText(Path.Combine(BaseDir ?? ".", "inari_chinese_boot.log"),
                        DateTime.Now.ToString("s") + " " + msg + "\n");
            }
            catch { }
        }

        internal static void RegisterChineseLocale()
        {
            if (LocaleReady) return;
            try
            {
                var provider = LocalizationSettings.AvailableLocales;
                if (provider == null) { Log("Register: provider null"); return; }

                Locale existing = null;
                try { existing = provider.GetLocale("zh-Hans"); } catch { }
                if (existing != null)
                {
                    ZhLocale = existing;
                    LocaleReady = true;
                    Log("zh-Hans already present");
                    EnsureCjkFontFallbacks();
                    return;
                }

                int count = 0;
                try { count = provider.Locales != null ? provider.Locales.Count : 0; }
                catch (Exception ex) { Log("Register: Locales access " + ex.Message); return; }
                if (count == 0) { Log("Register: no locales yet"); return; }

                Log("Register: creating zh-Hans, existingLocales=" + count);
                ZhLocale = Locale.CreateLocale("zh-Hans");
                ZhLocale.LocaleName = "中文";
                ZhLocale.name = "Chinese (zh-Hans)";
                ZhLocale.SortOrder = 2;

                // Asset/font fallback to Korean (CJK fonts with LXGWWenKaiKR).
                // Chinese strings still come from our GenerateLocalizedString / ProcessUntranslatedText hooks.
                try
                {
                    Locale ko = provider.GetLocale("ko");
                    if (ko != null)
                        ZhLocale.Metadata.AddMetadata(new FallbackLocale(ko));
                    else
                    {
                        Locale en = provider.GetLocale("en");
                        if (en != null)
                            ZhLocale.Metadata.AddMetadata(new FallbackLocale(en));
                    }
                }
                catch (Exception ex) { Log("FallbackLocale: " + ex.Message); }

                LocaleReady = true;
                provider.AddLocale(ZhLocale);
                Log("Registered zh-Hans. count=" + provider.Locales.Count);
                foreach (var loc in provider.Locales)
                    if (loc != null)
                        Log("  locale " + loc.Identifier.Code + " / " + loc.LocaleName);
                EnsureCjkFontFallbacks();
            }
            catch (Exception ex)
            {
                LocaleReady = false;
                Log("RegisterChineseLocale: " + ex);
            }
        }

        // Attach Korean/LXGW fonts as TMP fallbacks so LiberationSans can draw CJK.
        internal static void EnsureCjkFontFallbacks()
        {
            try
            {
                var provider = LocalizationSettings.AvailableLocales;
                Locale ko = provider != null ? provider.GetLocale("ko") : null;
                if (ko == null) { Log("EnsureCjk: no ko locale"); return; }

                var cjk = new List<TMP_FontAsset>();
                void Collect(TMP_FontAsset f)
                {
                    if (f == null) return;
                    if (!cjk.Contains(f)) cjk.Add(f);
                    var table = f.fallbackFontAssetTable;
                    if (table == null) return;
                    for (int i = 0; i < table.Count; i++)
                    {
                        var fb = table[i];
                        if (fb != null && !cjk.Contains(fb))
                            cjk.Add(fb);
                    }
                }

                try
                {
                    Collect(LocalizationSettings.AssetDatabase.GetLocalizedAsset<TMP_FontAsset>(
                        (TableReference)"FontTable", (TableEntryReference)"DLG_Font", ko));
                    Collect(LocalizationSettings.AssetDatabase.GetLocalizedAsset<TMP_FontAsset>(
                        (TableReference)"FontTable", (TableEntryReference)"DLG_NameFont", ko));
                    Collect(LocalizationSettings.AssetDatabase.GetLocalizedAsset<TMP_FontAsset>(
                        (TableReference)"FontTable", (TableEntryReference)"STORY_Font1", ko));
                }
                catch (Exception ex) { Log("EnsureCjk load ko fonts: " + ex.Message); }

                if (cjk.Count == 0) { Log("EnsureCjk: no cjk font assets"); return; }

                // Global TMP fallback list
                try
                {
                    var global = TMP_Settings.fallbackFontAssets;
                    if (global != null)
                    {
                        int added = 0;
                        foreach (var f in cjk)
                        {
                            if (f != null && !global.Contains(f))
                            {
                                global.Add(f);
                                added++;
                            }
                        }
                        Log("EnsureCjk TMP_Settings fallbacks +" + added + " totalSources=" + cjk.Count);
                    }
                    else Log("EnsureCjk TMP_Settings.fallbackFontAssets null");
                }
                catch (Exception ex) { Log("EnsureCjk TMP_Settings: " + ex.Message); }

                // LiberationSans / English SDF fonts used by main menu Text (TMP) objects
                int liber = 0;
                foreach (var font in UnityEngine.Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
                {
                    if (font == null) continue;
                    string n = font.name ?? "";
                    bool target =
                        n.IndexOf("LiberationSans", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("SDF_English", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("Eulyoo1945-Regular SDF_English", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!target) continue;
                    if (font.fallbackFontAssetTable == null)
                        font.fallbackFontAssetTable = new List<TMP_FontAsset>();
                    foreach (var f in cjk)
                    {
                        if (f != null && !font.fallbackFontAssetTable.Contains(f))
                            font.fallbackFontAssetTable.Add(f);
                    }
                    liber++;
                    Log("EnsureCjk patched font asset: " + n);
                }
                FontsReady = true;
                Log("EnsureCjk done liberPatched=" + liber + " cjkSources=" + cjk.Count);
            }
            catch (Exception ex) { Log("EnsureCjkFontFallbacks: " + ex); }
        }

        internal static TMP_FontAsset GetKoreanFont(string fontKey)
        {
            try
            {
                var ko = LocalizationSettings.AvailableLocales?.GetLocale("ko");
                if (ko == null) return null;
                return LocalizationSettings.AssetDatabase.GetLocalizedAsset<TMP_FontAsset>(
                    (TableReference)"FontTable", (TableEntryReference)fontKey, ko);
            }
            catch { return null; }
        }

        internal static void ApplyMarkerCommands()
        {
            try
            {
                RegisterChineseLocale();
                string selectZh = Path.Combine(BaseDir, "select_zh.once");
                string cycle = Path.Combine(BaseDir, "cycle.once");
                if (File.Exists(selectZh))
                {
                    File.Delete(selectZh);
                    if (ZhLocale != null)
                    {
                        LocalizationSettings.SelectedLocale = ZhLocale;
                        Log("select_zh.once -> SelectedLocale=zh-Hans");
                        EnsureCjkFontFallbacks();
                    }
                }
                if (File.Exists(cycle))
                {
                    File.Delete(cycle);
                    var locales = LocalizationSettings.AvailableLocales?.Locales;
                    if (locales != null && locales.Count > 0)
                    {
                        var cur = LocalizationSettings.SelectedLocale;
                        int idx = Math.Max(0, locales.IndexOf(cur));
                        int next = (idx + 1) % locales.Count;
                        LocalizationSettings.SelectedLocale = locales[next];
                        Log("cycle.once -> " + locales[next].Identifier.Code);
                        if (IsChinese(locales[next])) EnsureCjkFontFallbacks();
                    }
                }
            }
            catch (Exception ex) { Log("ApplyMarkerCommands: " + ex); }
        }

        internal static bool IsChinese(Locale locale)
        {
            if (locale == null) return false;
            string code = locale.Identifier.Code;
            return !string.IsNullOrEmpty(code) && code.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
        }

        internal static bool TryGetZh(StringTableEntry entry, TableEntryReference entryRef, out string zh)
        {
            zh = null;
            if (entry != null)
            {
                long id = entry.KeyId;
                if (id != 0 && ById.TryGetValue(id, out zh) && !string.IsNullOrEmpty(zh))
                    return true;
                string key = entry.Key;
                if (!string.IsNullOrEmpty(key) && ByKey.TryGetValue(key, out zh) && !string.IsNullOrEmpty(zh))
                    return true;
            }
            try
            {
                long kid = entryRef.KeyId;
                if (kid != 0 && ById.TryGetValue(kid, out zh) && !string.IsNullOrEmpty(zh))
                    return true;
            }
            catch { }
            try
            {
                string key2 = entryRef.Key;
                if (!string.IsNullOrEmpty(key2) && ByKey.TryGetValue(key2, out zh) && !string.IsNullOrEmpty(zh))
                    return true;
            }
            catch { }
            return false;
        }

        internal static bool TryGetZhKeyId(string key, long keyId, out string zh)
        {
            zh = null;
            if (keyId != 0 && ById.TryGetValue(keyId, out zh) && !string.IsNullOrEmpty(zh))
                return true;
            if (!string.IsNullOrEmpty(key) && ByKey.TryGetValue(key, out zh) && !string.IsNullOrEmpty(zh))
                return true;
            return false;
        }
    }

    public static class Patches
    {
        public static void AddLocalePostfix(Locale locale)
        {
            try
            {
                Bootstrap.Log("AddLocale postfix: " + (locale != null ? locale.Identifier.Code : "null") + " ready=" + Bootstrap.LocaleReady);
                if (Bootstrap.LocaleReady) return;
                var locales = LocalizationSettings.AvailableLocales?.Locales;
                if (locales != null && locales.Count >= 2)
                    Bootstrap.RegisterChineseLocale();
            }
            catch (Exception ex) { Bootstrap.Log("AddLocalePostfix: " + ex); }
        }

        public static void SelectedLocalePostfix()
        {
            try
            {
                if (!Bootstrap.LocaleReady)
                    Bootstrap.RegisterChineseLocale();
            }
            catch (Exception ex) { Bootstrap.Log("SelectedLocalePostfix: " + ex); }
        }

        public static void SelectedLocaleSetPostfix(Locale value)
        {
            try
            {
                if (!Bootstrap.LocaleReady)
                    Bootstrap.RegisterChineseLocale();
                if (Bootstrap.IsChinese(value) || Bootstrap.IsChinese(LocalizationSettings.SelectedLocale))
                    Bootstrap.EnsureCjkFontFallbacks();
            }
            catch (Exception ex) { Bootstrap.Log("SelectedLocaleSetPostfix: " + ex); }
        }

        public static void MainMenuTakeFocusPrefix()
        {
            try
            {
                Bootstrap.Log("MainMenuUI.TakeFocus prefix");
                AttributeBridge.OnGameReady(Bootstrap.HarmonyInstance, "MainMenuUI.TakeFocus");
                Bootstrap.RegisterChineseLocale();
                Bootstrap.ApplyMarkerCommands();
                if (Bootstrap.IsChinese(LocalizationSettings.SelectedLocale))
                    Bootstrap.EnsureCjkFontFallbacks();
            }
            catch (Exception ex) { Bootstrap.Log("TakeFocusPrefix: " + ex); }
        }

        public static void ChangeLanguagePostfix(bool __result)
        {
            try
            {
                AttributeBridge.OnGameReady(Bootstrap.HarmonyInstance, "MainMenuUI.ChangeLanguage");
                Bootstrap.Log("ChangeLanguage done result=" + __result + " sel=" +
                    (LocalizationSettings.SelectedLocale != null ? LocalizationSettings.SelectedLocale.Identifier.Code : "null"));
                if (Bootstrap.IsChinese(LocalizationSettings.SelectedLocale))
                    Bootstrap.EnsureCjkFontFallbacks();
            }
            catch (Exception ex) { Bootstrap.Log("ChangeLanguagePostfix: " + ex); }
        }

        static bool WantChinese(Locale locale)
        {
            if (Bootstrap.IsChinese(locale)) return true;
            try { return Bootstrap.IsChinese(LocalizationSettings.SelectedLocale); }
            catch { return false; }
        }

        public static bool ProcessUntranslatedTextPrefix(
            string key,
            long keyId,
            TableReference tableReference,
            StringTable table,
            Locale locale,
            ref string __result)
        {
            if (!WantChinese(locale))
                return true;
            if (!Bootstrap.TryGetZhKeyId(key, keyId, out string zh))
            {
                Bootstrap.Log("untranslated miss key=" + key + " id=" + keyId);
                return true;
            }
            __result = zh;
            return false;
        }

        public static bool GenerateLocalizedStringPrefix(
            StringTable table,
            StringTableEntry entry,
            TableReference tableReference,
            TableEntryReference tableEntryReference,
            Locale locale,
            IList<object> arguments,
            ref string __result)
        {
            if (!WantChinese(locale))
                return true;
            if (!Bootstrap.TryGetZh(entry, tableEntryReference, out string zh))
                return true;
            try
            {
                if (arguments != null && arguments.Count > 0 && LocalizationSettings.StringDatabase != null
                    && LocalizationSettings.StringDatabase.SmartFormatter != null)
                    __result = LocalizationSettings.StringDatabase.SmartFormatter.Format(zh, arguments);
                else
                    __result = zh;
            }
            catch { __result = zh; }
            return false;
        }

        public static void GenerateLocalizedStringPostfix(
            StringTable table,
            StringTableEntry entry,
            TableReference tableReference,
            TableEntryReference tableEntryReference,
            Locale locale,
            IList<object> arguments,
            ref string __result)
        {
            if (!WantChinese(locale)) return;
            if (!Bootstrap.TryGetZh(entry, tableEntryReference, out string zh)) return;
            __result = zh;
        }

        public static bool GetFontPrefix(string fontKey, ref TMP_FontAsset __result)
        {
            if (!Bootstrap.IsChinese(LocalizationSettings.SelectedLocale))
                return true;
            var font = Bootstrap.GetKoreanFont(fontKey);
            if (font == null) return true;
            __result = font;
            return false;
        }

        public static bool GetDialogueFontPrefix(ref TMP_FontAsset __result)
        {
            if (!Bootstrap.IsChinese(LocalizationSettings.SelectedLocale))
                return true;
            var font = Bootstrap.GetKoreanFont("DLG_Font");
            if (font == null) return true;
            __result = font;
            return false;
        }

        public static bool GetUIFontPrefix(bool isTitle, ref TMP_FontAsset __result)
        {
            if (!Bootstrap.IsChinese(LocalizationSettings.SelectedLocale))
                return true;
            var font = Bootstrap.GetKoreanFont(isTitle ? "DLG_NameFont" : "DLG_Font");
            if (font == null) return true;
            __result = font;
            return false;
        }
    }
}
