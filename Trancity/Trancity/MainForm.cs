using Common;
using Engine;
using Engine.Controls;
using Engine.Sound;
using ODE_Test;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Text.RegularExpressions;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;


namespace Trancity
{
    public class MainForm : RenderForm
    {
        public struct НастройкиЗапуска
        {
            // ---------- скайбокс ----------
            public string skyboxName;   // "" или "__off__" = не рисовать; "__default__" = legacy; иначе — имя папки
            public int начальноеВремя;
            public bool автоматическоеУправление;
            public bool поворачиватьКамеру;
            public int количествоИгроков;
            public double качествоРельсов;
            public НастройкиЗапускаИгрока[] игроки;
            public string cityFilename;
            public bool стрелкиНаоборот;
            public bool noSound;
            public int soundVolume;
            public bool noStops;
            public bool nonExclusiveKeyboard;
            public bool nonExclusiveMouse;
            public bool enableShaders;
            public string language;

            // ---------- сеть ----------
            public bool networkEnabled;
            public int networkRole;         // 0 = off, 1 = host, 2 = client
            public int networkPort;         // порт TCP хоста
            public string networkIp;           // IP хоста (для client)
            public string networkPlayerName;   // имя игрока в сети
        }

        public struct НастройкиЗапускаИгрока
        {
            public string имя;
            public Guid inputGuid;
            public string подвижнойСостав;
            public int маршрут;
            public int наряд;
            public bool вИгре;
            // ★ Способ спавна камеры.
            public int spawnMode;       // 0 = Транспорт, 1 = Остановка, 2 = по координатам
            public int spawnStopIndex;  // индекс остановки (для режима 1)
            public double spawnX;       // X в метрах (режим 2)
            public double spawnY;       // Y в метрах (режим 2)

        }

        public static int ticklast;

        public Game _игра;

        public НастройкиЗапуска настройки;

        // ★ Экспериментальный многопоточный рендер.
        //   Основная логика — в MainThread, D3D-вызовы — в RenderThread.
        //   На CPU-bound сценах (много объектов/транспорта) даёт ощутимый прирост.
        public bool useMultiThreadRender;
        public static bool debug;
        public static bool thread_test;
        public static bool in_editor;
        public static NetGame Net = null;
        public static DateTime last_restore_time = DateTime.MinValue;
        private const int WM_SYSCOMMAND = 0x0112;
        private const int SC_MINIMIZE = 0xF020;
        private const int WM_ACTIVATEAPP = 0x001C;
        private const int SIZE_MINIMIZED = 1;
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_APPWINDOW = 0x00040000;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WM_CLOSE = 0x0010;
        private const int WM_SIZE = 0x0005;
        public static MainForm instance;

        public MainForm()
        {
            InitializeComponent();
            instance = this;
            this.BackColor = Color.Black;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // ★ Ничего не делаем, чтобы окно не мигало белым
        }

        protected override void Dispose(bool disposing)
        {
        }

        private bool _wasMinimizedLastTick = false;

        /// <summary>
        /// Вызывать каждый кадр из игрового цикла. Сам определяет момент
        /// сворачивания/разворота и переключает swap chain.
        /// </summary>
        public void TickWindowState()
        {
            bool minimized = (WindowState == FormWindowState.Minimized) || !Visible;

            if (minimized && !_wasMinimizedLastTick)
            {
                MyDirect3D.OnWindowMinimized();
            }
            else if (!minimized && _wasMinimizedLastTick)
            {
                MyDirect3D.OnWindowRestored();
                last_restore_time = DateTime.Now;
                Game._deviceLostFailCount = 0;
            }
            _wasMinimizedLastTick = minimized;
        }

        private void InitializeComponent()
        {
            base.SuspendLayout();
            base.AutoScaleDimensions = new System.Drawing.SizeF(6f, 13f);
            base.ClientSize = new System.Drawing.Size(346, 345);
            base.FormBorderStyle = System.Windows.Forms.FormBorderStyle.None;
            base.Name = "MainForm";
            base.StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen;
            this.Text = Localization.current_.name_game ?? "Trancity";
            base.ResumeLayout(false);
            
        }

        // --- P/Invoke для Application.Idle ---
        [StructLayout(LayoutKind.Sequential)]
        private struct NativeMessage
        {
            public IntPtr hWnd;
            public uint msg;
            public IntPtr wParam;
            public IntPtr lParam;
            public uint time;
            public System.Drawing.Point p;
        }

        private const uint PM_NOREMOVE = 0x0000;

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool PeekMessage(out NativeMessage lpMsg, IntPtr hWnd,
                                                uint wMsgFilterMin, uint wMsgFilterMax, uint wRemoveMsg);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        // ★ SetUnhandledExceptionFilter — Win32-аналог FirstChanceException
        //   для .NET 2.0. Вызывается Windows'ом, когда SEH-исключение
        //   (AccessViolation, StackOverflow и др.) не поймано ни в CLR,
        //   ни в try/catch, и процесс собирается завершиться.
        [DllImport("kernel32.dll")]
        private static extern IntPtr SetUnhandledExceptionFilter(
            UnhandledExceptionFilterDelegate lpTopLevelExceptionFilter);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int UnhandledExceptionFilterDelegate(IntPtr lpExceptionInfo);

        private static UnhandledExceptionFilterDelegate _sehFilterKeepAlive;

