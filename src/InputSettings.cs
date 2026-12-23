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
        public bool SpellCheck { get; set; }
        public bool SpellRestore { get; set; }
        public bool AutoCorrect { get; set; }
        public bool AutoCorrectSpelling { get; set; }
        public bool AutoCorrectRepeat { get; set; }
        public bool AutoCorrectPunct { get; set; }
        public bool AutoCorrectUndo { get; set; }
        public bool DoubleSpacePeriod { get; set; }
        public bool ChatShorthand { get; set; }
        public bool DiagnosticLog { get; set; }
        public bool AutoCheckUpdate { get; set; }
        public string LastUpdateCheck { get; set; }
        public string IgnoredWords { get; set; }
        public Dictionary<string, string> CustomCorrections { get; set; }
        public bool AutoCaps { get; set; }
        public bool FreeTone { get; set; }
        public bool SmartSwitch { get; set; }
        public bool FreeLetters { get; set; }
        public bool Decomposed { get; set; }
        public bool MacroEnabled { get; set; }
        public bool MacroUseClipboard { get; set; }
        public bool UseClipboard { get; set; }
        public bool FixAutoComplete { get; set; }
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
        public int AiProvider { get; set; }
        public string AiEndpoint { get; set; }
        public string AiModel { get; set; }
        public string AiApiKey { get; set; }
        public Dictionary<string, bool> AppModes { get; set; }
        public Dictionary<string, string> Macros { get; set; }

        public InputSettings()
        {
            Method = 0;
            ModernTone = true;
            FreeTone = true;
            SpellCheck = true;
            SpellRestore = true;
            AutoCorrect = true;
            AutoCorrectSpelling = true;
            AutoCorrectRepeat = true;
            AutoCorrectPunct = true;
            AutoCorrectUndo = true;
            IgnoredWords = "";
            CustomCorrections = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            MacroEnabled = true;
            FixAutoComplete = true;
            Vietnamese = true;
            EngineOn = true;
            SwitchMods = 3;
            ConvertEnabled = true;
            ConvertMods = 3;
            ConvertKey = 0x75;
            CloseToTray = true;
            AutoCheckUpdate = true;
            LastUpdateCheck = "";
            Excluded = "";
            AiProvider = 0;
            AiEndpoint = "";
            AiModel = "gemini-2.5-flash";
            AiApiKey = "";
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
                if (!File.Exists(FilePath) || new FileInfo(FilePath).Length > Limit) return new InputSettings();
                var data = new JavaScriptSerializer { MaxJsonLength = Limit, RecursionLimit = 8 }
                    .Deserialize<InputSettings>(File.ReadAllText(FilePath, Encoding.UTF8));
                if (data == null) return new InputSettings();
                if (data.Excluded == null) data.Excluded = "";
                if (data.LastUpdateCheck == null) data.LastUpdateCheck = "";
                if (data.IgnoredWords == null) data.IgnoredWords = "";
                var storedCustom = data.CustomCorrections;
                data.CustomCorrections = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                if (storedCustom != null)
                    foreach (var pair in storedCustom) data.CustomCorrections[pair.Key] = pair.Value;
                if (data.AiEndpoint == null) data.AiEndpoint = "";
                if (data.AiModel == null) data.AiModel = "gemini-2.5-flash";
                if (data.AiApiKey == null) data.AiApiKey = "";
                data.AiProvider = Math.Max(0, Math.Min(3, data.AiProvider));
                var storedModes = data.AppModes;
                data.AppModes = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                if (storedModes != null)
                    foreach (var pair in storedModes) data.AppModes[pair.Key] = pair.Value;
                if (data.Macros == null) data.Macros = new Dictionary<string, string>(StringComparer.Ordinal);
                data.Method = Math.Max(0, Math.Min(3, data.Method));
                data.ThemeMode = Math.Max(0, Math.Min(2, data.ThemeMode));
                data.SwitchMods &= 15;
                data.ConvertMods &= 15;
                return data;
            }
            catch (Exception) { return new InputSettings(); }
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
