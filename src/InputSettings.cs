using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace ICTCKey
{
    // Cấu hình bộ gõ, lưu trong %LOCALAPPDATA%\ICTC\ICTCKey\settings.json.
    internal sealed class InputSettings
    {
        public int Method { get; set; }
        public bool ModernTone { get; set; }
        public bool SpellRestore { get; set; }
        public bool AutoCaps { get; set; }
        public bool FreeTone { get; set; }
        public bool SmartSwitch { get; set; }
        public bool FreeLetters { get; set; }
        public bool Decomposed { get; set; }
        public bool MacroEnabled { get; set; }
        public int SwitchMods { get; set; }
        public int SwitchKey { get; set; }
        public bool ConvertEnabled { get; set; }
        public int ConvertMods { get; set; }
        public int ConvertKey { get; set; }
        public int ConvertMode { get; set; }
        public bool Beep { get; set; }
        public int ThemeMode { get; set; }
        public bool QuickTelex { get; set; }
        public bool MacroInEnglish { get; set; }
        public bool OffNonUs { get; set; }
        public bool Vietnamese { get; set; }
        public bool EngineOn { get; set; }
        public bool StartMinimized { get; set; }
        public bool CloseToTray { get; set; }
        public string Excluded { get; set; }
        public Dictionary<string, bool> AppModes { get; set; }
        public Dictionary<string, string> Macros { get; set; }

        public InputSettings()
        {
            Method = 0;
            ModernTone = true;
            SpellRestore = true;
            MacroEnabled = true;
            Vietnamese = true;
            SwitchMods = 3;
            ConvertEnabled = true;
            ConvertMods = 3;
            ConvertKey = 0x75;
            CloseToTray = true;
            Excluded = "";
            AppModes = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            Macros = new Dictionary<string, string>(StringComparer.Ordinal);
        }

        private const int Limit = 2 * 1024 * 1024;
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunName = "ICTCKey";

        public static readonly string FilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ICTC", "ICTCKey", "settings.json");

        public static InputSettings Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return ReadPreviousSettings();
                if (new FileInfo(FilePath).Length > Limit) return new InputSettings();
                var data = new JavaScriptSerializer { MaxJsonLength = Limit, RecursionLimit = 8 }
                    .Deserialize<InputSettings>(File.ReadAllText(FilePath, Encoding.UTF8));
                if (data == null) return new InputSettings();
                if (data.Excluded == null) data.Excluded = "";
                var storedModes = data.AppModes;
                data.AppModes = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                if (storedModes != null)
                    foreach (var pair in storedModes) data.AppModes[pair.Key] = pair.Value;
                if (data.Macros == null) data.Macros = new Dictionary<string, string>(StringComparer.Ordinal);
                data.Method = Math.Max(0, Math.Min(2, data.Method));
                data.ThemeMode = Math.Max(0, Math.Min(2, data.ThemeMode));
                data.SwitchMods &= 15;
                data.ConvertMods &= 15;
                return data;
            }
            catch (Exception) { return new InputSettings(); }
        }

        private static InputSettings ReadPreviousSettings()
        {
            var settings = new InputSettings();
            var config = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "BoGo", "config.toml");
            if (!File.Exists(config) || new FileInfo(config).Length > Limit) return settings;

            // 0.4 emitted scalar settings and escaped single-line macro values.
            var sections = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
            Dictionary<string, string> entries = null;
            var header = new Regex(@"^\s*\[([a-z_]+)\]\s*(?:#.*)?$");
            var keyValue = new Regex("^[ \\t]*[\\\"']?([a-zA-Z0-9_]+)[\\\"']?\\s*=\\s*(.+)$");
            string multiline = null;
            foreach (string line in File.ReadLines(config))
            {
                if (multiline != null)
                {
                    if (line.Contains(multiline)) multiline = null;
                    continue;
                }
                var assignment = keyValue.Match(line);
                if (assignment.Success)
                {
                    string value = assignment.Groups[2].Value.Trim();
                    string marker = value.StartsWith("\"\"\"") ? "\"\"\"" : value.StartsWith("'''") ? "'''" : null;
                    if (marker != null)
                    {
                        if (value.IndexOf(marker, 3, StringComparison.Ordinal) < 0) multiline = marker;
                        continue;
                    }
                    if (entries != null) entries[assignment.Groups[1].Value] = value;
                }
                else if (line.TrimStart().StartsWith("[", StringComparison.Ordinal))
                {
                    var section = header.Match(line);
                    entries = section.Success ? new Dictionary<string, string>(StringComparer.Ordinal) : null;
                    if (entries != null) sections[section.Groups[1].Value] = entries;
                }
            }

            Dictionary<string, string> input, features, macros;
            string valueText;
            if (sections.TryGetValue("input", out input))
            {
                if (input.TryGetValue("method", out valueText))
                {
                    var method = valueText.Trim('\'', '"');
                    settings.Method = method == "vni" ? 1 : method == "simple_telex" ? 2 : 0;
                }
                settings.Decomposed = input.TryGetValue("code_table", out valueText) && valueText == "3";
            }
            if (sections.TryGetValue("features", out features))
            {
                settings.ModernTone = ReadBoolean(features, "modern_ortho", settings.ModernTone);
                settings.SpellRestore = ReadBoolean(features, "spell_check", settings.SpellRestore);
                settings.AutoCaps = ReadBoolean(features, "auto_caps", settings.AutoCaps);
                settings.SmartSwitch = ReadBoolean(features, "smart_switch", settings.SmartSwitch);
                settings.FreeLetters = ReadBoolean(features, "allow_zwjf", settings.FreeLetters);
                settings.MacroEnabled = ReadBoolean(features, "macro_enabled", settings.MacroEnabled);
            }
            if (sections.TryGetValue("macros", out macros))
            {
                var serializer = new JavaScriptSerializer();
                foreach (var macro in macros)
                {
                    if (settings.Macros.Count == 2000) break;
                    if (!Regex.IsMatch(macro.Key, "^[A-Za-z][A-Za-z0-9]{0,31}$")) continue;
                    string body;
                    try
                    {
                        if (macro.Value.StartsWith("'") && macro.Value.EndsWith("'") && macro.Value.Length >= 2)
                            body = macro.Value.Substring(1, macro.Value.Length - 2);
                        else body = serializer.Deserialize<string>(macro.Value);
                    }
                    catch (ArgumentException) { continue; }
                    catch (InvalidOperationException) { continue; }
                    if (!String.IsNullOrWhiteSpace(body) && Encoding.UTF8.GetByteCount(body) <= 20480)
                        settings.Macros[macro.Key] = body;
                }
            }
            return settings;
        }

        private static bool ReadBoolean(Dictionary<string, string> section, string key, bool fallback)
        {
            string stored;
            bool value;
            return section.TryGetValue(key, out stored) && Boolean.TryParse(stored, out value) ? value : fallback;
        }

        public void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            WorkspaceFiles.WriteAtomic(FilePath,
                new JavaScriptSerializer { MaxJsonLength = Limit, RecursionLimit = 8 }.Serialize(this), Limit);
        }

        public static bool RunAtStartup
        {
            get
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                    return key != null && key.GetValue(RunName) != null;
            }
            set
            {
                using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value) key.SetValue(RunName, "\"" + Assembly.GetExecutingAssembly().Location + "\" --tray");
                    else key.DeleteValue(RunName, false);
                }
            }
        }

        public bool IsExcluded(string exe)
        {
            if (String.IsNullOrEmpty(exe) || String.IsNullOrWhiteSpace(Excluded)) return false;
            foreach (string part in Excluded.Split(new[] { ',', ';', '\n', '\r', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string name = part.Trim();
                if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - 4);
                if (String.Equals(name, exe, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }
    }
}
