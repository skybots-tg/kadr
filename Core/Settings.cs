using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Kadr.Core
{
    public sealed class Settings
    {
        public bool SaveToFolder { get; set; } = true;
        public string Folder { get; set; } = DefaultFolder();
        public bool CopyToClipboard { get; set; } = true;
        public bool WindowShadow { get; set; } = true;
        /// <summary>0 — classic macOS (10 pt corners), 1 — macOS 26 (rounder).</summary>
        public int WindowCorners { get; set; } = 1;
        /// <summary>0 — PNG, 1 — JPEG (transparent window shots stay PNG).</summary>
        public int FileFormat { get; set; }
        /// <summary>0 — maximum, 1 — high, 2 — compact.</summary>
        public int JpegQuality { get; set; } = 1;
        /// <summary>Video: 0 — maximum, 1 — high, 2 — compact.</summary>
        public int VideoQuality { get; set; } = 1;
        public int VideoFps { get; set; } = 60;
        public bool RecordSystemSound { get; set; } = true;
        public bool RecordMicrophone { get; set; }
        public bool RecordCountdown { get; set; } = true;
        public bool RecordCursor { get; set; } = true;
        public bool RecordClicks { get; set; }
        /// <summary>The area filmed last, "x,y,width,height" in screen pixels.</summary>
        public string LastRecordArea { get; set; }
        /// <summary>The recording hotkey was offered once; after that it is the user's to keep or remove.</summary>
        public bool RecordHotkeyAdded { get; set; }
        public bool PlaySound { get; set; } = true;
        public bool ShowThumbnail { get; set; } = true;
        public bool ShowMagnifier { get; set; } = true;
        public bool FirstRunDone { get; set; }
        public bool AutoUpdate { get; set; } = true;
        /// <summary>null — follow Windows, "ru" or "en".</summary>
        public string Language { get; set; }
        public DateTime LastUpdateCheck { get; set; }
        public string UpdateNotes { get; set; }

        public string LastColor { get; set; } = "#FF3B30";
        public int LastSize { get; set; } = 1;
        public int TextStyle { get; set; } = 0;
        public int BlurKind { get; set; } = 1;
        public bool AutoStartInitialized { get; set; }
        public List<HotkeyBinding> Hotkeys { get; set; }
        public bool HotkeysCustomized { get; set; }

        internal static string TestDir;
        internal static string Dir => TestDir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Kadr");
        static string FilePath => Path.Combine(Dir, "settings.json");

        public static Settings Current { get; private set; } = new Settings();

        public static string DefaultFolder() =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");

        public static void Load()
        {
            try
            {
                if (File.Exists(FilePath))
                    Current = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
            }
            catch (Exception ex)
            {
                App.Log(ex);
                Current = new Settings();
                try { File.Copy(FilePath, FilePath + ".broken", true); } catch { } // keep the old file for a manual rescue
            }
            if (string.IsNullOrWhiteSpace(Current.Folder)) Current.Folder = DefaultFolder();
            Kadr.Core.Hotkeys.Normalize(Current);
            L.Apply(Current.Language);
        }

        /// <summary>After an uninstall nothing may write the settings back.</summary>
        public static bool Discarded { get; set; }

        public static void Save()
        {
            if (Discarded) return;
            try
            {
                Directory.CreateDirectory(Dir);
                // write aside and swap: a power cut halfway through must not wipe the settings
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(Current, new JsonSerializerOptions { WriteIndented = true }));
                File.Move(tmp, FilePath, true);
            }
            catch (Exception ex) { App.Log(ex); }
        }
    }
}