        private static int SehFilter(IntPtr info)
        {
            try
            {
                // EXCEPTION_POINTERS → первый указатель ведёт на EXCEPTION_RECORD,
                // у которого первое поле — ExceptionCode (DWORD).
                if (info != IntPtr.Zero)
                {
                    IntPtr recordPtr = Marshal.ReadIntPtr(info);
                    if (recordPtr != IntPtr.Zero)
                    {
                        int code = Marshal.ReadInt32(recordPtr);
                        IntPtr addr = Marshal.ReadIntPtr(recordPtr, 16); // ExceptionAddress
                        Logger.Log("UnhandledSEH",
                            "fatal native exception: 0x" + code.ToString("X8")
                            + " at 0x" + addr.ToString("X8"));
                    }
                }
            }
            catch { /* ни в коем случае не кидать отсюда */ }

            return 0; // EXCEPTION_CONTINUE_SEARCH — пусть процесс завершится как обычно
        }

        private static bool IsApplicationIdle()
        {
            return !PeekMessage(out _, IntPtr.Zero, 0, 0, PM_NOREMOVE);
        }
        // -------------------------------------


        // WinRAR: Rar$EXa13656.7887, Rar$DIa23772.42322, Rar$DRa..., Rar$TMP..., Rar$S...
        // 7-Zip:  7zO4A2B1C.tmp, 7zXXXXXXX, 7zABCDEFG.tmp
        private static readonly Regex _archiveDirRegex = new Regex(
            @"^(rar\$(exa|dia|dra|tmp|s)\d+\.\d+ | 7z[0-9a-z]{4,8}(\.tmp)?)$".Replace(" ", ""),
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        /// <summary>
        /// Определяет, запущена ли игра из временной папки архиватора.
        /// Возвращает имя архиватора ("WinRAR", "7-Zip") или null.
        /// </summary>
        private static bool IsRunningFromArchive(out string archiver)
        {
            archiver = null;
            // Сначала убеждаемся, что exe вообще лежит ПОД TEMP/TMP (на любом уровне вложенности).
            string exeDir = Path.GetDirectoryName(Application.ExecutablePath);
            if (string.IsNullOrEmpty(exeDir)) return false;

            // Смотрим и саму папку с exe, и несколько предков — WinRAR иногда
            // кладёт exe внутрь подпапки игры.
            string cur = exeDir;
            for (int depth = 0; depth < 4 && !string.IsNullOrEmpty(cur); depth++)
            {
                string dirName = Path.GetFileName(cur);
                if (_archiveDirRegex.IsMatch(dirName))
                {
                    archiver = dirName.StartsWith("Rar$", StringComparison.OrdinalIgnoreCase)
                               ? "WinRAR"
                               : "7-Zip";
                    return true;
                }

                string parent = Path.GetDirectoryName(cur);
                if (string.IsNullOrEmpty(parent) || parent == cur) break;
                cur = parent;
            }

            return false;
        }




        /// <summary>
        /// Проверяет наличие DirectX 9.0c runtime.
        /// Использует чистый BCL (File.Exists) без P/Invoke LoadLibrary —
        /// чтобы не триггерить эвристики антивирусов (паттерн «перебор DLL»).
        /// </summary>
        private static bool IsDirectX9Present()
        {
            // Environment.SystemDirectory из 32-битного процесса
            // корректно вернёт C:\Windows\SysWOW64 на 64-битной ОС.
            string sys;
            try { sys = Environment.SystemDirectory; }
            catch { return false; }

            if (string.IsNullOrEmpty(sys)) return false;

            string[] dlls = new string[]
            {
        "d3dx9_43.dll", "d3dx9_42.dll", "d3dx9_41.dll",
        "d3dx9_40.dll", "d3dx9_39.dll", "d3dx9_38.dll"
            };

            for (int i = 0; i < dlls.Length; i++)
            {
                try
                {
                    if (System.IO.File.Exists(System.IO.Path.Combine(sys, dlls[i])))
                        return true;
                }
                catch { }
            }
            return false;
        }

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(defaultValue: false);

            if (IsRunningFromArchive(out string archiver))
            {
                MessageBox.Show(
                    $"Похоже, игра запущена прямо из архива ({archiver}).\n\n" +
                    $"Текущий путь:\n{Application.ExecutablePath}\n\n" +
                    $"Распакуйте архив в удобную папку (например, D:\\Games\\Trancity)\n" +
                    $"и запустите игру оттуда. Игра будет закрыта.",
                    "Trancity",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }
            if (!IsDirectX9Present())
            {
                string msg =
                    "Не обнаружен DirectX 9.0c runtime.\n\n" +
                    "Игра использует SlimDX/Direct3D9, которому нужны d3dx9_*.dll.\n\n" +
                    "Установите DirectX End-User Runtime с сайта Microsoft:\n\n" +
                    "https://www.microsoft.com/download/details.aspx?id=35\n\n" +
                    "Скопируйте ссылку в браузер, установите DirectX и запустите игру снова.\n\n" +
                    "После OK игра будет закрыта.";

                MessageBox.Show(msg, "Trancity",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += OnUIThreadException;
            AppDomain.CurrentDomain.UnhandledException += OnCurrentDomainUnhandledException;
            // ★ .NET 2.0: FirstChanceException нет. Ловим фатальные SEH-краши
            //   через SetUnhandledExceptionFilter. Фильтр запишет код ошибки
            //   в лог, чтобы после вылета было понятно, что произошло.
            _sehFilterKeepAlive = SehFilter;
            SetUnhandledExceptionFilter(_sehFilterKeepAlive);

            bool flag = false;
            bool flag2 = false;
            bool runEditorOnly = false;
            bool runGameDirectly = false;
            bool cityFromArgs = false;
            bool editorPlayMode = false;   // ★ -editor-play: играть сразу, спавн в (0,0)

            MyFeatures.CheckFolders(Application.StartupPath);

            using MainForm mainForm = new MainForm
            {
                настройки = default(НастройкиЗапуска)
            };
            mainForm.ЗагрузитьНастройки();
            // ★ Применяем язык из options.ini СРАЗУ. Options может быть пропущен
            //   (-play / -editor), и тогда current_ останется дефолтным —
            //   интерфейс будет не на том языке, что записан в настройках.
            try
            {
                bool ok = Localization.ApplyLanguageByName(mainForm.настройки.language);

                // Синхронизируем и сам ini на случай, если запись «мусорная» —
                // чтобы при следующем запуске стоял тот же язык, что и сейчас.
                if (!ok && Localization.current_.name != null
                    && mainForm.настройки.language != Localization.current_.name)
                {
                    mainForm.настройки.language = Localization.current_.name;
                }

                Logger.Log("MainForm", "Language applied: '"
                    + (Localization.current_.name ?? "?") + "'"
                    + (ok ? "" : " (fallback)"));
            }
            catch (Exception ex)
            {
                Logger.Log("MainForm", "Language apply failed: " + ex.Message);
            }

            foreach (string text in args)
            {
                switch (text)
                {
                    case "-limited":
                        Cheats.limited = true;
                        break;
                    case "-debug_strings":
                        debug = true;
                        break;
                    case "-thread_test":
                        thread_test = true;
                        Logger.Log("Additional render thread enabled!");
                        break;
                    case "-nolog":
                        flag2 = true;
                        break;
                    case "-editor":
                    case "--editor":
                    case "/editor":
                        runEditorOnly = true;
                        break;
                    case "-editor-play":
                    case "--editor-play":
                    case "/editor-play":
                        runGameDirectly = true;
                        editorPlayMode = true;
                        break;
                    case "-play":
                    case "--play":
                    case "/play":
                    case "-quick":
                    case "--quick":
                        runGameDirectly = true;
                        break;
                    default:
                        mainForm.настройки.cityFilename = text;
                        cityFromArgs = true;
                        break;
                }
            }

            if (!flag2)
            {
                Logger.Initialize(Assembly.GetExecutingAssembly());
            }

            // ★ Запуск в режиме редактора: пропускаем Options и запускаем Editor напрямую.
            if (runEditorOnly)
            {
                Logger.Log("MainForm", "Editor mode: -editor flag detected");
                MyDirectInput.EnumerateDevices();

                // ★ Открываем карту только если путь пришёл АРГУМЕНТОМ.
                //   Без него (чистый `-editor`) — пустой редактор.
                string cityToOpen = null;

                if (cityFromArgs && !string.IsNullOrEmpty(mainForm.настройки.cityFilename))
                {
                    try
                    {
                        string candidate = mainForm.настройки.cityFilename;
                        string abs = System.IO.Path.IsPathRooted(candidate)
                            ? candidate
                            : System.IO.Path.Combine(Application.StartupPath, candidate);

                        if (System.IO.File.Exists(abs))
                        {
                            cityToOpen = abs;
                            Logger.Log("MainForm", "Editor: opening city from args: " + abs);
                        }
                        else
                        {
                            Logger.Log("MainForm", "Editor: city from args not found: " + abs);
                        }
                    }
                    catch (Exception ex)
                    {
                        Logger.Log("MainForm", "Editor: resolve city fail: " + ex.Message);
                    }
                }
                else
                {
                    Logger.Log("MainForm", "Editor: no city argument, opening empty editor");
                }

                Editor editor = cityToOpen != null
                    ? new Editor(cityToOpen)
                    : new Editor();

                Application.Run(editor);
                return;
            }

            // ★ Режим -editor-play: один игрок, спавн ровно на (0,0), без транспорта.
            if (editorPlayMode)
            {
                var p = new MainForm.НастройкиЗапускаИгрока();
                // Сохраняем что можно из существующего первого игрока
                // (input device, модель ПС — если заданы).
                if (mainForm.настройки.игроки != null && mainForm.настройки.игроки.Length > 0)
                    p = mainForm.настройки.игроки[0];

                p.имя = "Editor";
                p.вИгре = true;
                p.spawnMode = 2;          // ★ точный спавн (0,0) без fallback
                p.spawnX = 0.0;
                p.spawnY = 0.0;
                p.spawnStopIndex = -1;
                p.подвижнойСостав = "";   // без транспорта, только камера
                p.маршрут = 0;
                p.наряд = 0;

                // ★ Отключаем fallback (0,0) → первая дорога. Нужно, чтобы игрок
                //   реально оказался в (0,0), а не на середине первой дороги карты.
                World.disableSpawnZeroFallback = true;
                mainForm.настройки.игроки = new MainForm.НастройкиЗапускаИгрока[1] { p };
                mainForm.настройки.количествоИгроков = 1;

                Logger.Log("MainForm", "Editor-play: forced spawn at (0,0), 1 player, no transport");
            }

            if (runGameDirectly)
            {
                MyDirectInput.EnumerateDevices();
                // ★ Быстрый старт: не открываем Options, берём всё из options.ini.
                //   Если карта не задана — приходится показать Options, иначе играть
                //   не в чем.
                string cityPath = mainForm.настройки.cityFilename;
                bool cityOk = false;
                if (!string.IsNullOrEmpty(cityPath))
                {
                    try
                    {
                        string abs = System.IO.Path.IsPathRooted(cityPath)
                            ? cityPath
                            : System.IO.Path.Combine(Application.StartupPath, cityPath);
                        cityOk = System.IO.File.Exists(abs);
                        if (cityOk) mainForm.настройки.cityFilename = abs;
                    }
                    catch { }
                }

                if (!cityOk)
                {
                    Logger.Log("MainForm", "Quick start: city not found in options.ini, showing Options");
                    using (Options options = new Options(mainForm.настройки))
                    {
                        DialogResult dr = options.ShowDialog();
                        if (dr != DialogResult.OK)
                        {
                            mainForm.Close();
                            if (dr == DialogResult.Ignore) Application.Run(new Editor());
                            return;
                        }
                        mainForm.настройки = options.Настройки;
                    }
                }
                else
                {
                    // ★ Дополнительно нормализуем игроков: оставляем только тех,
                    //   у кого вИгре = true (как делает Options при закрытии).
                    //   Иначе в игру попадут «выключенные» игроки.
                    if (mainForm.настройки.игроки != null && mainForm.настройки.игроки.Length > 0)
                    {
                        List<НастройкиЗапускаИгрока> list = new List<НастройкиЗапускаИгрока>();
                        for (int i = 0; i < mainForm.настройки.игроки.Length; i++)
                        {
                            if (mainForm.настройки.игроки[i].вИгре)
                                list.Add(mainForm.настройки.игроки[i]);
                        }
                        if (list.Count == 0)
                        {
                            // Ни один игрок не помечен как «в игре» — включаем первого.
                            list.Add(mainForm.настройки.игроки[0]);
                        }
                        mainForm.настройки.игроки = list.ToArray();
                        mainForm.настройки.количествоИгроков = mainForm.настройки.игроки.Length;
                    }

                    Logger.Log("MainForm", "Quick start: game starting with options.ini directly");
                }
            }
            else
            {
                // Обычный путь — показать Options.
                using (Options options = new Options(mainForm.настройки))
                {
                    DialogResult dialogResult = options.ShowDialog();
                    if (dialogResult != DialogResult.OK)
                    {
                        mainForm.Close();
                        if (dialogResult == DialogResult.Ignore)
                        {
                            Application.Run(new Editor());
                        }
                        return;
                    }
                    mainForm.настройки = options.Настройки;
                }
            }
            if (mainForm.настройки.networkEnabled)
            {
                // ★ В сетевой игре время старта округляем до минуты, чтобы
                //   у хоста и клиента оно было идентичным — иначе AI спавнятся
                //   в разных точках расписания.
                int t = mainForm.настройки.начальноеВремя;
                t = (t / 60) * 60;
                if (t < 10800) t += 86400;   // та же нормализация, что ниже в Main
                mainForm.настройки.начальноеВремя = t;
                Logger.Log("MainForm.NetSeed",
                    "start time normalized to " + t + " (сетевой режим)");
            }
            mainForm.СохранитьНастройки();

            if (mainForm.настройки.игроки.Length > 1)
            {
                List<НастройкиЗапускаИгрока> list = new List<НастройкиЗапускаИгрока>();
                НастройкиЗапускаИгрока[] игроки = mainForm.настройки.игроки;
                for (int i = 0; i < игроки.Length; i++)
                {
                    НастройкиЗапускаИгрока item = игроки[i];
                    if (item.вИгре)
                    {
                        list.Add(item);
                    }
                }
                mainForm.настройки.игроки = list.ToArray();
                mainForm.настройки.количествоИгроков = mainForm.настройки.игроки.Length;
            }

            flag = !mainForm.настройки.noSound;

            Рельс.качество_рельсов = mainForm.настройки.качествоРельсов;
            Road.качествоДороги = mainForm.настройки.качествоРельсов;
            Рельс.стрелки_наоборот = mainForm.настройки.стрелкиНаоборот;
            Stop.неЗагружаемКартинки = mainForm.настройки.noStops;
            // ★ Режим скайбокса.
            //   "" / "__off__"  → не рисуем.
            //   "shader_test"   → Data\Skybox\shader_test.fx
            //   "Закат\sunset"  → Data\Skybox\Закат\sunset.fx
            //   "Закат" (старое) → первый .fx в папке Закат
            string skyName = mainForm.настройки.skyboxName;

            bool skyEnabled = !string.IsNullOrEmpty(skyName)
                           && skyName != "__off__";

            SkyBox.draw = skyEnabled;
            SkyBox.SelectedFx = skyEnabled ? skyName : null;

            mainForm.настройки.enableShaders = skyEnabled;

            Logger.Log("MainForm.Skybox",
                "mode=" + (skyName ?? "(null)")
                + "  draw=" + SkyBox.draw
                + "  selected=" + (SkyBox.SelectedFx ?? "(null)"));
            // Синхронизируем enableShaders, чтобы редактор/старые пути
            // не расходились с новым полем.
            mainForm.настройки.enableShaders = skyEnabled;

            Logger.Log("MainForm.Skybox",
                "mode=" + (skyName ?? "(null)")
                + "  draw=" + SkyBox.draw
                + "  selected=" + (SkyBox.SelectedFx ?? "(legacy)"));

            Directory.SetCurrentDirectory(Application.StartupPath + "\\Data");

            // ★ Читаем DeviceOptions и клампим РАЗМЕР внутри опций, а не в форме.
            //   Обращение к mainForm.ClientSize до Initialize создаёт handle и
            //   RenderForm автоматически поднимает рендерер — второй раз Initialize
            //   уже не пройдёт.
            DeviceOptions devOpts = default(DeviceOptions);
            {
                string devPath = System.IO.Path.Combine(
                    System.IO.Path.Combine(Application.StartupPath, "Data"),
                    "DeviceOptions.xml");

                // Используем тот же класс, что Options.cs — он умеет читать XML.
                using (var devDlg = new DeviceOptionsDialog(devPath))
                {
                    devOpts = devDlg.subj;
                }
            }

            if (devOpts.windowed)
            {
                var wa = Screen.PrimaryScreen.WorkingArea;
                if (devOpts.windowedX > wa.Width) devOpts.windowedX = wa.Width;
                if (devOpts.windowedY > wa.Height) devOpts.windowedY = wa.Height;

                Logger.Log("MainForm.PreClamp",
                    "work=" + wa.Width + "x" + wa.Height +
                    "  -> opts=" + devOpts.windowedX + "x" + devOpts.windowedY);
            }

            // ★ Передаём уже ужатые опции напрямую в InitializeWOpt.
            if (!MyDirect3D.InitializeWOpt(mainForm, devOpts))
            {
                throw new Exception("Could not initialize Direct3D.");
            }

            // ★ Только теперь, когда рендерер создан, можно двигать окно.
            if (devOpts.windowed)
            {
                var wa = Screen.PrimaryScreen.WorkingArea;

                mainForm.StartPosition = FormStartPosition.Manual;
                mainForm.ClientSize = new Size(devOpts.windowedX, devOpts.windowedY);
                mainForm.Left = wa.Left + (wa.Width - devOpts.windowedX) / 2;
                mainForm.Top = wa.Top + (wa.Height - devOpts.windowedY) / 2;
            }


            mainForm.Show();
            MyGUI.Splash();

            if (flag)
            {
                MyXAudio2.Initialize(SoundDeviceType.XAudio2);
                MyXAudio2.Device.MasterVolume = (float)mainForm.настройки.soundVolume / 100f;
            }

            if (!thread_test)
            {
                if (!MyDirectInput.Initialize(mainForm,
                                              !mainForm.настройки.nonExclusiveKeyboard,
                                              !mainForm.настройки.nonExclusiveMouse))
                {
                    throw new Exception("Could not initialize DirectInput.");
                }
            }
            // В -thread_test Initialize вызывается внутри ThreadPoolTest.MainThread —
            // DirectInput требует один и тот же поток для Initialize/Acquire/GetState.

            mainForm._игра = new Game();
            MyGUI.splash_title = Localization.current_.name_game;
            string splashCityName = "Default";
            if (!string.IsNullOrEmpty(mainForm.настройки.cityFilename))
            {
                try
                {
                    splashCityName = System.IO.Path.GetFileNameWithoutExtension(
                                         mainForm.настройки.cityFilename);
                }
                catch { splashCityName = "Default"; }
            }
            MyGUI.splash_title_city = (Localization.current_.load_city_title + "  " + splashCityName);
            MyGUI.Splash();
            MyGUI.load_status = 0;
            MyGUI.status_string = Localization.current_.load_city;
            MyGUI.Splash();

            mainForm._игра.menu = new MyMenu();
            mainForm._игра.мир = new World();
            mainForm._игра.мир.ЗагрузитьГород(mainForm.настройки.cityFilename);
            mainForm._игра.мир.time = mainForm.настройки.начальноеВремя;
            if (mainForm._игра.мир.time < 10800.0)
            {
                mainForm._игра.мир.time += 86400.0;
            }
            // ★ Сетевой режим: одинаковый seed на обеих сторонах, чтобы
            //   ДобавитьТранспорт_impl сгенерировал идентичный набор AI-ПС
            //   (тот же парк, те же модели, те же маршруты/наряды, тот же порядок).
            if (mainForm.настройки.networkEnabled)
            {
                // ★ Берём только ИМЯ файла карты без пути и расширения.
                //   У хоста и у клиента оно одинаковое — «Default» / «Другой_город».
                //   Полный путь у них разный, поэтому GetHashCode от него не совпадёт.
                string cityName = System.IO.Path.GetFileNameWithoutExtension(
                    mainForm.настройки.cityFilename ?? "");


                // ★ Только имя карты. Время сюда НЕ включаем — оно у хоста
                //   и клиента может отличаться на секунды из-за UI Options,
                //   а seed обязан совпадать, иначе AI спавнятся по-разному.
                int seed = cityName.GetHashCode();

                Cheats.SeedRandom(seed);
                Logger.Log("MainForm.NetSeed",
                    "network seed = " + seed
                    + " (city='" + cityName + "'"
                    + ", startTime=" + mainForm.настройки.начальноеВремя + ")");
            }
            mainForm._игра.мир.ДобавитьТранспорт(mainForm.настройки, mainForm._игра);
            if (mainForm.настройки.networkEnabled)
            {
                try
                {
                    // Если уже запущено — останавливаем, чтобы не плодить сокеты.
                    if (MainForm.Net != null) { MainForm.Net.Stop(); MainForm.Net = null; }

                    var net = new NetGame();
                    net.Port = mainForm.настройки.networkPort > 0
                                     ? mainForm.настройки.networkPort
                                     : NetGame.DefaultGamePort;
                    net.PlayerName = string.IsNullOrEmpty(mainForm.настройки.networkPlayerName)
                                     ? "Player"
                                     : mainForm.настройки.networkPlayerName;
                    net.GameName = System.IO.Path.GetFileNameWithoutExtension(
                                         mainForm.настройки.cityFilename ?? "Trancity");

                    if (mainForm.настройки.networkRole == 1) net.StartHost();
                    else if (mainForm.настройки.networkRole == 2) net.StartClient(mainForm.настройки.networkIp);

                    MainForm.Net = net;
                }
                catch (Exception ex)
                {
                    Logger.Log("MainForm.Net", "start fail: " + ex);
                }
            }
            mainForm._игра.мир.Create_Meshes();

            if (flag)
            {
                mainForm._игра.мир.CreateSound();
            }
            else
            {
                MyDirectInput.Acquire();
            }

            Logger.Log(flag ? "Sound enabled" : "Sound disabled");
            Logger.Log("Game started");

            if (thread_test)
            {
                Logger.Log("MainForm", "Starting multithreaded game loop");
                MyGUI.load_status = -1;

                // ★ Даём Windows несколько мс, чтобы окно реально получило фокус
                //   до того, как поток вызовет Acquire.
                System.Threading.Thread.Sleep(150);

                // ★ Счётчики кадров — включаем для диагностики.
                //   Потом уберём или сделаем управляемым флагом.
                ThreadPoolTest.SetStatsEnabled(true);

                ThreadPoolTest.RunGameProcess(mainForm._игра, flag);

                // ★ НЕ вызываем Hide()/Minimize() — они триггерят OnDeactivate →
                //   MyDirectInput.Unacquire(), и игра теряет ввод. Плюс в fullscreen
                //   это ломает swap chain. Окно остаётся видимым, RenderThread
                //   перерисует его полностью при первом BeginScene/Clear.
                ThreadPoolTest.RunGameProcess(mainForm._игра, flag);
                Logger.Log("thread enabled!");
                mainForm.Close();
                return;
            }

            // ---- Основной игровой цикл через Application.Idle ----
            // Раньше здесь стоял while (mainForm.Created) { ... Application.DoEvents(); },
            // что приводило к реэнтрантности и зависаниям. Теперь цикл встроен
            // в очередь сообщений и не блокирует обработку оконных событий.
            bool exiting = false;

            Application.Idle += (sender, e) =>
            {
                while (IsApplicationIdle() && !exiting)
                {
                    mainForm.TickWindowState();
                    if (!MyDirectInput.Process() && MyDirectInput.alt_f4)
                    {
                        MyDirectInput.Free();
                        mainForm.Close();
                        exiting = true;
                        break;
                    }

                    // ★ Клиент: если хост прислал HostShutdown — завершаем игру
                    //   с уведомлением.
                    if (MainForm.Net != null
                        && MainForm.Net.Role == NetRole.Client
                        && MainForm.Net.HostShutdownReceived)
                    {
                        Logger.Log("MainForm", "Host shutdown -> closing client: "
                            + MainForm.Net.HostShutdownReason);

                        MyDirectInput.Free();

                        // Сначала отвязываем визуалы от мира, потом показываем сообщение.
                        try { mainForm._игра?.NetworkShutdown(); } catch { }

                        MessageBox.Show(
                            MainForm.Net.HostShutdownReason ?? "Хост завершил игру.",
                            "Trancity",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Information);

                        try { MainForm.Net.Stop(); MainForm.Net.Dispose(); } catch { }
                        MainForm.Net = null;

                        mainForm.Close();
                        exiting = true;
                        break;
                    }

                    // Если рендер на паузе (свёрнутое окно, device lost) — не
                    // обновляем мир, иначе копится прошлоВремени и всё летит.
                    bool renderPaused = false;
                    try
                    {
                        if (MyDirect3D._newDevice != null && MyDirect3D._newDevice.IsDeviceLost)
                            renderPaused = true;
                    }
                    catch { renderPaused = true; }

                    if (renderPaused)
                    {
                        // Сбрасываем системное время, чтобы на первом кадре после
                        // возврата dt не был гигантским.
                        mainForm._игра.мир.Обновить_время();
                        //mainForm._игра.мир.системноеВремя = (double)Environment.TickCount / mainForm._игра.мир.time_speed;
                        mainForm._игра.мир.системноеВремя = (double)Environment.TickCount / 1000.0;
                        Thread.Sleep(16);
                        continue;
                    }

                    mainForm._игра.Process_Input();

                    if (mainForm._игра.активна)
                    {
                        mainForm._игра.мир.Обновить(mainForm._игра.игроки);
                    }
                    else
                    {
                        mainForm._игра.мир.Обновить_время();
                    }

                    if (flag)
                    {
                        mainForm._игра.мир.UpdateSound(mainForm._игра.игроки, mainForm._игра.активна);
                    }
                    try { mainForm._игра.Render(); }
                    catch (SlimDX.Direct3D9.Direct3D9Exception ex)
                    {
                        Logger.Log("MainForm.Idle.Render", ex.Message);
                    }
                    mainForm._игра.Render();
                }
            };

            Application.Run(mainForm);
           // Logger.Log("DEBUG", "ВсеДороги.Length = " + mainForm._игра.мир.ВсеДороги.Length);
           // Logger.Log("DEBUG", "listДороги.Count = " + mainForm._игра.мир.listДороги.Count);
           // Logger.Log("DEBUG", "транспорты.Count = " + mainForm._игра.мир.транспорты.Count);
            // -----------------------------------------------------
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);

            // ★ Fullscreen D3D9 — это WS_POPUP. Чтобы окно имело иконку
            //   в панели задач и участвовало в Alt+Tab, ему нужен
            //   WS_EX_APPWINDOW. Ставить его надо до первого Show()/минимизации,
            //   иначе Windows его игнорирует.
            int ex = GetWindowLong(Handle, GWL_EXSTYLE);
            ex = (ex | WS_EX_APPWINDOW) & ~WS_EX_TOOLWINDOW;
            SetWindowLong(Handle, GWL_EXSTYLE, ex);
        }

        

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (!IsHandleCreated || WindowState != FormWindowState.Normal) return;

            var wa = Screen.FromControl(this).WorkingArea;
            bool moved = false;

            if (Left + Width > wa.Right) { Left = wa.Right - Width; moved = true; }
            if (Top + Height > wa.Bottom) { Top = wa.Bottom - Height; moved = true; }
            if (Left < wa.Left) { Left = wa.Left; moved = true; }
            if (Top < wa.Top) { Top = wa.Top; moved = true; }

            if (moved) Logger.Log("MainForm.OnResize", "clamped back into work area");
        }

        

        protected override void WndProc(ref Message m)
        {
            // ★ WM_CLOSE — единственный путь корректно завершить процесс.
            //   Без этого окно от панели задач закрывается, а процесс висит.
            if (m.Msg == WM_CLOSE)
            {
                MyDirectInput.Free();

                // ★ Хост: перед закрытием отправляем клиентам команду «игра завершена».
                //   Порядок ВАЖЕН: сначала очищаем маркеры визуалов, затем шлём
                //   shutdown, и только потом закрываем сокеты.
                try { _игра?.NetworkShutdown(); } catch { }

                if (MainForm.Net != null && MainForm.Net.Role == NetRole.Host)
                {
                    MainForm.Net.SendHostShutdown("Хост завершил игру");
                }

                Application.Exit();

                if (MainForm.Net != null)
                {
                    try { MainForm.Net.Stop(); MainForm.Net.Dispose(); } catch { }
                    MainForm.Net = null;
                }
                return;
            }

            // Даём Windows нормально свернуть/развернуть окно.
            base.WndProc(ref m);

            // ★ Свернули — переводим swap chain в оконный режим.
            //   В fullscreen D3D9 Present на свёрнутом окне вешает поток,
            //   а Reset до разворота не пройдёт, пока мы в fullscreen.
            if (m.Msg == WM_SIZE && m.WParam.ToInt32() == SIZE_MINIMIZED)
            {
                MyDirect3D.OnWindowMinimized();
            }

            // ★ Разворот/активация.
            if (m.Msg == WM_ACTIVATEAPP)
            {
                bool active = m.WParam.ToInt32() != 0;
                if (active)
                {
                    MyDirect3D.OnWindowRestored();

                    if (WindowState == FormWindowState.Minimized)
                        WindowState = FormWindowState.Normal;
                }
            }
        }

        protected override void OnDeactivate(EventArgs e)
        {
            MyDirectInput.Unacquire();
            if (base.WindowState == FormWindowState.Minimized)
            {

                base.ShowInTaskbar = false;
                base.Visible = false;
            }
            base.OnDeactivate(e);
        }

        protected override void OnActivated(EventArgs e)
        {
            MyDirectInput.Acquire();

            if (!Visible)
            {
                ShowInTaskbar = true;
                Visible = true;
            }
            if (WindowState == FormWindowState.Minimized)
            {
                WindowState = FormWindowState.Normal;
            }

            // Небольшая задержка перед Reset — окно должно встать на место,
            // иначе SlimDX упадёт с D3DERR_INVALIDCALL.
            last_restore_time = DateTime.Now;
            Game._deviceLostFailCount = 0;
            base.OnActivated(e);
        }

        private static void OnUIThreadException(object sender, ThreadExceptionEventArgs t)
        {
            Exception exception = t.Exception;
            Logger.LogException(exception, "UI thread");
            if (ExceptionHandlerForm.ShowHandlerDialog(exception, "UI thread", aborted: false) == DialogResult.Abort)
            {
                Environment.Exit(0);
            }
        }

        private static void OnCurrentDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            Exception obj = (Exception)e.ExceptionObject;
            Logger.LogException(obj, "CurrentDomain.UnhandledException");
            if (ExceptionHandlerForm.ShowHandlerDialog(obj, "CurrentDomain.UnhandledException event", e.IsTerminating) != DialogResult.Retry)
            {
                Environment.Exit(0);
            }
        }

