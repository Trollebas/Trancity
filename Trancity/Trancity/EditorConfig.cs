using Common;
using Engine;
using System;
using System.IO;
using System.Windows.Forms;

namespace Trancity
{
    /// <summary>
    /// Единый конфиг: options.ini рядом с исполняемым файлом.
    /// Секция Editor — пути редактора.
    /// Секция Game   — пути окна выбора города.
    /// Секция Keys   — привязки клавиш (см. KeyBindings).
    /// Заменяет прежние editor_paths.ini и keybindings.ini.
    /// </summary>
    public static class EditorConfig
    {
        public const string FileName = "options.ini";

        private static string _lastEditorCity = "";
        private static string _lastEditorDir  = "";
        private static string _lastGameCity   = "";
        private static string _lastGameDir    = "";
        private static bool   _loaded;

        private static string _defStopModel = "";
        private static string _defSplineModel = "";
        private static string _defSvetoforModel = "";

        public static string LastEditorCity { get { EnsureLoaded(); return _lastEditorCity; } set { _lastEditorCity = value ?? ""; } }
        public static string LastEditorDir  { get { EnsureLoaded(); return _lastEditorDir;  } set { _lastEditorDir  = value ?? ""; } }
        public static string LastGameCity   { get { EnsureLoaded(); return _lastGameCity;   } set { _lastGameCity   = value ?? ""; } }
        public static string LastGameDir    { get { EnsureLoaded(); return _lastGameDir;    } set { _lastGameDir    = value ?? ""; } }
        public static string DefaultStopModel { get { EnsureLoaded(); return _defStopModel; } set { _defStopModel = value ?? ""; } }
        public static string DefaultSplineModel { get { EnsureLoaded(); return _defSplineModel; } set { _defSplineModel = value ?? ""; } }
        public static string DefaultSvetoforModel { get { EnsureLoaded(); return _defSvetoforModel; } set { _defSvetoforModel = value ?? ""; } }



        public static string FilePath
        {
            get { return Path.Combine(Application.StartupPath, FileName); }
        }

        private static void EnsureLoaded()
        {
            if (_loaded) return;
            Load();
        }

        public static void Load()
        {
            _loaded = true;
            try
            {
                string path = FilePath;
                if (!File.Exists(path)) return;

                using (var ini = new Ini(path, StreamWorkMode.Read))
                {
                    _lastEditorCity = ini.Read("Editor", "LastCity", "");
                    _lastEditorDir  = ini.Read("Editor", "LastDir",  "");
                    _lastGameCity   = ini.Read("Game",   "LastCity", "");
                    _lastGameDir    = ini.Read("Game",   "LastDir",  "");
                    _defStopModel = ini.Read("Defaults", "StopModel", "");
                    _defSplineModel = ini.Read("Defaults", "SplineModel", "");
                    _defSvetoforModel = ini.Read("Defaults", "SvetoforModel", "");

                    KeyBindings.LoadFromIni(ini);   // читаем секцию Keys из того же файла
                }
            }
            catch (Exception ex)
            {
                Logger.Log("EditorConfig.Load", ex.Message);
            }
        }

        public static void Save()
        {
            try
            {
                string path = FilePath;
                using (var ini = new Ini(path, StreamWorkMode.Write))
                {
                    ini.Write("Editor", "LastCity", _lastEditorCity ?? "");
                    ini.Write("Editor", "LastDir",  _lastEditorDir  ?? "");
                    ini.Write("Game",   "LastCity", _lastGameCity   ?? "");
                    ini.Write("Game",   "LastDir",  _lastGameDir    ?? "");
                    ini.Write("Defaults", "StopModel", _defStopModel ?? "");
                    ini.Write("Defaults", "SplineModel", _defSplineModel ?? "");
                    ini.Write("Defaults", "SvetoforModel", _defSvetoforModel ?? "");

                    KeyBindings.SaveToIni(ini);     // пишем Keys в тот же объект
                }
            }
            catch (Exception ex)
            {
                Logger.Log("EditorConfig.Save", ex.Message);
            }
        }
    }
}