        private void ЗагрузитьНастройки()
        {
            KeyBindings.Load();
            Directory.SetCurrentDirectory(Application.StartupPath);
            using Ini ini = new Ini(".\\options.ini", StreamWorkMode.Read);
            настройки.начальноеВремя = ini.ReadInt("Common", "startupTime", 25200);
            настройки.автоматическоеУправление = ini.ReadBool("Common", "autoControl", default_value: false);
            настройки.поворачиватьКамеру = ini.ReadBool("Common", "rotateCam", default_value: true);
            настройки.качествоРельсов = ini.ReadDouble("Common", "splinesQuality", 4.0);
            настройки.cityFilename = ini.Read("Common", "cityFilename", string.Empty);
            настройки.стрелкиНаоборот = ini.ReadBool("Common", "invRailArrows", default_value: false);
            настройки.noSound = ini.ReadBool("Common", "noSound", default_value: false);
            настройки.soundVolume = ini.ReadInt("Common", "soundVolume", 80);
            настройки.noStops = ini.ReadBool("Common", "noStops", default_value: false);
            настройки.nonExclusiveKeyboard = ini.ReadBool("Common", "nonExclusiveKeyboard", default_value: false);
            настройки.nonExclusiveMouse = ini.ReadBool("Common", "nonExclusiveMouse", default_value: false);
            // Старый ini без skyboxName: переносим enableShaders в новый формат.
            string legacyShaders = ini.Read("Common", "enableShaders", "");
            string newSkybox = ini.Read("Common", "skyboxName", null);
            if (newSkybox == null && !string.IsNullOrEmpty(legacyShaders))
            {
                // enableShaders == "True" → legacy (стандартный); иначе — off.
                if (legacyShaders.Equals("True", StringComparison.OrdinalIgnoreCase))
                    настройки.skyboxName = Options.Options_DefaultSkybox;
                else
                    настройки.skyboxName = Options.Options_NoSkybox;
            }
            else
            {
                настройки.skyboxName = newSkybox ?? "";
            }
            настройки.language = ini.Read("Common", "language", "");
            // Если язык не задан (первый запуск) — определяем язык системы
            if (string.IsNullOrEmpty(настройки.language))
            {
                string detected = Localization.DetectSystemLanguage();
                if (!string.IsNullOrEmpty(detected))
                {
                    настройки.language = detected;
                    Logger.Log("MainForm", "Auto-detected system language: " + detected);
                }
                else
                {
                    настройки.language = "Russian"; // Запасной вариант, если ничего не нашли
                }
            }

            настройки.skyboxName = ini.Read("Common", "skyboxName", "");
            настройки.количествоИгроков = ini.ReadInt("Common", "playersCount", 0);
            настройки.игроки = new НастройкиЗапускаИгрока[настройки.количествоИгроков];
            for (int i = 0; i < настройки.количествоИгроков; i++)
            {
                string section = $"Player {i}";
                настройки.игроки[i].имя = ini.Read(section, "name", "Игрок " + i);
                настройки.игроки[i].inputGuid = new Guid(ini.Read(section, "inputGuid", string.Empty));
                настройки.игроки[i].подвижнойСостав = ini.Read(section, "transport", "");
                настройки.игроки[i].маршрут = ini.ReadInt(section, "route", 0);
                настройки.игроки[i].наряд = ini.ReadInt(section, "order", 0);
                настройки.игроки[i].вИгре = ini.ReadBool(section, "inGame", default_value: false);
                настройки.игроки[i].spawnMode = ini.ReadInt(section, "spawnMode", 0);
                настройки.игроки[i].spawnStopIndex = ini.ReadInt(section, "spawnStopIndex", -1);
                настройки.игроки[i].spawnX = ini.ReadDouble(section, "spawnX", 0.0);
                настройки.игроки[i].spawnY = ini.ReadDouble(section, "spawnY", 0.0);
            }
            // ---------- сеть ----------
            настройки.networkEnabled = ini.ReadBool("Common", "networkEnabled", default_value: false);
            настройки.networkRole = ini.ReadInt("Common", "networkRole", 0);
            настройки.networkPort = ini.ReadInt("Common", "networkPort", 25567);
            настройки.networkIp = ini.Read("Common", "networkIp", "127.0.0.1");
            настройки.networkPlayerName = ini.Read("Common", "networkPlayerName", "");
        }

        public void СохранитьНастройки()
        {
            Directory.SetCurrentDirectory(Application.StartupPath);
            using Ini ini = new Ini(".\\options.ini", StreamWorkMode.Write);
            ini.Write("Common", "startupTime", настройки.начальноеВремя.ToString());
            ini.Write("Common", "autoControl", настройки.автоматическоеУправление.ToString());
            ini.Write("Common", "rotateCam", настройки.поворачиватьКамеру.ToString());
            ini.Write("Common", "splinesQuality", настройки.качествоРельсов.ToString());
            ini.Write("Common", "cityFilename", (настройки.cityFilename != null) ? настройки.cityFilename : "");
            ini.Write("Common", "invRailArrows", настройки.стрелкиНаоборот.ToString());
            ini.Write("Common", "noSound", настройки.noSound.ToString());
            ini.Write("Common", "soundVolume", настройки.soundVolume.ToString());
            ini.Write("Common", "noStops", настройки.noStops.ToString());
            ini.Write("Common", "nonExclusiveKeyboard", настройки.nonExclusiveKeyboard.ToString());
            ini.Write("Common", "nonExclusiveMouse", настройки.nonExclusiveMouse.ToString());
          //  ini.Write("Common", "enableShaders", настройки.enableShaders.ToString());
            ini.Write("Common", "language", настройки.language.ToString());
            ini.Write("Common", "skyboxName", настройки.skyboxName ?? "");
            ini.Write("Common", "playersCount", настройки.количествоИгроков.ToString());
            for (int i = 0; i < настройки.количествоИгроков; i++)
            {
                string section = $"Player {i}";
                ini.Write(section, "name", настройки.игроки[i].имя);
                ini.Write(section, "inputGuid", настройки.игроки[i].inputGuid.ToString());
                ini.Write(section, "transport", настройки.игроки[i].подвижнойСостав);
                ini.Write(section, "route", настройки.игроки[i].маршрут.ToString());
                ini.Write(section, "order", настройки.игроки[i].наряд.ToString());
                ini.Write(section, "inGame", настройки.игроки[i].вИгре.ToString());
                ini.Write(section, "spawnMode", настройки.игроки[i].spawnMode.ToString());
                ini.Write(section, "spawnStopIndex", настройки.игроки[i].spawnStopIndex.ToString());
                ini.Write(section, "spawnX", настройки.игроки[i].spawnX.ToString(System.Globalization.CultureInfo.InvariantCulture));
                ini.Write(section, "spawnY", настройки.игроки[i].spawnY.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            // ---------- сеть ----------
            ini.Write("Common", "networkEnabled", настройки.networkEnabled.ToString());
            ini.Write("Common", "networkRole", настройки.networkRole.ToString());
            ini.Write("Common", "networkPort", настройки.networkPort.ToString());
            ini.Write("Common", "networkIp", настройки.networkIp ?? "127.0.0.1");
            ini.Write("Common", "networkPlayerName", настройки.networkPlayerName ?? "");
        }
    }
}