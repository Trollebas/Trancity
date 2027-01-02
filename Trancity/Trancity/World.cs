using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows.Forms;
using System.Xml;
using Common;
using Engine;

namespace Trancity
{
	public class World
	{
		public string filename;

		public MyList listДороги = new MyList(typeof(Road), typeof(Рельс));

		private Road[] _allRoadsCache;
        private Road[] _roadsCache;
        private Рельс[] _railsCache;

        public void InvalidateRoadsCache()
        {
            _allRoadsCache = null;
            _roadsCache = null;
            _railsCache = null;
            _hiddenRoadsReady = false;
            _roadGrid.Clear();
            _nearbyCells.Clear();
        }

        public double time;

		public Ground земля = new Ground();

		public Контактный_провод[] контактныеПровода = new Контактный_провод[0];
		public Трамвайный_контактный_провод[] контактныеПровода2 = new Трамвайный_контактный_провод[0];
		public Route[] маршруты = new Route[0];
		public List<Stop> остановки = new List<Stop>();
		public Парк[] парки = new Парк[1] { new Парк("Парк") };
		public static double прошлоВремени;
        /// <summary>
        /// ★ Отключает «умный» fallback для режима «по координатам» (spawnMode == 2),
        ///   который заменяет точку (0,0) на первую дорогу мира. Нужен для запуска
        ///   из редактора (-editor-play), где спавн ровно в (0,0) — обязателен.
        /// </summary>
        public static bool disableSpawnZeroFallback = false;
        public Светофорная_система[] светофорныеСистемы = new Светофорная_система[0];
		public Сигнальная_система[] сигнальныеСистемы = new Сигнальная_система[0];
		public double системноеВремя;
		public MyList транспорты = new MyList();
		public List<Объект> объекты = new List<Объект>();
		public double time_speed = 1000.0;
		public SkyBox skybox = new SkyBox();
		public static double dtmax;
        public int SimpleTrolleyWiresCount = 0;

        private List<Положение> _tempPosList = new List<Положение>();

        public class DeferredSpawn
        {
            public Order order;
            public Trip trip;
            public int typeOfTransport;
            public double time;
        }

        public List<DeferredSpawn> pendingSpawns = new List<DeferredSpawn>();
        public Road[] ВсеДороги
		{
			get
			{
				if (_allRoadsCache == null)
					_allRoadsCache = (Road[])listДороги.ToArray(typeof(Road));
				return _allRoadsCache;
			}
		}

        private List<Order> ВсеНаряды
        {
            get
            {
                List<Order> list = new List<Order>();
                if (маршруты == null) return list;

                foreach (Route route in маршруты)
                {
                    if (route == null || route.orders == null) continue;
                    foreach (Order o in route.orders)
                    {
                        if (o == null) continue;
                        if (o.рейсы == null) o.рейсы = new Trip[0];
                        list.Add(o);
                    }
                }
                return list;
            }
        }

        public Road[] Дороги => _roadsCache ?? (_roadsCache = listДороги.Get_array<Road>());
        public Рельс[] Рельсы => _railsCache ?? (_railsCache = listДороги.Get_array<Рельс>());

        // ★ Пространственный индекс для дорог (Spatial Grid)
        private Dictionary<long, List<Road>> _roadGrid = new Dictionary<long, List<Road>>();
        private const double GRID_CELL_SIZE = 200.0; // Размер ячейки 200x200 метров

        // ★ Пространственный индекс для транспорта
        public Dictionary<long, List<Transport>> _transportGrid = new Dictionary<long, List<Transport>>();
        private readonly Stack<List<Transport>> freeCells = new Stack<List<Transport>>();
        // Возвращает кандидатов из целых ячеек сетки. Дистанцию до кузова и пересечение
        // траекторий проверяет вызывающий код. До построения сетки просматриваем весь парк.
        internal void CollectTraffic(DoublePoint center, List<Transport> result)
        {
            result.Clear();
            if (_transportGrid == null || _transportGrid.Count == 0)
            {
                foreach (Transport vehicle in транспорты) result.Add(vehicle);
                return;
            }
            const double range = 110;
            long x0 = (long)Math.Floor((center.x - range) / GRID_CELL_SIZE);
            long y0 = (long)Math.Floor((center.y - range) / GRID_CELL_SIZE);
            int nx = (int)Math.Floor((center.x + range) / GRID_CELL_SIZE) - (int)x0;
            int ny = (int)Math.Floor((center.y + range) / GRID_CELL_SIZE) - (int)y0;
            for (int i = 0; i <= nx; i++)
                for (int j = 0; j <= ny; j++)
                    if (_transportGrid.TryGetValue(((x0 + i) << 32) | (uint)(y0 + j), out var cell))
                        result.AddRange(cell);
        }
        // При каждом шаге физики меняется состав ячеек. Списки используем повторно,
        // поэтому ссылки на них нельзя сохранять между шагами.
        private void BuildTransportGrid()
        {
            foreach (var old in _transportGrid.Values)
            {
                old.Clear();
                freeCells.Push(old);
            }
            _transportGrid.Clear();
            foreach (Transport t in транспорты)
            {
                if (t == null || t.position == null) continue;

                long key = GetGridKey(t.position.x, t.position.y);
                if (!_transportGrid.TryGetValue(key, out var cell))
                {
                    cell = freeCells.Count > 0 ? freeCells.Pop() : new List<Transport>();
                    _transportGrid.Add(key, cell);
                }
                cell.Add(t);
            }
        }

        public long GetGridKey(double x, double y)
        {
            long cx = (long)Math.Floor(x / GRID_CELL_SIZE);
            long cy = (long)Math.Floor(y / GRID_CELL_SIZE);
            // Упаковываем две координаты в одно 64-битное число
            return (cx << 32) | (uint)cy;
        }

        private readonly Dictionary<long, List<Road>> _nearbyCells = new Dictionary<long, List<Road>>();
        private void BuildRoadGrid()
        {
            _roadGrid.Clear();
            _nearbyCells.Clear();
            foreach (Road r in ВсеДороги)
            {
                if (r == null) continue;

                // Длинный сплайн может проходить через несколько промежуточных ячеек.
                int samples = Math.Max(1, Math.Min(4096, (int)Math.Ceiling(r.Длина / (GRID_CELL_SIZE * 0.5))));
                for (int i = 0; i <= samples; i++)
                {
                    var p = i == 0 ? r.концы[0] : i == samples ? r.концы[1] :
                        r.НайтиКоординаты(r.Длина * i / samples, 0);
                    long key = GetGridKey(p.x, p.y);
                    if (!_roadGrid.TryGetValue(key, out var cell)) _roadGrid[key] = cell = new List<Road>();
                    if (!cell.Contains(r)) cell.Add(r);
                }
            }
        }
        public void ОбновитьВсеСвязиДорог() => MapGrid.Connect(ВсеДороги);

        private int _phaseTotal = 1;
        private int _phaseCurrent = 0;

        private void StartPhase(string text, int total)
        {
            _phaseTotal = Math.Max(1, total);
            _phaseCurrent = 0;
            MyGUI.status_string = text;
            MyGUI.load_status = 0; // ★ Сбрасываем полоску в ноль
            MainForm.ticklast = Environment.TickCount;
            MyGUI.Splash();
            Application.DoEvents();
        }

        private void StepPhase(int amount)
        {
            _phaseCurrent += amount;
            if (Environment.TickCount - MainForm.ticklast > 30 || _phaseCurrent >= _phaseTotal)
            {
                MainForm.ticklast = Environment.TickCount;
                int newStatus = (int)((long)MyGUI.load_max * _phaseCurrent / _phaseTotal);
                if (newStatus > MyGUI.load_max) newStatus = MyGUI.load_max;
                if (newStatus > MyGUI.load_status) MyGUI.load_status = newStatus;

                // ★ DoEvents вызывается всегда, чтобы окно не висло
                MyGUI.Splash();
                Application.DoEvents();
            }
        }


        public void Create_Meshes()
        {
            Create_Meshes(null);
        }

        internal void Create_Meshes(MethodInvoker onGroundReady)
        {
            // ═══════════════════════════════════════════════════════════════════
            //  ФАЗА 1: ЗАГРУЗКА МОДЕЛЕЙ (СБРОС ПОЛОСКИ В 0 И ТОЧНЫЙ РАСЧЕТ)
            // ═══════════════════════════════════════════════════════════════════
            int totalModelsWeight = ВсеДороги.Length * 1
                                  + контактныеПровода.Length * 1
                                  + контактныеПровода2.Length * 1
                                  + транспорты.Count * 50
                                  + сигнальныеСистемы.Length * 5
                                  + светофорныеСистемы.Length * 5;

            StartPhase(Localization.current_.load_models, totalModelsWeight);

            // 1. Дороги и рельсы
            for (int i = 0; i < ВсеДороги.Length; i++)
            {
                try
                {
                    ВсеДороги[i].CreateMesh();
                    if (ВсеДороги[i] is Рельс && (MainForm.in_editor || ((Рельс)ВсеДороги[i]).следующие_рельсы.Length > 1))
                        ((Рельс)ВсеДороги[i]).добавочные_провода.CreateMesh();
                }
                catch (Exception ex) { Logger.Log("Create_Meshes", "Road " + i + ": " + ex.Message); }
                StepPhase(1);
            }

            // 2. Троллейбусные провода
            for (int j = 0; j < контактныеПровода.Length; j++)
            {
                try { контактныеПровода[j].CreateMesh(); } catch (Exception ex) { Logger.Log("Create_Meshes", "Wire " + j + ": " + ex.Message); }
                StepPhase(1);
            }

            // 3. Трамвайные провода
            for (int k = 0; k < контактныеПровода2.Length; k++)
            {
                try { контактныеПровода2[k].CreateMesh(); } catch (Exception ex) { Logger.Log("Create_Meshes", "TramWire " + k + ": " + ex.Message); }
                StepPhase(1);
            }

            // 4. Подвижной состав (Игрок, AI и т.д.)
            var phaseTimer = System.Diagnostics.Stopwatch.StartNew();
            for (int l = 0; l < транспорты.Count; l++)
            {
                try { ((Transport)транспорты[l]).CreateMesh(this); } catch (Exception ex) { Logger.Log("Create_Meshes", "Transport " + l + ": " + ex.Message); }
                StepPhase(50);
            }

            Logger.Log("Startup", "Transport meshes ms = " + phaseTimer.ElapsedMilliseconds);
            Logger.Log("Startup", Common.MeshObject.ReuseStats);
            // 5. Сигналы и светофоры
            for (int m = 0; m < сигнальныеСистемы.Length; m++)
            {
                try { сигнальныеСистемы[m].CreateMesh(); } catch (Exception ex) { Logger.Log("Create_Meshes", "Signal: " + ex.Message); }
                StepPhase(5);
            }
            for (int m = 0; m < светофорныеСистемы.Length; m++)
            {
                try { светофорныеСистемы[m]?.CreateMesh(); } catch (Exception ex) { Logger.Log("Create_Meshes", "Svetofor: " + ex.Message); }
                StepPhase(5);
            }

            // ═══════════════════════════════════════════════════════════════════
            //  ФАЗА 2: ШЕЙДЕРЫ И ЗЕМЛЯ (СБРОС ПОЛОСКИ В 0)
            // ═══════════════════════════════════════════════════════════════════
            StartPhase(Localization.current_.load_shaders, 50);
            земля.CreateMesh();
            // До следующего StepPhase, который отдаёт управление таймеру отрисовки.
            if (onGroundReady != null) onGroundReady();
            StepPhase(25);

            if (SkyBox.draw && !MainForm.in_editor)
            {
                skybox.CreateMesh();
            }
            StepPhase(25);

            // ═══════════════════════════════════════════════════════════════════
            //  ФАЗА 3: ОБЪЕКТЫ (СБРОС ПОЛОСКИ В 0)
            // ═══════════════════════════════════════════════════════════════════
            StartPhase(Localization.current_.load_objects, объекты.Count);
            phaseTimer.Reset();
            phaseTimer.Start();

            // Файлы моделей .x не являются изображениями. Текстуры читает CreateMesh.
            for (int n = 0; n < объекты.Count; n++)
            {
                try { объекты[n].CreateMesh(); } catch (Exception ex) { Logger.Log("Create_Meshes", "Object " + n + ": " + ex.Message); }
                StepPhase(1);
            }

            Logger.Log("Startup", "Object meshes ms = " + phaseTimer.ElapsedMilliseconds);
            // ═══════════════════════════════════════════════════════════════════
            //  ФАЗА 4: ОСТАНОВКИ (СБРОС ПОЛОСКИ В 0)
            // ═══════════════════════════════════════════════════════════════════
            _pendingSigns.Clear();
            StartPhase(Localization.current_.load_stops, остановки.Count);

            for (int num8 = 0; num8 < остановки.Count; num8++)
            {
                try
                {
                    остановки[num8].CreateMesh();
                    if (MainForm.in_editor || Stop.неЗагружаемКартинки)
                        остановки[num8].ОбновитьКартинку();
                    else if (!остановки[num8].serviceStop)
                        _pendingSigns[остановки[num8]] = true;
                    if (!MainForm.in_editor) остановки[num8].ComputeMatrix();
                }
                catch (Exception ex) { Logger.Log("Create_Meshes", "Stop " + num8 + ": " + ex.Message); }
                StepPhase(1);
            }

            MyGUI.load_status = MyGUI.load_max;
            MyGUI.Splash();
            Application.DoEvents();
        }

        public void CreateSound(bool showProgress = true)
        {
            // ★ Запускаем фазу "Загрузка звуков"
            if (showProgress) StartPhase(Localization.current_.load_sounds, транспорты.Count);

            for (int i = 0; i < транспорты.Count; i++)
            {
                try { ((Transport)транспорты[i]).CreateSoundBuffers(); }
                catch (Exception ex) { Logger.Log("CreateSound", "Transport " + i + ": " + ex.Message); }

                if (showProgress) StepPhase(1);
            }

            if (!showProgress) return;
            MyGUI.load_status = MyGUI.load_max;
            MyGUI.Splash();
            Application.DoEvents();
        }

        private readonly Dictionary<Stop, bool> _pendingSigns = new Dictionary<Stop, bool>();

        public void RenderMeshes()
        {
            // ★ Провода не рисуем «тонкой» геометрией при малом масштабе —
            //   однопиксельные полоски исчезают, когда проект сжат до карты.
            bool thin = !MainForm.in_editor || MyDirect3D.масштаб > 2.5;

            // ★ ОПТИМИЗАЦИЯ ПРОВОДОВ: рисуем только то, что рядом
            DoublePoint camPos = MyDirect3D.Camera_Position.XZPoint;
            //double renderRadiusSq = 1500.0 * 1500.0; // Радиус видимости для проводов (1.5 км)
            double renderRadiusSq = GameSettings.RenderDistance * GameSettings.RenderDistance;

            MyDirect3D.SetThinGeometryMode(thin);
            foreach (Рельс r in Рельсы)
            {
                if (r.следующие_рельсы.Length > 1)
                {
                    // Проверяем дистанцию для стрелок
                    DoublePoint mid = r.НайтиКоординаты(r.Длина * 0.5, 0);
                    double dx = mid.x - camPos.x; double dy = mid.y - camPos.y;
                    if (dx * dx + dy * dy < renderRadiusSq)
                        r.добавочные_провода.Render();
                }
            }

            foreach (var w in контактныеПровода)
            {
                if (w == null) continue;
                // Берем середину провода
                double mx = (w.начало.x + w.конец.x) * 0.5;
                double my = (w.начало.y + w.конец.y) * 0.5;
                double dx = mx - camPos.x; double dy = my - camPos.y;
                if (dx * dx + dy * dy < renderRadiusSq) w.Render();
            }

            foreach (var w in контактныеПровода2)
            {
                if (w == null) continue;
                double mx = (w.начало.x + w.конец.x) * 0.5;
                double my = (w.начало.y + w.конец.y) * 0.5;
                double dx = mx - camPos.x; double dy = my - camPos.y;
                if (dx * dx + dy * dy < renderRadiusSq) w.Render();
            }


            MyDirect3D.SetThinGeometryMode(false);

            // ★ Если рисуем в редакторе при отдалении — провода во «взрослом» режиме
            //   надо повторить ещё раз с нормальной шириной. Это гарантирует, что
            //   они не теряются на масштабе карты.
            if (MainForm.in_editor && MyDirect3D.масштаб <= 2.5)
            {
                foreach (var w in контактныеПровода) w.Render();
                foreach (var w in контактныеПровода2) w.Render();
            }

            DoublePoint cam = MyDirect3D.Camera_Position.XZPoint;

            foreach (Transport t in транспорты)
            {
                if (t == null) continue;

                // ★ Если транспорт дальше 1000 метров от камеры — не рендерим
                if (t.position != null) // в Transport есть свойство position
                {
                    double dx = t.position.x - cam.x;
                    double dy = t.position.y - cam.y; // здесь y — это мировая Z
                    if (dx * dx + dy * dy > GameSettings.RenderDistance * GameSettings.RenderDistance)
                        continue;
                }

                t.Render();
            }
            foreach (var s in сигнальныеСистемы) s.Render();
            foreach (var s in светофорныеСистемы) s?.Render();
            // Рисуем текст только на видимых табличках, ближайшую первой.
            Stop nearestSign = null;
            double nearestSq = 350.0 * 350.0;
            foreach (Stop s in остановки)
            {
                if (s.model == null) continue;
                if (s.bounding_sphere != null && !MyDirect3D.SphereInFrustum(s.bounding_sphere))
                    continue;
                if (_pendingSigns.Count != 0 && _pendingSigns.ContainsKey(s) && s.road != null)
                {
                    DoublePoint delta = s.road.НайтиКоординаты(s.distance, 0) - camPos;
                    double sq = delta.x * delta.x + delta.y * delta.y;
                    if (sq < nearestSq) { nearestSq = sq; nearestSign = s; }
                }
                s.CheckCondition();
                s.Render();
            }
            if (nearestSign != null)
            {
                _pendingSigns.Remove(nearestSign);
                try { nearestSign.ОбновитьКартинку(); }
                catch (Exception ex) { Logger.Log("Stop.Sign", ex.Message); }
            }
            foreach (Объект o in объекты)
            {
                if (o.model == null) continue;
                if (o.bounding_sphere != null && !MyDirect3D.SphereInFrustum(o.bounding_sphere))
                    continue;
                o.CheckCondition();
                o.Render();
            }
        }

        public void RenderMeshes2() { skybox.Render(); земля.Render(); }

        /// <summary>
        /// Дороги, скрытые совпадающими участками с большим приоритетом.
        /// </summary>
        private Dictionary<Road, bool> _hiddenRoads = new Dictionary<Road, bool>();
        private bool _hiddenRoadsReady = false;
        private Трамвай tDepot;

        private bool RoadsAreCoincident(Road a, Road b)
        {
            // Совпадают оба конца в пределах 0.5 м и направления в пределах 0.01 рад.
            if ((a.концы[0] - b.концы[0]).Modulus > 0.5) return false;
            if ((a.концы[1] - b.концы[1]).Modulus > 0.5) return false;
            if (Math.Abs(a.направления[0] - b.направления[0]) > 0.01) return false;
            return true;
        }

        private void ComputeHiddenRoads()
        {
            _hiddenRoads.Clear();
            var all = ВсеДороги;
            // Проверяем только близкие начала дорог. Сохраняем исходный порядок
            // сравнения для одинаковых приоритетов и цепочек частичных совпадений.
            var cells = new Dictionary<System.Drawing.Point, List<int>>();
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == null) continue;
                DoublePoint p = all[i].концы[0];
                var key = new System.Drawing.Point((int)Math.Floor(p.x), (int)Math.Floor(p.y));
                List<int> bucket;
                if (!cells.TryGetValue(key, out bucket)) cells[key] = bucket = new List<int>();
                bucket.Add(i);
            }
            var candidates = new List<int>();
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == null || _hiddenRoads.ContainsKey(all[i])) continue;
                DoublePoint p = all[i].концы[0];
                candidates.Clear();
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        List<int> bucket;
                        if (cells.TryGetValue(new System.Drawing.Point((int)Math.Floor(p.x) + dx, (int)Math.Floor(p.y) + dy), out bucket))
                            foreach (int j in bucket) if (j > i) candidates.Add(j);
                    }
                candidates.Sort();
                foreach (int j in candidates)
                {
                    if (_hiddenRoads.ContainsKey(all[j]) || !RoadsAreCoincident(all[i], all[j])) continue;
                    if (all[i].приоритет >= all[j].приоритет) _hiddenRoads[all[j]] = true;
                    else { _hiddenRoads[all[i]] = true; break; }
                }
            }
            _hiddenRoadsReady = true;
        }

        private void UpdateSplashProgress(int currentWeight, int totalWeight, int baseProgress = 0)
        {
            if (totalWeight <= 0) return;

            // Считаем, сколько осталось от базового прогресса до 100%
            int range = MyGUI.load_max - baseProgress;
            if (range < 1) range = 1;

            int newStatus = baseProgress + (int)((long)range * currentWeight / totalWeight);
            if (newStatus > MyGUI.load_max) newStatus = MyGUI.load_max;

            if (Environment.TickCount - MainForm.ticklast > 30)
            {
                MainForm.ticklast = Environment.TickCount;

                if (newStatus > MyGUI.load_status)
                    MyGUI.load_status = newStatus;

                // ★ ФИКС ЗАВИСАНИЯ: DoEvents вызывается ВСЕГДА каждые 30 мс. 
                // Окно больше не будет белеть и виснуть.
                MyGUI.Splash();
                Application.DoEvents();
            }
        }


        public void RenderMeshesA()
        {

            if (!_hiddenRoadsReady) ComputeHiddenRoads();

            Road[] всеДороги = ВсеДороги;
            DoublePoint cam = MyDirect3D.Camera_Position.XZPoint;

            double scale = MyDirect3D.масштаб;
            if (scale < 0.5) scale = 0.5;
            double visibleHalf = Math.Max(MyDirect3D.Window_Width, MyDirect3D.Window_Height) / scale;
            double renderRadius = GameSettings.RenderDistance;
          //  double renderRadius = Math.Max(800.0, 2.0 * visibleHalf);

            for (int i = 0; i < всеДороги.Length; i++)
            {
                Road r = всеДороги[i];
                if (r == null || r.model == null) continue;
                if (!r.DrawOnTop && _hiddenRoads.ContainsKey(r)) continue;

                if (r.bounding_sphere != null)
                {
                    DoublePoint p = r.bounding_sphere.position.XZPoint;

                    // 1. Проверка дистанции (квадрат)
                    double dx = p.x - cam.x;
                    double dy = p.y - cam.y;
                    double distSq = dx * dx + dy * dy;

                    double rad = renderRadius + r.bounding_sphere.radius;
                    if (distSq > rad * rad) continue;

                    // ★ 2. НОВОЕ: Проверка попадания в поле зрения камеры (Frustum Culling)
                    if (!MyDirect3D.SphereInFrustum(r.bounding_sphere)) continue;
                }
                r.Render();
            }
        }


        public void UpdateSound(Игрок[] игроки, bool игра_активна)
		{
			if (игроки == null || игроки.Length == 0 || игроки[0] == null || MyXAudio2.Device == null) return;
			MyXAudio2.Device.UpdateListner(ref игроки[0].cameraPosition, ref игроки[0].cameraRotation);
			foreach (Transport item in транспорты) item.UpdateSound(игроки, игра_активна);
		}

        /// <summary>
        /// Разбирает время рейса. Принимает:
        ///   - "25380"    — секунды от полуночи (стандарт TML);
        ///   - "7:03"     — часы:минуты;
        ///   - "07:03:15" — часы:минуты:секунды.
        /// Возвращает 0, если разобрать не удалось.
        /// </summary>
        public static double РазобратьВремя(string raw)
        {
            // string.IsNullOrWhiteSpace недоступен на .NET 3.5 — делаем вручную.
            if (raw == null) return 0.0;
            raw = raw.Trim();
            if (raw.Length == 0) return 0.0;

            if (raw.IndexOf(':') >= 0)
            {
                string[] parts = raw.Split(':');
                double h = 0, m = 0, s = 0;
                if (parts.Length >= 2)
                {
                    double.TryParse(parts[0], System.Globalization.NumberStyles.Any,
                        System.Globalization.CultureInfo.InvariantCulture, out h);
                    double.TryParse(parts[1], System.Globalization.NumberStyles.Any,
                        System.Globalization.CultureInfo.InvariantCulture, out m);
                }
                if (parts.Length >= 3)
                    double.TryParse(parts[2], System.Globalization.NumberStyles.Any,
                        System.Globalization.CultureInfo.InvariantCulture, out s);
                return h * 3600.0 + m * 60.0 + s;
            }

            double v;
            if (double.TryParse(raw, System.Globalization.NumberStyles.Any,
                System.Globalization.CultureInfo.InvariantCulture, out v))
                return v;
            return 0.0;
        }

        /// <summary>
        /// Время пригодно для использования? Меньше минуты от полуночи или
        /// больше 30 часов — почти наверняка мусор.
        /// </summary>
        public static bool ВремяГодное(double t)
        {
            return t > 60.0 && t < 108000.0;
        }

        public void ДобавитьТранспорт(MainForm.НастройкиЗапуска настройки, Game игра)
        {
            try
            {
                ДобавитьТранспорт_impl(настройки, игра);
            }
            catch (Exception ex)
            {
                Logger.Log("World.ДобавитьТранспорт", "Fatal: " + ex);
            }
        }


        /// <summary>
        /// Свободна ли точка для ПС с продольным полувылетом halfLen.
        /// НЕ использует _transportGrid — во время спавна сетка ещё пуста.
        /// </summary>
        private bool МестоСвободно(Road дорога, double расстояние, double halfLen, double зазор)
        {
            if (дорога == null) return false;
            DoublePoint p = дорога.НайтиКоординаты(расстояние, 0.0);
            foreach (Transport t in транспорты)
            {
                if (t == null) continue;
                DoublePoint tp = t.position;
                if (double.IsNaN(tp.x) || double.IsNaN(tp.y)) continue;
                double need = halfLen + Math.Max(t.length0, t.length1) + зазор;
                double dx = tp.x - p.x, dy = tp.y - p.y;
                if (dx * dx + dy * dy < need * need) return false;
            }
            return true;
        }

        /// <summary>
        /// Подбирает свободную точку вдоль дороги: исходная, затем поочерёдно
        /// назад/вперёд шагами по габариту. назад — чтобы не проскочить остановку.
        /// </summary>
        private bool НайтиСвободнуюТочку(Road дорога, ref double расстояние,
                                         double halfLen, bool нуженПровод)
        {
            if (дорога == null) return false;
            double len = дорога.Длина;
            double шаг = Math.Max(6.0, 2.0 * halfLen + 2.0);
            for (int k = 0; k < 40; k++)
            {
                double d;
                if (k == 0) d = расстояние;
                else
                {
                    double sgn = (k % 2 == 1) ? -1.0 : 1.0;
                    d = расстояние + sgn * ((k + 1) / 2) * шаг;
                }
                if (d < 2.0 || d > len - 2.0) continue;
                if (!МестоСвободно(дорога, d, halfLen, 2.0)) continue;
                if (нуженПровод)
                {
                    Double3DPoint probe = default(Double3DPoint);
                    probe.XZPoint = дорога.НайтиКоординаты(d, 0.0);
                    probe.y = дорога.НайтиВысоту(d);
                    if (!ЕстьПроводНадТочкой(probe, 1.5)) continue;
                }
                расстояние = d;
                return true;
            }
            return false;
        }

        public void ДобавитьТранспорт_impl(MainForm.НастройкиЗапуска настройки, Game игра)
		{
			if (игра == null) игра = new Game();

            MyGUI.load_status = 0;
			MyGUI.status_string = Localization.current_.load_models;
			MyGUI.Splash();
			Application.DoEvents();

            List<Order> всеНаряды = ВсеНаряды;
            for (int i = 0; i < всеНаряды.Count; i++)
            {
                Order ord = всеНаряды[i];
                if (ord == null || ord.рейсы == null || ord.рейсы.Length == 0)
                {
                    всеНаряды.RemoveAt(i); i--; continue;
                }
                int lastIdx = ord.рейсы.Length - 1;
                Trip lastTrip = ord.рейсы[lastIdx];
                if (lastTrip == null || !(lastTrip.время_прибытия >= time))
                {
                    всеНаряды.RemoveAt(i); i--;
                }
            }
            // ★ Считаем общий вес для ВСЕЙ фазы "Загрузка моделей"
            int totalModelsWeight = (настройки.количествоИгроков + всеНаряды.Count) * 50
                                  + ВсеДороги.Length * 1
                                  + контактныеПровода.Length * 1
                                  + контактныеПровода2.Length * 1
                                  + сигнальныеСистемы.Length * 5
                                  + светофорныеСистемы.Length * 5;

            StartPhase(Localization.current_.load_models, totalModelsWeight);

            List<Transport>[] array = new List<Transport>[парки.Length];
			for (int j = 0; j < парки.Length; j++) array[j] = new List<Transport>();

			игра.игроки = new Игрок[настройки.количествоИгроков];
			for (int k = 0; k < настройки.количествоИгроков; k++)
			{
                StepPhase(50);

                Transport transport = null;
				MainForm.НастройкиЗапускаИгрока настройкиЗапускаИгрока = настройки.игроки[k];
                Trip рейс = null;
                bool from_park = false;
				игра.игроки[k] = new Игрок();
				игра.игроки[k].cameraPositionChange = Double3DPoint.Zero;
				игра.игроки[k].cameraRotationChange = DoublePoint.Zero;
				игра.игроки[k].bindingIndex = настройкиЗапускаИгрока.bindingIndex;
                игра.игроки[k].inputGuid = настройкиЗапускаИгрока.inputGuid;
				игра.игроки[k].поворачиватьКамеру = настройки.поворачиватьКамеру;
                // ─────────────────────────────────────────────────────────
                //  Спавн без транспорта: у остановки или по координатам.
                // ─────────────────────────────────────────────────────────
                int spawnMode = настройкиЗапускаИгрока.spawnMode;

                if (spawnMode == 1 || spawnMode == 2)
                {
                    Double3DPoint camPos = new Double3DPoint(0.0, 4.0, 0.0);
                    DoublePoint camRot = new DoublePoint(0.0, -0.15);

                    if (spawnMode == 1)
                    {
                        int si = настройкиЗапускаИгрока.spawnStopIndex;
                        bool ok = false;
                        if (остановки != null && si >= 0 && si < остановки.Count)
                        {
                            Stop s = остановки[si];
                            if (s != null && s.road != null)
                            {
                                DoublePoint p = s.road.НайтиКоординаты(s.distance, 0.0);
                                double h = s.road.НайтиВысоту(s.distance) + 4.0;
                                camPos = new Double3DPoint(p.x, h, p.y);
                                double ang = s.road.НайтиНаправление(s.distance);
                                camRot = new DoublePoint(ang, -0.15);
                                ok = true;
                            }
                        }
                        // ★ Фолбэк: спавн-остановка невалидна → первая дорога мира.
                        if (!ok && ВсеДороги.Length > 0)
                        {
                            Logger.Log("World.Player", "Spawn stop invalid, using first road");
                            Road r = ВсеДороги[0];
                            double d = r.Длина * 0.5;
                            DoublePoint p = r.НайтиКоординаты(d, 0.0);
                            double h = r.НайтиВысоту(d) + 4.0;
                            camPos = new Double3DPoint(p.x, h, p.y);
                            camRot = new DoublePoint(r.НайтиНаправление(d), -0.15);
                        }
                    }
                    else // spawnMode == 2 — по координатам
                    {
                        double x = настройкиЗапускаИгрока.spawnX;
                        double y = настройкиЗапускаИгрока.spawnY;

                        // ★ Fallback (0,0) → первая дорога — только если не отключён.
                        //   В режиме -editor-play мы хотим именно (0,0).
                        if (!disableSpawnZeroFallback
                            && Math.Abs(x) < 0.01 && Math.Abs(y) < 0.01
                            && ВсеДороги.Length > 0)
                        {
                            Logger.Log("World.Player", "Spawn coords (0,0), using first road");
                            Road r = ВсеДороги[0];
                            double d = r.Длина * 0.5;
                            DoublePoint p = r.НайтиКоординаты(d, 0.0);
                            x = p.x; y = p.y;
                        }

                        double h = земля.GetHeight(new DoublePoint(x, y)) + 4.0;
                        camPos = new Double3DPoint(x, h, y);
                        camRot = new DoublePoint(0.0, -0.15);

                        if (disableSpawnZeroFallback)
                        {
                            Logger.Log("World.Player",
                                "Editor-play: spawn at (" + x.ToString("0.0") + ", " + y.ToString("0.0")
                                + "), y=" + h.ToString("0.00"));
                        }
                    }

                    игра.игроки[k].cameraPosition = camPos;
                    игра.игроки[k].cameraRotation = camRot;
                    игра.игроки[k].cameraPositionChange = Double3DPoint.Zero;
                    игра.игроки[k].cameraRotationChange = DoublePoint.Zero;

                    // ★ Без транспорта — игрок просто осматривает мир.
                    игра.игроки[k].управляемыйОбъект = null;
                    игра.игроки[k].объектПривязки = null;

                    Logger.Log("World.Player",
                        "Игрок '" + настройкиЗапускаИгрока.имя +
                        "' — спавн без транспорта (режим " + spawnMode + ")");

                    continue; // к следующему игроку, транспорт не создаём
                }

                МодельТранспорта модельТранспорта = null;
                int num2 = -1;
                string transportName = настройкиЗапускаИгрока.подвижнойСостав;

                string rTram = Localization.current_.random_tram ?? "Случайный трамвай";
                string rTrol = Localization.current_.random_trol ?? "Случайный троллейбус";
                string rBus = Localization.current_.random_bus ?? "Случайный автобус";

                if ((transportName == "Случайный трамвай" || transportName == rTram) && Модели.Трамваи.Count > 0)
                {
                    num2 = 0;
                    модельТранспорта = Модели.Трамваи[Cheats._random.Next(Модели.Трамваи.Count)];
                }
                else if ((transportName == "Случайный троллейбус" || transportName == rTrol) && Модели.Троллейбусы.Count > 0)
                {
                    num2 = 1;
                    модельТранспорта = Модели.Троллейбусы[Cheats._random.Next(Модели.Троллейбусы.Count)];
                }
                else if ((transportName == "Случайный автобус" || transportName == rBus) && Модели.Автобусы.Count > 0)
                {
                    num2 = 2;
                    модельТранспорта = Модели.Автобусы[Cheats._random.Next(Модели.Автобусы.Count)];
                }
                else
                {
                    foreach (МодельТранспорта item in Модели.Трамваи) if (item.MatchesSelection(transportName)) { num2 = 0; модельТранспорта = item; }
                    foreach (МодельТранспорта item2 in Модели.Троллейбусы) if (item2.MatchesSelection(transportName)) { num2 = 1; модельТранспорта = item2; }
                    foreach (МодельТранспорта item3 in Модели.Автобусы) if (item3.MatchesSelection(transportName)) { num2 = 2; модельТранспорта = item3; }
                }
                if (модельТранспорта == null || num2 == -1)
				{
					Logger.Log("World", "Couldn't find model " + настройкиЗапускаИгрока.подвижнойСостав + " for player " + настройкиЗапускаИгрока.имя);
					continue;
				}

                Управление управление = (настройки.автоматическоеУправление ? Управление.Автоматическое : Управление.Ручное);

                // ★ ИСПРАВЛЕНИЕ: Безопасный выбор маршрута для игрока
                Route route = new Route(num2, "-");
                if (настройкиЗапускаИгрока.маршрут > 0 && маршруты.Length != 0)
                {
                    if (настройкиЗапускаИгрока.маршрут > 1 && настройкиЗапускаИгрока.маршрут - 2 < маршруты.Length)
                    {
                        Route selectedRoute = маршруты[настройкиЗапускаИгрока.маршрут - 2];

                        // ★ Проверяем, подходит ли выбранный маршрут под тип транспорта игрока (num2)
                        if (selectedRoute != null && selectedRoute.typeOfTransport == num2)
                        {
                            route = selectedRoute;
                        }
                        else
                        {
                            // Если игрок выбрал маршрут не того типа (например, автобусный для троллейбуса),
                            // принудительно даем ему случайный маршрут правильного типа.
                            Logger.Log("World.Player", "Выбранный маршрут не соответствует типу ПС. Выбираем случайный.");
                            List<Route> list = new List<Route>();
                            foreach (Route route2 in маршруты)
                                if (route2.typeOfTransport == num2) list.Add(route2);

                            if (list.Count > 0)
                                route = list[Cheats._random.Next(list.Count)];
                        }
                    }
                    else
                    {
                        // Выбор случайного маршрута правильного типа
                        try
                        {
                            List<Route> list = new List<Route>();
                            foreach (Route route2 in маршруты)
                                if (route2.typeOfTransport == num2) list.Add(route2);

                            if (list.Count > 0) route = list[Cheats._random.Next(list.Count)];
                        }
                        catch { Logger.Log("World", "Random route not selected for player " + настройкиЗапускаИгрока.имя); }
                    }
                }
                Парк парк = парки[Cheats._random.Next(парки.Length)];
				Order order = new Order(парк, route, "-", настройкиЗапускаИгрока.подвижнойСостав);
				if (настройкиЗапускаИгрока.наряд > 1 && настройкиЗапускаИгрока.наряд - 2 < route.orders.Length) order = route.orders[настройкиЗапускаИгрока.наряд - 2];
				else if (настройкиЗапускаИгрока.наряд == 1)
				{
					try { order = route.orders[Cheats._random.Next(route.orders.Length)]; }
					catch { Logger.Log("World", "Random order not selected for player " + настройкиЗапускаИгрока.имя); }
				}
				Road дорога;
				if (num2 != 0)
				{
					try { дорога = Дороги[Cheats._random.Next(Дороги.Length)]; }
					catch
					{
						дорога = new Road(0.0, 0.0, 20.0, 0.0, 0.0, прямая: true, 1.0, 1.0);
						дорога.следующиеДороги = new Road[1] { дорога };
						дорога.предыдущиеДороги = new Road[1] { дорога };
						дорога.соседниеДороги = new Road[1] { дорога };
					}
				}
				else
				{
					try { дорога = Рельсы[Cheats._random.Next(Рельсы.Length)]; }
					catch
					{
						дорога = new Рельс(0.0, 0.0, 20.0, 0.0, 0.0, прямой: true);
						дорога.следующиеДороги = new Road[1] { дорога };
						дорога.предыдущиеДороги = new Road[1] { дорога };
						дорога.соседниеДороги = new Road[1] { дорога };
					}
				}
                bool нуженПровод = (num2 == 1); // троллейбус
                double расстояние_по_дороге = Cheats._random.NextDouble() * дорога.Длина;
                for (int attempt = 0; attempt < 30; attempt++)
                {
                    if (ТочкаСвободна(дорога, расстояние_по_дороге, 20.0)
                        && ТочкаПригоднаДляСпавна(дорога, расстояние_по_дороге, нуженПровод))
                        break;
                    расстояние_по_дороге = Cheats._random.NextDouble() * дорога.Длина;
                }
                if (order != null)
				{
					всеНаряды.Remove(order);
					парк = order.парк;
					Найти_положение_наряда(order, ref рейс, ref дорога, ref расстояние_по_дороге, ref from_park);
				}
                // =========================================================
                //  Страховка для игрока: пока время отправления не наступило,
                //  ПС (даже под управлением игрока) должен стоять в парке.
                //  Раньше при «мусорном» времени рейса игрок появлялся прямо
                //  на дороге, а парк оставался пустым.
                // =========================================================
                if (!from_park
                    && рейс != null
                    && парк != null
                    && парк.пути_стоянки != null
                    && парк.пути_стоянки.Length > 0)
                {
                    bool времяГодное = ВремяГодное(рейс.время_отправления)
                                    && ВремяГодное(рейс.время_прибытия);

                    bool ещё_не_пора = времяГодное && time < рейс.время_отправления && !МежрейсовыйОтстой(order, рейс);
                    bool мусорное = !времяГодное;

                    if (ещё_не_пора || мусорное)
                    {
                        from_park = true;
                        дорога = парк.выезд != null ? парк.выезд : парк.пути_стоянки[0];
                        расстояние_по_дороге = Cheats._random.NextDouble()
                            * Math.Min(Math.Abs(дорога.Длина - 20.0), дорога.Длина);

                        if (мусорное)
                        {
                            Logger.Log("World.Player",
                                "Игрок '" + настройкиЗапускаИгрока.имя +
                                "': рейс без корректного времени — в парк");
                        }
                    }
                }
                // Положение и остановки должны принадлежать одному и тому же рейсу наряда.
                // Копия первого рейса нужна только при свободном выборе маршрута без расписания.
                bool scheduled = рейс != null;
                if (!scheduled && route.trips.Count > 0)
                    рейс = route.trips[0].Clone(time);
                игра.игроки[k].cameraPosition = new Double3DPoint(0.0, 2.0, 0.0);
				игра.игроки[k].cameraRotation = new DoublePoint(0.0, -0.1);
                // ================== ПРОВЕРКИ СПАВНА ==================
                // 1) Тип сплайна должен соответствовать типу транспорта.
                if (num2 == 0)   // трамвай
                {
                    if (!(дорога is Рельс))
                    {
                        if (Рельсы.Length > 0)
                        {
                            дорога = Рельсы[Cheats._random.Next(Рельсы.Length)];
                            расстояние_по_дороге = Cheats._random.NextDouble() * дорога.Длина;
                        }
                        else
                        {
                            Logger.Log("World", "No rails — tram spawn skipped");
                            continue;
                        }
                    }
                }
                else             // троллейбус (num2 == 1) или автобус (num2 == 2)
                {
                    if (дорога is Рельс)
                    {
                        if (Дороги.Length > 0)
                        {
                            дорога = Дороги[Cheats._random.Next(Дороги.Length)];
                            расстояние_по_дороге = Cheats._random.NextDouble() * дорога.Длина;
                        }
                        else
                        {
                            Logger.Log("World", "No roads — trolley/bus spawn skipped");
                            continue;
                        }
                    }
                }

                // При свободном спавне ищем КС по всей карте. При наличии наряда
                // поиск свободной точки под проводом ниже ограничен назначенной дорогой.
                if (num2 == 1 && !scheduled)
                {
                    bool hasWire = false;
                    for (int attempt = 0; attempt < 30; attempt++)
                    {
                        Double3DPoint probe = default(Double3DPoint);
                        probe.XZPoint = дорога.НайтиКоординаты(расстояние_по_дороге, 0.0);
                        probe.y = дорога.НайтиВысоту(расстояние_по_дороге);

                        if (ЕстьПроводНадТочкой(probe, 1.0)) { hasWire = true; break; }

                        if (Дороги.Length == 0) break;
                        дорога = Дороги[Cheats._random.Next(Дороги.Length)];
                        расстояние_по_дороге = Cheats._random.NextDouble() * дорога.Длина;
                    }
                    if (!hasWire)
                    {
                        Logger.Log("World",
                            "Trolleybus spawn skipped — no wires for player " + настройкиЗапускаИгрока.имя);
                        continue;
                    }
                }
                // =====================================================
                if (num2 == 0)   // трамвай
                {
                    if (!(дорога is Рельс))
                    {
                        if (Рельсы.Length > 0)
                        {
                            дорога = Рельсы[Cheats._random.Next(Рельсы.Length)];
                            расстояние_по_дороге = Cheats._random.NextDouble() * дорога.Длина;
                        }
                        else
                        {
                            Logger.Log("World", "No rails — tram spawn skipped");
                            continue;
                        }
                    }
                }
                else             // троллейбус / автобус
                {
                    if (дорога is Рельс)
                    {
                        if (Дороги.Length > 0)
                        {
                            дорога = Дороги[Cheats._random.Next(Дороги.Length)];
                            расстояние_по_дороге = Cheats._random.NextDouble() * дорога.Длина;
                        }
                        else
                        {
                            Logger.Log("World", "No roads — trolley/bus spawn skipped");
                            continue;
                        }
                    }
                }

                switch (num2)
				{
				case 0:
					if (!(дорога is Рельс)) Logger.Log("World", "Attempt to place tramway on road for player " + настройкиЗапускаИгрока.имя);
					else transport = new Трамвай.ОбычныйТрамвай(модельТранспорта, (Рельс)дорога, расстояние_по_дороге, управление, парк, route, order);
					break;
				case 1:
				case 2:
				{
					Double3DPoint d3 = default(Double3DPoint);
					d3.XZPoint = дорога.НайтиКоординаты(расстояние_по_дороге, 0.0);
					d3.y = дорога.НайтиВысоту(расстояние_по_дороге);
					DoublePoint направление = new DoublePoint(дорога.НайтиНаправление(расстояние_по_дороге), дорога.НайтиНаправлениеY(расстояние_по_дороге));
					transport = new Троллейбус.ОбычныйТроллейбус(модельТранспорта, d3, направление, управление, парк, route, order);
					transport.SetPosition(дорога, расстояние_по_дороге, 0.0, Double3DPoint.Zero, DoublePoint.Zero, this);
					break;
				}
				}
				if (transport == null) continue;
				игра.игроки[k].управляемыйОбъект = transport;
				игра.игроки[k].объектПривязки = transport;
                transport.наряд = order;
                transport.рейс = рейс;

                if (!from_park && дорога != null &&
                    !(МежрейсовыйОтстой(order, рейс) && РазместитьНаКонечной(transport, дорога)))
                {
                    double halfLen = Math.Max(transport.length0, transport.length1);
                    if (halfLen < 3.0) halfLen = 6.0;
                    double dp = расстояние_по_дороге;
                    if (НайтиСвободнуюТочку(дорога, ref dp, halfLen, num2 == 1))
                    {
                        if (Math.Abs(dp - расстояние_по_дороге) > 0.5)
                        {
                            Logger.Log("Spawn", "разведение игрока: "
                                + расстояние_по_дороге.ToString("0") + " → " + dp.ToString("0"));
                            расстояние_по_дороге = dp;
                            transport.SetPosition(дорога, dp, 0.0, Double3DPoint.Zero, DoublePoint.Zero, this);
                        }
                    }
                }

                transport.ИнициализироватьПорядокОстановок(time);

                if (transport is Троллейбус)
				{
					Троллейбус.Штанга[] штанги = ((Троллейбус)transport).штанги;
					foreach (Троллейбус.Штанга штанга in штанги)
					{
						штанга.НайтиПровод(контактныеПровода);
                        // ★ Всегда поднимаем штанги — даже если под точкой спавна провода нет.
                        //   Иначе бот стоит с опущенными штангами, не получает питание
                        //   и не может тронуться с места.
                        штанга.поднимается = true;
                        if (штанга.Провод != null) { штанга.поднимается = true; штанга.Обновить(включенТэд: false); штанга.угол = штанга.уголNormal; }
					}
				}
				else
				{
					Трамвай.Токоприёмник_new токоприёмник = ((Трамвай)transport).токоприёмник;
					((Трамвай)transport).Обновить(this, new Игрок[0]);
					токоприёмник.НайтиПровод(контактныеПровода2);
					if (токоприёмник.Провод != null) { токоприёмник.поднимается = true; токоприёмник.высота = токоприёмник.обычная_высота_max; }
				}
				if (!transport.SetCamera(0, игра.игроки[k]))
				{
					игра.игроки[k].cameraRotation = new DoublePoint(transport.direction, transport.НаправлениеY - 0.1);
					игра.игроки[k].cameraPosition = Double3DPoint.Multiply(new Double3DPoint(8.0, 2.5, 0.0), transport.Координаты3D, игра.игроки[k].cameraRotation);
				}
				транспорты.Add(transport);
				if (from_park)
				{
					for (int m = 0; m < парки.Length; m++) if (парк == парки[m]) array[m].Add(transport);
				}
			}

			for (int n = 0; n < всеНаряды.Count; n++)
			{
                StepPhase(50);

                Road дорога2 = null;
				double расстояние_по_дороге2 = 0.0;
				Trip рейс2 = null;
				bool from_park2 = false;
                Найти_положение_наряда(всеНаряды[n], ref рейс2, ref дорога2, ref расстояние_по_дороге2, ref from_park2);
                bool отстой = МежрейсовыйОтстой(всеНаряды[n], рейс2);
                if (!отстой && рейс2 != null && time < рейс2.время_отправления)
                {
                    from_park2 = true;

                    if (всеНаряды[n].парк != null && всеНаряды[n].парк.выезд != null)
                    {
                        дорога2 = всеНаряды[n].парк.выезд;
                        расстояние_по_дороге2 = Cheats._random.NextDouble() * 20.0;
                    }
                    else if (всеНаряды[n].парк != null && всеНаряды[n].парк.пути_стоянки.Length > 0)
                    {
                        дорога2 = всеНаряды[n].парк.пути_стоянки[0];
                        расстояние_по_дороге2 = Cheats._random.NextDouble() * 20.0;
                    }
                }
                if (рейс2 == null || дорога2 == null) continue;

				//решение проблемы со спавном всего и не там
                int типТранспорта = всеНаряды[n].маршрут.typeOfTransport;
                bool wantRail = (типТранспорта == 0);

                // Отбираем из маршрута только дороги подходящего типа.
                List<Road> suitableRoads = new List<Road>();
                if (рейс2.pathes != null)
                {
                    foreach (Road r in рейс2.pathes)
                    {
                        if (r == null) continue;
                        if (wantRail && r is Рельс) suitableRoads.Add(r);
                        else if (!wantRail && !(r is Рельс)) suitableRoads.Add(r);
                    }
                }
                if (suitableRoads.Count == 0)
                {
                    Logger.Log("World", "Narad spawn skipped: route " + всеНаряды[n].номер
                                         + " has no roads of the right type");
                    continue;
                }

                // Если исходная точка не подходит по типу — заменяем на первую из подходящих.
                if ((wantRail && !(дорога2 is Рельс)) || (!wantRail && дорога2 is Рельс))
                {
                    дорога2 = suitableRoads[0];
                    расстояние_по_дороге2 = Cheats._random.NextDouble() * дорога2.Длина;
                }

                // ★ Если наряд выезжает ИЗ ПАРКА (from_park2) — дорога2/расстояние
                //   уже выставлены Найти_положение_наряда() на парковый выезд.
                //   Переставлять их на «случайную свободную дорогу» и проверять КС
                //   нельзя: финальная расстановка всё равно поместит транспорт на
                //   пути_стоянки парка. Иначе троллейбус оказывается вне парка,
                //   а если КС над выбранной точкой нет — вообще не спавнится.
                bool найдено = true;
                // ─────────────────────────────────────────────────────────────
                //  Выбор дороги для спавна.
                //  Если ПС стоит в парке (from_park2 == true) — дорога УЖЕ
                //  выбрана как парк.выезд/путь стоянки. Её нельзя перетирать
                //  случайной дорогой маршрута, иначе ПС окажется вне парка.
                // ─────────────────────────────────────────────────────────────
                if (!from_park2)
                {
                    if ((wantRail && !(дорога2 is Рельс)) || (!wantRail && дорога2 is Рельс))
                    {
                        дорога2 = suitableRoads[0];
                        расстояние_по_дороге2 = Cheats._random.NextDouble() * дорога2.Длина;
                    }
                }
                else
                {
                    // Убеждаемся, что парковый выезд совпадает по типу с ПС.
                    bool wrongType = (wantRail && !(дорога2 is Рельс))
                                  || (!wantRail && дорога2 is Рельс);
                    if (wrongType)
                    {
                        Road alt = null;
                        if (всеНаряды[n].парк != null)
                        {
                            foreach (Road pr in всеНаряды[n].парк.пути_стоянки)
                            {
                                if (pr == null) continue;
                                if (wantRail && pr is Рельс) { alt = pr; break; }
                                if (!wantRail && !(pr is Рельс)) { alt = pr; break; }
                            }
                        }
                        if (alt == null)
                        {
                            Logger.Log("World",
                                "Narad " + всеНаряды[n].номер + ": нет подходящего пути в парке");
                            continue;
                        }
                        дорога2 = alt;
                        расстояние_по_дороге2 = Cheats._random.NextDouble() * 20.0;
                    }
                }
                // Для троллейбуса — проверка КС на выбранной точке (тоже среди suitableRoads).
                if (типТранспорта == 1 && !отстой)
                {
                    bool hasWire = false;
                    for (int attempt = 0; attempt < 30; attempt++)
                    {
                        Double3DPoint probe = default(Double3DPoint);
                        probe.XZPoint = дорога2.НайтиКоординаты(расстояние_по_дороге2, 0.0);
                        probe.y = дорога2.НайтиВысоту(расстояние_по_дороге2);

                        if (ЕстьПроводНадТочкой(probe, 1.0)) { hasWire = true; break; }

                        дорога2 = suitableRoads[Cheats._random.Next(suitableRoads.Count)];
                        расстояние_по_дороге2 = Cheats._random.NextDouble() * дорога2.Длина;
                    }
                    if (!hasWire)
                    {
                        Logger.Log("World", "Trolleybus narad spawn skipped — no wires (route "
                                             + всеНаряды[n].номер + ")");
                        continue;
                    }
                }
                if (!найдено)
                {
                    // Все места заняты — с некоторой вероятностью заспавним всё равно,
                    // чтобы не терять наряды, но понизим плотность.
                    Logger.Log("World", "Narad spawn: no free spot for route " + всеНаряды[n].номер);
                }
                    
                    // === ЕСЛИ РЕЙС ЕЩЁ НЕ НАЧАЛСЯ — СТАВИМ В ПАРК ===
                    // Троллейбус, который должен выйти позже, но пока стоит в депо.
                    // Раньше from_park2 выставлялся только когда дорога отправления совпадала
                    // с парковым выездом. Если в .city это поле пустое/неверное — ПС
                    // уезжал в случайную точку маршрута, и в парке никого не было.

                    bool назначенВПарк = from_park2;
                    if (!назначенВПарк
                        && рейс2 != null
                        && всеНаряды[n].парк != null
                        && всеНаряды[n].парк.пути_стоянки.Length > 0
                        && time < рейс2.время_отправления)
                    {
                        // первый рейс наряда?
                        bool первый = всеНаряды[n].рейсы.Length > 0
                                      && всеНаряды[n].рейсы[0] == рейс2;
                        if (первый)
                        {
                            назначенВПарк = true;
                            from_park2 = true;
                            дорога2 = всеНаряды[n].парк.выезд != null
                                      ? всеНаряды[n].парк.выезд
                                      : всеНаряды[n].парк.пути_стоянки[0];
                            расстояние_по_дороге2 = Cheats._random.NextDouble() * 20.0;
                        }
                    }
                    Transport transport2 = null;
                    // ---- Страховка: если время рейса битое или все рейсы прошли —
                    //      гарантированно ставим ПС в парк. Раньше это делалось только
                    //      по from_park2, который зависел от корректной даты рейса. ----
                    if (всеНаряды[n].парк != null
                        && всеНаряды[n].парк.пути_стоянки.Length > 0)
                    {
                        bool всеВПрошлом = true;
                        bool естьМусор = false;

                        for (int ri = 0; ri < всеНаряды[n].рейсы.Length; ri++)
                        {
                            var tripR = всеНаряды[n].рейсы[ri];
                            if (tripR == null) continue;

                            if (!ВремяГодное(tripR.время_прибытия))
                            {
                                естьМусор = true;
                                continue;
                            }
                            if (tripR.время_прибытия > time) { всеВПрошлом = false; break; }
                        }

                        if (естьМусор || всеВПрошлом)
                        {
                            назначенВПарк = true;
                            from_park2 = true;
                            дорога2 = всеНаряды[n].парк.выезд != null
                                      ? всеНаряды[n].парк.выезд
                                      : всеНаряды[n].парк.пути_стоянки[0];
                            расстояние_по_дороге2 = Cheats._random.NextDouble() * 20.0;

                            if (естьМусор)
                                Logger.Log("World.Narad",
                                    "Наряд " + всеНаряды[n].номер + ": битое время, ПС в парк");
                        }
                    }
                    switch (всеНаряды[n].маршрут.typeOfTransport)
				{
				case 0:
				{
                            if (!(дорога2 is Рельс))
                            {
                                Logger.Log("World", "Attempt to place tramway (route " + всеНаряды[n].номер + ") on road");
                                continue;
                            }
                            if (Модели.Трамваи.Count == 0) continue;
                            МодельТранспорта model = null;
                            string rTram = Localization.current_.random_tram ?? "Случайный трамвай";

                            // ★ НОВАЯ ЛОГИКА ВЫБОРА МОДЕЛИ:
                            if (всеНаряды[n].transport == "" || всеНаряды[n].transport == "Случайный" || всеНаряды[n].transport == rTram)
                            {
                                model = Модели.Трамваи[Cheats._random.Next(0, Модели.Трамваи.Count)];
                            }
                            else
                            {
                                foreach (МодельТранспорта it in Модели.Трамваи)
                                    if (it.name == всеНаряды[n].transport) { model = it; break; }
                                if (model == null)
                                    model = Модели.Трамваи[Cheats._random.Next(0, Модели.Трамваи.Count)];
                            }

                            if (!(дорога2 is Рельс)) Logger.Log("World", "Attempt to place tramway (route " + всеНаряды[n].номер + ") on road");
                            else transport2 = new Трамвай.ОбычныйТрамвай(model, (Рельс)дорога2, расстояние_по_дороге2, Управление.Автоматическое, всеНаряды[n].парк, всеНаряды[n].маршрут, всеНаряды[n]);
                            break;
                }
				case 1:
				{
                            if (дорога2 is Рельс)
                            {
                                if (Дороги.Length == 0) continue;
                                дорога2 = Дороги[Cheats._random.Next(Дороги.Length)];
                                расстояние_по_дороге2 = Cheats._random.NextDouble() * дорога2.Длина;
                            }
                            if (Модели.Троллейбусы.Count == 0) continue;
                            Double3DPoint d3 = default(Double3DPoint);
                            d3.XZPoint = дорога2.НайтиКоординаты(расстояние_по_дороге2, 0.0);
                            d3.y = дорога2.НайтиВысоту(расстояние_по_дороге2);
                            DoublePoint dir = new DoublePoint(дорога2.НайтиНаправление(расстояние_по_дороге2), дорога2.НайтиНаправлениеY(расстояние_по_дороге2));
                            МодельТранспорта model = null;
                            string rTrol = Localization.current_.random_trol ?? "Случайный троллейбус";

                            // ★ НОВАЯ ЛОГИКА ВЫБОРА МОДЕЛИ:
                            if (всеНаряды[n].transport == "" || всеНаряды[n].transport == "Случайный" || всеНаряды[n].transport == rTrol)
                            {
                                model = Модели.Троллейбусы[Cheats._random.Next(0, Модели.Троллейбусы.Count)];
                            }
                            else
                            {
                                foreach (МодельТранспорта it in Модели.Троллейбусы)
                                    if (it.name == всеНаряды[n].transport) { model = it; break; }
                                if (model == null)
                                    model = Модели.Троллейбусы[Cheats._random.Next(0, Модели.Троллейбусы.Count)];
                            }

                            transport2 = new Троллейбус.ОбычныйТроллейбус(model, d3, dir, Управление.Автоматическое, всеНаряды[n].парк, всеНаряды[n].маршрут, всеНаряды[n]);
                            transport2.SetPosition(дорога2, расстояние_по_дороге2, 0.0, Double3DPoint.Zero, DoublePoint.Zero, this);
                            break;
                }
				default:
				{
                            if (дорога2 is Рельс)
                            {
                                if (Дороги.Length == 0) continue;
                                //дорога2 = Дороги[Cheats._random.Next(Дороги.Length)];
                                расстояние_по_дороге2 = Cheats._random.NextDouble() * дорога2.Длина;
                            }
                            if (всеНаряды[n].маршрут.typeOfTransport != 2) throw new Exception("Такого вида транспорта не существует!!!");
                            if (Модели.Автобусы.Count == 0) continue;
                            Double3DPoint d3 = default(Double3DPoint);
                            d3.XZPoint = дорога2.НайтиКоординаты(расстояние_по_дороге2, 0.0);
                            d3.y = дорога2.НайтиВысоту(расстояние_по_дороге2);
                            DoublePoint dir = new DoublePoint(дорога2.НайтиНаправление(расстояние_по_дороге2), дорога2.НайтиНаправлениеY(расстояние_по_дороге2));
                            МодельТранспорта model = null;
                            string rBus = Localization.current_.random_bus ?? "Случайный автобус";

                            // ★ НОВАЯ ЛОГИКА ВЫБОРА МОДЕЛИ:
                            if (всеНаряды[n].transport == "" || всеНаряды[n].transport == "Случайный" || всеНаряды[n].transport == rBus)
                            {
                                model = Модели.Автобусы[Cheats._random.Next(0, Модели.Автобусы.Count)];
                            }
                            else
                            {
                                foreach (МодельТранспорта it in Модели.Автобусы)
                                    if (it.name == всеНаряды[n].transport) { model = it; break; }
                                if (model == null)
                                    model = Модели.Автобусы[Cheats._random.Next(0, Модели.Автобусы.Count)];
                            }

                            transport2 = new Троллейбус.ОбычныйТроллейбус(model, d3, dir, Управление.Автоматическое, всеНаряды[n].парк, всеНаряды[n].маршрут, всеНаряды[n]);
                            transport2.SetPosition(дорога2, расстояние_по_дороге2, 0.0, Double3DPoint.Zero, DoublePoint.Zero, this);
                            break;
                        }
				}
				if (transport2 == null) continue;
                transport2.наряд = всеНаряды[n];
                transport2.рейс = рейс2;

                // ★ Разведение при спавне: ПС не должен появиться внутри другого.
                //   Делаем ДО настройки штанг/токоприёмника и ДО расчёта stopIndex.
                if (!from_park2 && дорога2 != null && !(отстой && РазместитьНаКонечной(transport2, дорога2)))
                {
                    double halfLen = Math.Max(transport2.length0, transport2.length1);
                    if (halfLen < 3.0) halfLen = 6.0;
                    double d2 = расстояние_по_дороге2;
                    if (!НайтиСвободнуюТочку(дорога2, ref d2, halfLen, типТранспорта == 1))
                    {
                        Logger.Log("Spawn", "нет места: наряд " + всеНаряды[n].номер
                            + " на '" + (дорога2.name ?? "?") + "' — пропуск");
                        continue;
                    }
                    if (Math.Abs(d2 - расстояние_по_дороге2) > 0.5)
                    {
                        Logger.Log("Spawn", "разведение: наряд " + всеНаряды[n].номер
                            + " " + расстояние_по_дороге2.ToString("0") + " → " + d2.ToString("0"));
                        расстояние_по_дороге2 = d2;
                        transport2.SetPosition(дорога2, d2, 0.0, Double3DPoint.Zero, DoublePoint.Zero, this);
                    }
                }

                transport2.ИнициализироватьПорядокОстановок(time);

                if (transport2 is Троллейбус)
				{
					Троллейбус.Штанга[] штанги = ((Троллейбус)transport2).штанги;
					foreach (Троллейбус.Штанга штанга2 in штанги)
					{
						штанга2.НайтиПровод(контактныеПровода);
                            штанга2.поднимается = true;
                            if (штанга2.Провод != null) { штанга2.поднимается = true; штанга2.Обновить(включенТэд: false); штанга2.угол = штанга2.уголNormal; }
					}
				}
				else
				{
					Трамвай.Токоприёмник_new токоприёмник2 = ((Трамвай)transport2).токоприёмник;
					((Трамвай)transport2).Обновить(this, new Игрок[0]);
					токоприёмник2.НайтиПровод(контактныеПровода2);
					if (токоприёмник2.Провод != null) { токоприёмник2.поднимается = true; токоприёмник2.высота = токоприёмник2.обычная_высота_max; }
				}
				транспорты.Add(transport2);
                    bool должно_быть_в_парке =
        назначенВПарк
                || (!отстой && рейс2 != null
            && ВремяГодное(рейс2.время_отправления)
            && time < рейс2.время_отправления
            && transport2.парк != null
            && transport2.парк.пути_стоянки.Length > 0);

                    if (должно_быть_в_парке)
                    {
                        for (int num3 = 0; num3 < парки.Length; num3++)
                            if (transport2.парк == парки[num3])
                                array[num3].Add(transport2);
                    }
                }

            const double depotGapAlong = 1.5;   // продольный зазор между ПС
            const double depotGapLateral = 0.6;   // поперечный зазор между колоннами
            const double depotEdgeGap = 2.0;   // отступ от торца пути

            for (int depotIdx = 0; depotIdx < парки.Length; depotIdx++)
            {
                if (парки[depotIdx].пути_стоянки == null) continue;
                if (парки[depotIdx].пути_стоянки.Length == 0) continue;
                if (array[depotIdx] == null || array[depotIdx].Count == 0) continue;

                // Сортировка: раньше выезжает — ближе к выезду (к торцу).
                List<Transport> sorted = new List<Transport>(array[depotIdx]);
                sorted.Sort((a, b) =>
                {
                    double ta = (a.рейс != null) ? a.рейс.время_отправления : double.MaxValue;
                    double tb = (b.рейс != null) ? b.рейс.время_отправления : double.MaxValue;
                    return ta.CompareTo(tb);
                });

                int idx = 0;
                for (int lane = 0; lane < парки[depotIdx].пути_стоянки.Length && idx < sorted.Count; lane++)
                {
                    Road way = парки[depotIdx].пути_стоянки[lane];
                    if (way == null) continue;

                    // Ширина дороги берётся максимальная — если у сплайна разные концы.
                    double roadWidth = Math.Max(way.ширина[0], way.ширина[1]);
                    if (roadWidth < 3.5) roadWidth = 3.5;

                    // Сколько ПС на этот путь (равномерно по путям парка).
                    int roadsLeft = парки[depotIdx].пути_стоянки.Length - lane;
                    int toPlace = (sorted.Count - idx + roadsLeft - 1) / roadsLeft;
                    if (idx + toPlace > sorted.Count) toPlace = sorted.Count - idx;

                    // ★ Максимальные габариты СРЕДИ ВСЕХ, кого ставим на этот путь.
                    //   length0/length1/width — уже полугабариты, поэтому:
                    //   полная длина   = length0 + length1
                    //   полная ширина  = 2 * width
                    double maxLen = 0;
                    double maxWidth = 0;
                    for (int q = idx; q < idx + toPlace; q++)
                    {
                        Transport v = sorted[q];
                        double L = v.length0 + v.length1;
                        double W = 2.0 * v.width;
                        if (L > maxLen) maxLen = L;
                        if (W > maxWidth) maxWidth = W;
                    }
                    if (maxLen < 5.0) maxLen = 5.0;
                    if (maxWidth < 2.0) maxWidth = 2.0;

                    // ★ Шаг вдоль пути — от ДЛИНЫ, а не от ширины.
                    double stepAlong = maxLen + depotGapAlong;
                    double stepLateral = maxWidth + depotGapLateral;

                    // ★ Трамвай не может встать «сбоку» на том же пути — shift у него
                    //   игнорируется. Поэтому для рельсов всегда lateralLanes = 1 и
                    //   вагоны ставятся один за другим, сжимая продольный шаг.
                    bool isTram = tDepot is Трамвай || way is Рельс;

                    int lateralLanes;
                    int rows;

                    if (isTram)
                    {
                        lateralLanes = 1;
                        rows = toPlace;
                    }
                    else
                    {
                        lateralLanes = 1;
                        if (roadWidth > stepLateral)
                            lateralLanes = 1 + (int)Math.Floor((roadWidth - stepLateral) / stepLateral);
                        if (lateralLanes < 1) lateralLanes = 1;
                        if (lateralLanes > 6) lateralLanes = 6;

                        rows = (toPlace + lateralLanes - 1) / lateralLanes;

                        double neededLen0 = rows * stepAlong + depotEdgeGap;
                        while (neededLen0 > way.Длина && lateralLanes < 6)
                        {
                            lateralLanes++;
                            rows = (toPlace + lateralLanes - 1) / lateralLanes;
                            neededLen0 = rows * stepAlong + depotEdgeGap;
                        }
                    }

                    // Если ряды всё равно не влезают в путь — сжимаем продольный шаг.
                    double neededLen = rows * stepAlong + depotEdgeGap;
                    if (neededLen > way.Длина)
                    {
                        stepAlong = Math.Max(0.3, (way.Длина - depotEdgeGap) / Math.Max(1, rows));
                    }

                    // Безопасные границы shift: реальная ширина минус габарит ПС минус запас.
                    double maxSafeShift = roadWidth * 0.5 - maxWidth * 0.5 - 0.5;
                    if (maxSafeShift < 0.0) maxSafeShift = 0.0;
                    double lateralStart = -(lateralLanes - 1) * stepLateral / 2.0;
                    if (lateralStart < -maxSafeShift) lateralStart = -maxSafeShift;
                    if (lateralStart > maxSafeShift) lateralStart = maxSafeShift;

                    // На сквозном парковом пути оставляем центральный проезд под КС.
                    bool throughLane = false;
                    if (!isTram && !way.кривая && maxSafeShift >= stepLateral * ((lateralLanes + 1) / 2))
                    {
                        foreach (Order order in всеНаряды)
                        {
                            if (order.парк != парки[depotIdx]) continue;
                            foreach (Trip trip in order.маршрут.trips)
                            {
                                int i = Array.IndexOf(trip.pathes, way);
                                if (i >= 0 && i + 1 < trip.pathes.Length) { throughLane = true; break; }
                            }
                            if (throughLane) break;
                        }
                    }

                    for (int n = 0; n < toPlace && idx < sorted.Count; n++, idx++)
                    {
                        Transport tDepot = sorted[idx];

                        int col = n % lateralLanes;
                        int row = n / lateralLanes;

                        double shift = lateralStart + col * stepLateral;
                        if (throughLane)
                            shift = (col - lateralLanes / 2 + (col >= lateralLanes / 2 ? 1 : 0)) * stepLateral;
                        if (shift < -maxSafeShift) shift = -maxSafeShift;
                        if (shift > maxSafeShift) shift = maxSafeShift;

                        // ★ distance — это координата ЦЕНТРА кузова. Первый ряд
                        //   ставим у торца пути (там, где выезд), каждый следующий
                        //   сдвигаем на stepAlong. length0 — вылет вперёд от центра,
                        //   поэтому чтобы «перед» не вылез за торец, вычитаем его.
                        double distance = way.Длина - depotEdgeGap
                                          - tDepot.length0
                                          - row * stepAlong;
                        if (distance < 1.0) distance = 1.0;
                        if (distance > way.Длина - 1.0) distance = way.Длина - 1.0;

                        // ★ Трамвай игнорирует shift в SetPosition — ставим 0, чтобы
                        //   не показывать ложное смещение для других систем.
                        if (tDepot is Трамвай) shift = 0.0;

                        tDepot.SetPosition(way, distance, shift,
                                           Double3DPoint.Zero, DoublePoint.Zero, this);

                        for (int pi = 0; pi < игра.игроки.Length; pi++)
                        {
                            if (игра.игроки[pi].управляемыйОбъект == tDepot
                                && !tDepot.SetCamera(0, игра.игроки[pi]))
                            {
                                игра.игроки[pi].cameraRotation =
                                    new DoublePoint(tDepot.direction, tDepot.НаправлениеY - 0.1);
                                игра.игроки[pi].cameraPosition = Double3DPoint.Multiply(
                                    new Double3DPoint(8.0, 2.5, 0.0),
                                    tDepot.Координаты3D,
                                    игра.игроки[pi].cameraRotation);
                            }
                        }

                        if (tDepot is Троллейбус trol)
                        {
                            foreach (Троллейбус.Штанга sh in trol.штанги)
                            {
                                if (trol.управление.автоматическое)
                                {
                                    sh.поднимается = false;
                                    sh.Провод = null;
                                    sh.угол = sh.уголMin;
                                    sh.направление = sh.базовоеНаправление;
                                    continue;
                                }
                                sh.НайтиПровод(контактныеПровода);
                                if (sh.Провод != null)
                                {
                                    sh.поднимается = true;
                                    sh.Обновить(false);
                                    sh.угол = sh.уголNormal;
                                }
                            }
                        }
                        else if (tDepot is Трамвай tram)
                        {
                            var tok = tram.токоприёмник;
                            tram.Обновить(this, new Игрок[0]);
                            if (tram.управление.автоматическое)
                            {
                                tok.поднимается = false;
                                tok.высота = tok.высота_min;
                                continue;
                            }
                            tok.НайтиПровод(контактныеПровода2);
                            if (tok.Провод != null)
                            {
                                tok.поднимается = true;
                                tok.высота = tok.обычная_высота_max;
                            }
                        }
                    }
                }

                array[depotIdx].Clear();
            }
            MyGUI.Splash();
			Application.DoEvents();
		}
        

        private void ОбработатьPendingSpawns()
        {
            if (pendingSpawns.Count == 0) return;

            for (int i = pendingSpawns.Count - 1; i >= 0; i--)
            {
                var ps = pendingSpawns[i];
                if (time < ps.time) continue;

                // Создаём транспорт в точке отправления наряда.
                Road дорога = ps.trip.дорога_отправления;
                if (дорога == null) { pendingSpawns.RemoveAt(i); continue; }

                double расстояние = Cheats._random.NextDouble() * (дорога.Длина * 0.4);

                Transport t = null;
                switch (ps.typeOfTransport)
                {
                    case 0:
                        if (Модели.Трамваи.Count > 0 && дорога is Рельс)
                        {
                            var model = Модели.Трамваи[Cheats._random.Next(0, Модели.Трамваи.Count)];
                            t = new Трамвай.ОбычныйТрамвай(model, (Рельс)дорога, расстояние, Управление.Автоматическое, ps.order.парк, ps.order.маршрут, ps.order);
                        }
                        break;
                    case 1:
                        if (Модели.Троллейбусы.Count > 0 && !(дорога is Рельс))
                        {
                            Double3DPoint d3 = default(Double3DPoint);
                            d3.XZPoint = дорога.НайтиКоординаты(расстояние, 0.0);
                            d3.y = дорога.НайтиВысоту(расстояние);
                            DoublePoint dir = new DoublePoint(дорога.НайтиНаправление(расстояние), дорога.НайтиНаправлениеY(расстояние));
                            var model = Модели.Троллейбусы[Cheats._random.Next(0, Модели.Троллейбусы.Count)];
                            t = new Троллейбус.ОбычныйТроллейбус(model, d3, dir, Управление.Автоматическое, ps.order.парк, ps.order.маршрут, ps.order);
                            t.SetPosition(дорога, расстояние, 0.0, Double3DPoint.Zero, DoublePoint.Zero, this);
                        }
                        break;
                    default:
                        if (Модели.Автобусы.Count > 0 && !(дорога is Рельс))
                        {
                            Double3DPoint d3 = default(Double3DPoint);
                            d3.XZPoint = дорога.НайтиКоординаты(расстояние, 0.0);
                            d3.y = дорога.НайтиВысоту(расстояние);
                            DoublePoint dir = new DoublePoint(дорога.НайтиНаправление(расстояние), дорога.НайтиНаправлениеY(расстояние));
                            var model = Модели.Автобусы[Cheats._random.Next(0, Модели.Автобусы.Count)];
                            t = new Троллейбус.ОбычныйТроллейбус(model, d3, dir, Управление.Автоматическое, ps.order.парк, ps.order.маршрут, ps.order);
                            t.SetPosition(дорога, расстояние, 0.0, Double3DPoint.Zero, DoublePoint.Zero, this);
                        }
                        break;
                }

                if (t != null)
                {
                    t.наряд = ps.order;
                    t.рейс = ps.trip;
                    t.ИнициализироватьПорядокОстановок(time);

                    if (t is Троллейбус)
                    {
                        foreach (var штанга in ((Троллейбус)t).штанги)
                        {
                            штанга.НайтиПровод(контактныеПровода);
                            if (штанга.Провод != null) { штанга.поднимается = true; штанга.Обновить(false); штанга.угол = штанга.уголNormal; }
                        }
                    }
                    else if (t is Трамвай)
                    {
                        var tok = ((Трамвай)t).токоприёмник;
                        ((Трамвай)t).Обновить(this, new Игрок[0]);
                        tok.НайтиПровод(контактныеПровода2);
                        if (tok.Провод != null) { tok.поднимается = true; tok.высота = tok.обычная_высота_max; }
                    }

                    транспорты.Add(t);
                }

                pendingSpawns.RemoveAt(i);
            }
        }

        // XmlElement["lineN"] каждый раз обходит соседние узлы с начала.
        private static XmlElement[] IndexWireLines(XmlElement parent)
        {
            var lines = new XmlElement[parent.ChildNodes.Count];
            foreach (XmlNode node in parent.ChildNodes)
            {
                int i;
                if (node is XmlElement e && e.Name.StartsWith("line", StringComparison.Ordinal)
                    && int.TryParse(e.Name.Substring(4), out i) && i >= 0 && i < lines.Length && lines[i] == null)
                    lines[i] = e;
            }
            return lines;
        }

        private System.Diagnostics.Stopwatch _loadSw = new System.Diagnostics.Stopwatch();
        private long _lastMarkMs = 0;
        private void Mark(string step)
        {
            long now = Environment.TickCount;
            Logger.Log("LoadCity.Timing",
                step + " — " + (now - _lastMarkMs) + " ms (total " + _loadSw.ElapsedMilliseconds + ")");
            if (!MainForm.in_editor && now - _lastMarkMs >= 50 && MyDirect3D.device != null)
            {
                MyGUI.Splash();
                Application.DoEvents();
            }
            _lastMarkMs = now;
        }
        public void ЗагрузитьГород(string filename, XmlDocument document = null)
		{
            _loadSw.Reset();
            _loadSw.Start();
            _lastMarkMs = Environment.TickCount;
            if (string.IsNullOrEmpty(filename)) return;

			Logger.Log("LoadCity", "Loading " + filename);
			XmlElement root = (document ?? Xml.TryOpenDocument(filename))?["City"];
            if (System.IO.File.Exists(filename) && CityPackage.OriginalCity(filename) == filename)
            {
                try { System.IO.File.Copy(filename, filename + ".loadbak", overwrite: true); }
                catch { }
            }
            listДороги.Clear();
			InvalidateRoadsCache();

			if (root == null) { Logger.Log("LoadCity", "root == null"); return; }

			// ============================ Rails ============================
			Logger.Log("LoadCity", "step: rails");
            Logger.Log("LoadCity", "rails=" + Рельсы.Length + " roads=" + Дороги.Length);
            try
			{
				XmlElement rails = root["Rails"];
				if (rails != null)
				{
                    foreach (XmlNode node in rails.ChildNodes)
                    {
                        if (node.NodeType != XmlNodeType.Element) continue; // ★ ЗАЩИТА
                        XmlElement e = (XmlElement)node;
                        if (e == null) continue;

                        var rail = new Рельс(
                            Xml.GetDouble(e["x0"]), Xml.GetDouble(e["y0"]),
                            Xml.GetDouble(e["x1"]), Xml.GetDouble(e["y1"]),
                            Xml.GetDouble(e["angle0"]), Xml.GetDouble(e["angle1"]));

                        listДороги.Add(rail);

                        if (e["height0"] != null && e["height1"] != null)
                        {
                            rail.высота[0] = Xml.GetDouble(e["height0"]);
                            rail.высота[1] = Xml.GetDouble(e["height1"]);
                        }
                        rail.расстояние_добавочных_проводов = Xml.GetDouble(e["d_strel"]);
                        rail.кривая = Xml.GetDouble(e["iskriv"]) != 0.0;

                        if (rail.кривая && rail.структура.радиус == 0.0)
                        {
                            rail.ОбновитьСтруктуру();
                        }
                        rail.name = Xml.GetString(e["name"], "Rails");
                    }
                }
                
            }
			catch (Exception ex) { Logger.Log("LoadCity", "Rails fail: " + ex); }
            Mark("rails done"); // дебаг

            // ============================ Roads ============================
            Logger.Log("LoadCity", "step: roads, count=" + listДороги.Count);
			try
			{
				XmlElement roads = root["Roads"];
				if (roads != null)
				{
                    foreach (XmlNode node in roads.ChildNodes)
                    {
                        if (node.NodeType != XmlNodeType.Element) continue; // ★ ЗАЩИТА
                        XmlElement e = (XmlElement)node;
                        if (e == null) continue;

                        var road = new Road(
                            Xml.GetDouble(e["x0"]), Xml.GetDouble(e["y0"]),
                            Xml.GetDouble(e["x1"]), Xml.GetDouble(e["y1"]),
                            Xml.GetDouble(e["angle0"]), Xml.GetDouble(e["angle1"]),
                            Xml.GetDouble(e["wide0"]), Xml.GetDouble(e["wide1"]));

                        listДороги.Add(road);

                        if (e["height0"] != null && e["height1"] != null)
                        {
                            road.высота[0] = Xml.GetDouble(e["height0"]);
                            road.высота[1] = Xml.GetDouble(e["height1"]);
                        }
                        road.кривая = Xml.GetDouble(e["iskriv"]) != 0.0;

                        if (road.кривая && road.структура.радиус == 0.0)
                        {
                            road.ОбновитьСтруктуру();
                        }
                        road.name = Xml.GetString(e["name"], "Road");
                    }
                }
                
            }

			catch (Exception ex) { Logger.Log("LoadCity", "Roads fail: " + ex); }
            foreach (var road in Дороги)
            {
                string n = (road.name ?? "").ToLowerInvariant();
                if (n.Contains("размет") || n.Contains("mark") ||
                    n.Contains("line") || n.Contains("зебр"))
                    road.приоритет = 100;
            }
            Mark("roads done");
            InvalidateRoadsCache();

			// ========================== Connections ========================
			Logger.Log("LoadCity", "step: connections, total=" + ВсеДороги.Length);
			try
			{
                Road[] все = ВсеДороги;

                MapGrid.Connect(все);

                int badRoads = 0;
                for (int k = 0; k < все.Length; k++)
                {
                    Road r = все[k];
                    if (r == null) continue;

                    bool bad = false;
                    if (double.IsNaN(r.концы[0].x) || double.IsInfinity(r.концы[0].x)) bad = true;
                    if (double.IsNaN(r.концы[0].y) || double.IsInfinity(r.концы[0].y)) bad = true;
                    if (double.IsNaN(r.концы[1].x) || double.IsInfinity(r.концы[1].x)) bad = true;
                    if (double.IsNaN(r.концы[1].y) || double.IsInfinity(r.концы[1].y)) bad = true;

                    if (!r.кривая)
                    {
                        double len = (r.концы[1] - r.концы[0]).Modulus;
                        if (double.IsNaN(len) || double.IsInfinity(len) || len <= 1e-6) bad = true;
                    }
                    else
                    {
                        if (double.IsNaN(r.Радиус) || double.IsInfinity(r.Радиус) || r.Радиус == 0.0) bad = true;
                        if (double.IsNaN(r.структура.центр0.x) || double.IsNaN(r.структура.центр0.y)) bad = true;
                        if (double.IsNaN(r.структура.центр1.x) || double.IsNaN(r.структура.центр1.y)) bad = true;
                        if (double.IsNaN(r.структура.длина0) || double.IsInfinity(r.структура.длина0)) bad = true;
                        if (double.IsNaN(r.структура.длина1) || double.IsInfinity(r.структура.длина1)) bad = true;
                    }

                    if (bad)
                    {
                        badRoads++;
                        if (badRoads <= 20)   // только первые 20, чтобы не заспамить лог
                            Logger.Log("LoadCity.BadRoad",
                                "idx=" + k +
                                " name=" + (r.name ?? "?") +
                                " isRail=" + (r is Рельс) +
                                " p0=(" + r.концы[0].x + "," + r.концы[0].y + ")" +
                                " p1=(" + r.концы[1].x + "," + r.концы[1].y + ")" +
                                " curve=" + r.кривая +
                                " r=" + r.Радиус);
                    }
                }
                Logger.Log("LoadCity.BadRoad", "total bad roads: " + badRoads);

                for (int k = 0; k < все.Length; k++) все[k].CreateBoundingSphere();
            }
			catch (Exception ex) { Logger.Log("LoadCity", "Connections fail: " + ex); }
            Mark("connections done");

            // ====================== Trolleybus wires =======================
            Logger.Log("LoadCity", "step: trolley wires");
			try
			{
				XmlElement wires = root["Trolleybus_lines"];
				if (wires != null)
				{
                    var lines = IndexWireLines(wires);
					контактныеПровода = new Контактный_провод[lines.Length];
					for (int l = 0; l < lines.Length; l++)
					{
						XmlElement e = lines[l];
						if (e == null) { контактныеПровода[l] = new Контактный_провод(0, 0, 1, 0, true); continue; }
						контактныеПровода[l] = new Контактный_провод(
							Xml.GetDouble(e["x0"]), Xml.GetDouble(e["y0"]),
							Xml.GetDouble(e["x1"]), Xml.GetDouble(e["y1"]),
							Xml.GetDouble(e["right"]) != 0.0);
						if (e["height0"] != null && e["height1"] != null)
						{
							контактныеПровода[l].высота[0] = Xml.GetDouble(e["height0"]);
							контактныеПровода[l].высота[1] = Xml.GetDouble(e["height1"]);
						}
						контактныеПровода[l].обесточенный = Xml.GetDouble(e["no_contact"]) != 0.0;
					}
                    // ★ Индекс по концам: каждая проволока ищет соседей только в своей
                    //   «точке», а не по всему массиву. Даёт ~10× ускорение на больших картах.
                    var wireByEnd = new Dictionary<string, List<Контактный_провод>>();
                    foreach (var w in контактныеПровода)
                    {
                        if (w == null) continue;
                        string k0 = ((int)Math.Round(w.начало.x * 100.0)) + "," +
                                    ((int)Math.Round(w.начало.y * 100.0));
                        string k1 = ((int)Math.Round(w.конец.x * 100.0)) + "," +
                                    ((int)Math.Round(w.конец.y * 100.0));
                        if (!wireByEnd.ContainsKey(k0)) wireByEnd[k0] = new List<Контактный_провод>();
                        if (!wireByEnd.ContainsKey(k1)) wireByEnd[k1] = new List<Контактный_провод>();
                        wireByEnd[k0].Add(w);
                        wireByEnd[k1].Add(w);
                    }

                    foreach (var w in контактныеПровода)
                    {
                        if (w == null) continue;
                        try
                        {
                            // Собираем только соседей по началу и концу.
                            var cand = new Dictionary<Контактный_провод, byte>();
                            string k0 = ((int)Math.Round(w.начало.x * 100.0)) + "," +
                                        ((int)Math.Round(w.начало.y * 100.0));
                            string k1 = ((int)Math.Round(w.конец.x * 100.0)) + "," +
                                        ((int)Math.Round(w.конец.y * 100.0));
                            List<Контактный_провод> l;
                            if (wireByEnd.TryGetValue(k0, out l))
                                foreach (var x in l) if (x != w) cand[x] = 0;
                            if (wireByEnd.TryGetValue(k1, out l))
                                foreach (var x in l) if (x != w) cand[x] = 0;

                            var arr = new Контактный_провод[cand.Count];
                            cand.Keys.CopyTo(arr, 0);
                            w.UpdateNextWires(arr);

                            w.ComputeMatrix();
                        }
                        catch (Exception ex) { Logger.Log("LoadCity", "Wire fail: " + ex.Message); }
                    }
                }
			}
			catch (Exception ex) { Logger.Log("LoadCity", "Trolley lines fail: " + ex); }
            Mark("trolley wires done");

            // ======================= Tramway wires =========================
            Logger.Log("LoadCity", "step: tram wires");
			try
			{
				XmlElement tramWires = root["Tramway_lines"];
				if (tramWires != null)
				{
                    var lines = IndexWireLines(tramWires);
					контактныеПровода2 = new Трамвайный_контактный_провод[lines.Length];
					for (int m = 0; m < lines.Length; m++)
					{
						XmlElement e = lines[m];
						if (e == null) { контактныеПровода2[m] = new Трамвайный_контактный_провод(0, 0, 1, 0); continue; }
						контактныеПровода2[m] = new Трамвайный_контактный_провод(
							Xml.GetDouble(e["x0"]), Xml.GetDouble(e["y0"]),
							Xml.GetDouble(e["x1"]), Xml.GetDouble(e["y1"]));
						if (e["height0"] != null && e["height1"] != null)
						{
							контактныеПровода2[m].высота[0] = Xml.GetDouble(e["height0"]);
							контактныеПровода2[m].высота[1] = Xml.GetDouble(e["height1"]);
						}
						контактныеПровода2[m].обесточенный = Xml.GetDouble(e["no_contact"]) != 0.0;
					}
                    // ★ Тот же приём, что для троллейбусных проводов: индекс по концам
                    //   убирает O(N²) на поиске соседей.
                    var tramByEnd = new Dictionary<string, List<Трамвайный_контактный_провод>>();
                    foreach (var w in контактныеПровода2)
                    {
                        if (w == null) continue;
                        string k0 = ((int)Math.Round(w.начало.x * 100.0)) + "," +
                                    ((int)Math.Round(w.начало.y * 100.0));
                        string k1 = ((int)Math.Round(w.конец.x * 100.0)) + "," +
                                    ((int)Math.Round(w.конец.y * 100.0));
                        if (!tramByEnd.ContainsKey(k0)) tramByEnd[k0] = new List<Трамвайный_контактный_провод>();
                        if (!tramByEnd.ContainsKey(k1)) tramByEnd[k1] = new List<Трамвайный_контактный_провод>();
                        tramByEnd[k0].Add(w);
                        tramByEnd[k1].Add(w);
                    }

                    foreach (var w in контактныеПровода2)
                    {
                        if (w == null) continue;
                        try
                        {
                            var cand = new Dictionary<Трамвайный_контактный_провод, byte>();
                            string k0 = ((int)Math.Round(w.начало.x * 100.0)) + "," +
                                        ((int)Math.Round(w.начало.y * 100.0));
                            string k1 = ((int)Math.Round(w.конец.x * 100.0)) + "," +
                                        ((int)Math.Round(w.конец.y * 100.0));
                            List<Трамвайный_контактный_провод> l;
                            if (tramByEnd.TryGetValue(k0, out l))
                                foreach (var x in l) if (x != w) cand[x] = 0;
                            if (tramByEnd.TryGetValue(k1, out l))
                                foreach (var x in l) if (x != w) cand[x] = 0;

                            var arr = new Контактный_провод[cand.Count];
                            int i = 0;
                            foreach (var x in cand.Keys) arr[i++] = x;
                            w.UpdateNextWires(arr);

                            w.ComputeMatrix();
                        }
                        catch (Exception ex) { Logger.Log("LoadCity", "TramWire fail: " + ex.Message); }
                    }
                }
			}
			catch (Exception ex) { Logger.Log("LoadCity", "Tram lines fail: " + ex); }
            Mark("tram wires done");

            // ============================ Parks ============================
            Logger.Log("LoadCity", "step: parks");
			try
			{
				XmlElement parks = root["Parks"];
                if (parks != null)
                {
                    // ★ Собираем только реальные теги
                    var parkNodes = new List<XmlElement>();
                    foreach (XmlNode n in parks.ChildNodes) if (n.NodeType == XmlNodeType.Element) parkNodes.Add((XmlElement)n);

                    парки = new Парк[parkNodes.Count];
                    for (int n = 0; n < parkNodes.Count; n++)
                    {
                        XmlElement e = parkNodes[n];
                        if (e == null) { парки[n] = new Парк(""); continue; }
                        парки[n] = new Парк(e["name"] != null ? e["name"].InnerText : "");
                        int inIdx = (int)Xml.GetDouble(e["in"]);
                        if (inIdx >= 0 && inIdx < ВсеДороги.Length) парки[n].въезд = ВсеДороги[inIdx];
                        int outIdx = (int)Xml.GetDouble(e["out"]);
                        if (outIdx >= 0 && outIdx < ВсеДороги.Length) парки[n].выезд = ВсеДороги[outIdx];

                        XmlElement pr = e["park_rails"];
                        if (pr == null) { парки[n].пути_стоянки = new Road[0]; continue; }

                        var railNodes = new List<XmlElement>();
                        foreach (XmlNode rn in pr.ChildNodes) if (rn.NodeType == XmlNodeType.Element) railNodes.Add((XmlElement)rn);

                        парки[n].пути_стоянки = new Road[railNodes.Count];
                        for (int num3 = 0; num3 < railNodes.Count; num3++)
                        {
                            int ri = (int)Xml.GetDouble(railNodes[num3]);
                            парки[n].пути_стоянки[num3] = (ri >= 0 && ri < ВсеДороги.Length) ? ВсеДороги[ri] : null;
                        }
                    }
                }
            }
			catch (Exception ex) { Logger.Log("LoadCity", "Parks fail: " + ex); }
            Mark("parks done");

            // ============================ Stops ============================
            Logger.Log("LoadCity", "step: stops");
			try
			{
				XmlElement stops = root["Stops"];
                if (stops != null)
                {
                    остановки = new List<Stop>();
                    foreach (XmlNode n in stops.ChildNodes)
                    {
                        if (n.NodeType != XmlNodeType.Element) continue; // ★ ЗАЩИТА
                        XmlElement e = (XmlElement)n;

                        string name = e["name"] != null ? e["name"].InnerText : "";
                        int ri = (int)Xml.GetDouble(e["rail"]);
                        if (ri < 0 || ri >= ВсеДороги.Length) { Logger.Log("LoadCity", "stop bad rail " + ri); continue; }

                        string modelName = Xml.GetString(e["model"], "Stop (4 routes)");
                        var stop = new Stop(modelName, new TypeOfTransport(0), ВсеДороги[ri], Xml.GetDouble(e["distance"]));
                        остановки.Add(stop);

                        XmlElement type = e["type"];
                        if (type != null)
                        {
                            if (type.InnerText == "0" || type.InnerText == "1" || type.InnerText == "2")
                                stop.typeOfTransport[(int)Xml.GetDouble(e["type"])] = true;
                            else
                            {
                                var kids = type.ChildNodes;
                                if (kids.Count >= 3)
                                {
                                    stop.typeOfTransport[0] = kids[0].InnerText == "True";
                                    stop.typeOfTransport[1] = kids[1].InnerText == "True";
                                    stop.typeOfTransport[2] = kids[2].InnerText == "True";
                                }
                            }
                        }
                        stop.название = name;

                        XmlElement sp = e["stop_path"];
                        if (sp != null)
                        {
                            var spNodes = new List<XmlElement>();
                            foreach (XmlNode sn in sp.ChildNodes) if (sn.NodeType == XmlNodeType.Element) spNodes.Add((XmlElement)sn);

                            stop.частьПути = new Road[spNodes.Count];
                            for (int k = 0; k < spNodes.Count; k++)
                            {
                                int sidx = (int)Xml.GetDouble(spNodes[k]);
                                stop.частьПути[k] = (sidx >= 0 && sidx < ВсеДороги.Length) ? ВсеДороги[sidx] : null;
                            }
                        }
                        else stop.частьПути = new Road[0];
                        try { stop.UpdatePosition(this); } catch (Exception ex) { Logger.Log("LoadCity", "stop pos fail: " + ex); }
                    }
                }
            }
			catch (Exception ex) { Logger.Log("LoadCity", "Stops fail: " + ex); }
            Mark("stops done");

            // ============================ Routes ===========================
            Logger.Log("LoadCity", "step: routes");
			try
			{
				XmlElement routes = root["Routes"];
                if (routes != null)
                {
                    var routeNodes = new List<XmlElement>();
                    foreach (XmlNode rn in routes.ChildNodes) if (rn.NodeType == XmlNodeType.Element) routeNodes.Add((XmlElement)rn);

                    маршруты = new Route[routeNodes.Count];
                    for (int r = 0; r < routeNodes.Count; r++)
                    {
                        XmlElement routeNode = routeNodes[r];
                        if (routeNode == null) continue;
                        маршруты[r] = new Route(0, routeNode["name"] != null ? routeNode["name"].InnerText : ("Route" + r));
                        if (routeNode["type"] != null) маршруты[r].typeOfTransport = (int)Xml.GetDouble(routeNode["type"]);

                        XmlElement routeRuns = routeNode["route_runs"];
                        if (routeRuns != null)
                        {
                            foreach (XmlNode runN in routeRuns.ChildNodes)
                            {
                                if (runN.NodeType != XmlNodeType.Element) continue;
                                XmlElement runNode = (XmlElement)runN;

                                Trip trip = new Trip
                                {
                                    route = маршруты[r],
                                    время_прибытия = РазобратьВремя(runNode["time"]?.InnerText)
                                };
                                if (!ВремяГодное(trip.время_прибытия)) continue;

                                XmlElement runRails = runNode["run_rails"];
                                if (runRails != null)
                                {
                                    var rrNodes = new List<XmlElement>();
                                    foreach (XmlNode rrn in runRails.ChildNodes) if (rrn.NodeType == XmlNodeType.Element) rrNodes.Add((XmlElement)rrn);

                                    trip.pathes = new Road[rrNodes.Count];
                                    for (int rr = 0; rr < rrNodes.Count; rr++)
                                    {
                                        int idx = (int)Xml.GetDouble(rrNodes[rr]);
                                        trip.pathes[rr] = (idx >= 0 && idx < ВсеДороги.Length) ? ВсеДороги[idx] : null;
                                    }
                                }
                                XmlElement tripStops = runNode["Stops"];
                                if (tripStops != null)
                                {
                                    trip.tripStopList = new List<TripStop>();
                                    foreach (XmlNode sn in tripStops.ChildNodes)
                                    {
                                        if (sn.NodeType != XmlNodeType.Element) continue;
                                        int sIdx;
                                        if (int.TryParse(sn.Name.Substring(4), out sIdx) && sIdx >= 0 && sIdx < остановки.Count)
                                        {
                                            Stop stop = остановки[sIdx];
                                            trip.tripStopList.Add(new TripStop(stop, sn.InnerText == "Да" || sn.InnerText == "1"));
                                        }
                                    }
                                }
                                else
                                {
                                    try { trip.InitTripStopList(); } catch { }
                                }
                                маршруты[r].trips.Add(trip);
                            }
                        }

                        XmlElement parkRuns = routeNode["park_runs"];
                        if (parkRuns != null)
                        {
                            foreach (XmlNode runN in parkRuns.ChildNodes)
                            {
                                if (runN.NodeType != XmlNodeType.Element) continue;
                                XmlElement runNode = (XmlElement)runN;

                                double времяПриб = РазобратьВремя(runNode["time"]?.InnerText);
                                if (!ВремяГодное(времяПриб)) continue;

                                Trip trip2 = new Trip
                                {
                                    route = маршруты[r],
                                    inPark = (Xml.GetDouble(runNode["to_park"]) != 0.0),
                                    inParkIndex = (int)Xml.GetDouble(runNode["to_park_index"]),
                                    время_прибытия = времяПриб
                                };

                                XmlElement runRails = runNode["run_rails"];
                                if (runRails != null)
                                {
                                    var rrNodes = new List<XmlElement>();
                                    foreach (XmlNode rrn in runRails.ChildNodes) if (rrn.NodeType == XmlNodeType.Element) rrNodes.Add((XmlElement)rrn);

                                    trip2.pathes = new Road[rrNodes.Count];
                                    for (int rr = 0; rr < rrNodes.Count; rr++)
                                    {
                                        int idx = (int)Xml.GetDouble(rrNodes[rr]);
                                        trip2.pathes[rr] = (idx >= 0 && idx < ВсеДороги.Length) ? ВсеДороги[idx] : null;
                                    }
                                }
                                маршруты[r].parkTrips.Add(trip2);
                            }
                        }

                        XmlElement narads = routeNode["Narads"];
                        if (narads != null)
                        {
                            var naradNodes = new List<XmlElement>();
                            foreach (XmlNode nn in narads.ChildNodes) if (nn.NodeType == XmlNodeType.Element) naradNodes.Add((XmlElement)nn);

                            маршруты[r].orders = new Order[naradNodes.Count];
                            for (int nn = 0; nn < naradNodes.Count; nn++)
                            {
                                XmlElement naradNode = naradNodes[nn];
                                int parkIdx = (int)Xml.GetDouble(naradNode["park"]);
                                Парк p = (parkIdx >= 0 && parkIdx < парки.Length) ? парки[parkIdx] : null;
                                маршруты[r].orders[nn] = new Order(p, маршруты[r],
                                    naradNode["name"] != null ? naradNode["name"].InnerText : "",
                                    Xml.GetString(naradNode["transport"]));

                                XmlElement naradRuns = naradNode["runs"];
                                if (naradRuns == null) continue;

                                var runNodes = new List<XmlElement>();
                                foreach (XmlNode rn2 in naradRuns.ChildNodes) if (rn2.NodeType == XmlNodeType.Element) runNodes.Add((XmlElement)rn2);

                                маршруты[r].orders[nn].рейсы = new Trip[runNodes.Count];
                                for (int rr = 0; rr < runNodes.Count; rr++)
                                {
                                    XmlElement runNode = runNodes[rr];
                                    int idx = (int)Xml.GetDouble(runNode["index"]);
                                    double t = РазобратьВремя(runNode["time"]?.InnerText);
                                    bool park = Xml.GetDouble(runNode["park"]) != 0.0;
                                    var src = park ? маршруты[r].parkTrips : маршруты[r].trips;
                                    if (idx >= 0 && idx < src.Count)
                                        маршруты[r].orders[nn].рейсы[rr] = src[idx].Clone(t);
                                }
                            }
                        }
                    }
                }
            }
			catch (Exception ex) { Logger.Log("LoadCity", "Routes fail: " + ex); }
            Mark("routes done");

            Logger.Log("LoadCity", "step: stop routes");
            // ─────────── Нормализация маршрутов ───────────
            // Пропущенные по «bad time» трипы/парковые рейсы оставляют null
            // в orders[].рейсы[] и trips[].pathes — из-за этого Stop.ОбновитьМаршруты
            // и ДобавитьТранспорт падают с NRE.
            try
            {
                foreach (Route route in маршруты)
                {
                    if (route == null) continue;

                    // 1) trips / parkTrips без pathes — в утиль.
                    if (route.trips != null)
                        route.trips.RemoveAll(t => t == null || t.pathes == null || t.pathes.Length == 0);
                    if (route.parkTrips != null)
                        route.parkTrips.RemoveAll(t => t == null || t.pathes == null || t.pathes.Length == 0);

                    // 2) Убираем null-наряды и null-рейсы внутри наряда.
                    if (route.orders != null)
                    {
                        List<Order> clean = new List<Order>();
                        foreach (Order o in route.orders)
                        {
                            if (o == null) continue;
                            if (o.рейсы == null) { o.рейсы = new Trip[0]; }
                            else
                            {
                                int w = 0;
                                for (int i = 0; i < o.рейсы.Length; i++)
                                    if (o.рейсы[i] != null) o.рейсы[w++] = o.рейсы[i];
                                if (w != o.рейсы.Length)
                                {
                                    Trip[] trimmed = new Trip[w];
                                    Array.Copy(o.рейсы, trimmed, w);
                                    o.рейсы = trimmed;
                                }
                            }
                            clean.Add(o);
                        }
                        route.orders = clean.ToArray();
                    }
                    else route.orders = new Order[0];
                }
            }
            catch (Exception ex) { Logger.Log("LoadCity", "route normalize fail: " + ex.Message); }
            // ─────────── конец нормализации ───────────
            // ★ Строим индекс: Road → список маршрутов, трипы которых её используют.
            //   Один проход по всем трипам всех маршрутов. Дешевле, чем 300 остановок
            //   × 100 маршрутов × 30 рейсов на каждой итерации.
            var routesByRoad = new Dictionary<Road, List<Route>>();
            try
            {
                for (int ri = 0; ri < маршруты.Length; ri++)
                {
                    Route route = маршруты[ri];
                    if (route == null) continue;

                    for (int t = 0; t < route.trips.Count; t++)
                    {
                        Trip trip = route.trips[t];
                        if (trip == null || trip.pathes == null) continue;

                        for (int p = 0; p < trip.pathes.Length; p++)
                        {
                            Road r = trip.pathes[p];
                            if (r == null) continue;

                            List<Route> lst;
                            if (!routesByRoad.TryGetValue(r, out lst))
                            {
                                lst = new List<Route>();
                                routesByRoad[r] = lst;
                            }

                            // Защита от дублей маршрута на одной дороге
                            if (lst.Count == 0 || lst[lst.Count - 1] != route)
                                lst.Add(route);
                        }
                    }
                }
                Logger.Log("LoadCity", "routesByRoad index: " + routesByRoad.Count + " roads");
            }
            catch (Exception ex) { Logger.Log("LoadCity", "routesByRoad index fail: " + ex.Message); }

            try
            {
                for (int si = 0; si < остановки.Count; si++)
                {
                    Stop s = остановки[si];
                    if (s == null) continue;
                    try { s.ОбновитьМаршруты(маршруты, routesByRoad); }
                    catch (Exception ex) { Logger.Log("LoadCity", "stop routes fail: " + ex); }
                }
            }
            catch (Exception ex) { Logger.Log("LoadCity", "stop routes block fail: " + ex); }
            Mark("stop routes done");

            // ============================ Signals ==========================
            // ============================ Signals ==========================
            Logger.Log("LoadCity", "step: signals");
            try
            {
                XmlElement signals = root["Signals"];
                if (signals != null)
                {
                    bool oldSignalsLogged = false; // ★ Флаг для лога

                    // В оригинале был лог прямо здесь, но мы сделаем его умнее

                    var sigNodes = new List<XmlElement>();
                    foreach (XmlNode sn in signals.ChildNodes) if (sn.NodeType == XmlNodeType.Element) sigNodes.Add((XmlElement)sn);

                    сигнальныеСистемы = new Сигнальная_система[sigNodes.Count];
                    for (int i = 0; i < sigNodes.Count; i++)
                    {
                        XmlElement e = sigNodes[i];
                        сигнальныеСистемы[i] = new Сигнальная_система((int)Xml.GetDouble(e["bound"]), (int)Xml.GetDouble(e["status"]));
                        XmlElement elements = e["elements"];
                        if (elements == null) continue;

                        foreach (XmlNode elN in elements.ChildNodes)
                        {
                            if (elN.NodeType != XmlNodeType.Element) continue; // Защита от комментариев
                            XmlElement el = (XmlElement)elN;

                            int ri = (int)Xml.GetDouble(el["rail"]);
                            if (ri < 0 || ri >= ВсеДороги.Length) continue;
                            Road road = ВсеДороги[ri];
                            double dist = Xml.GetDouble(el["distance"]);
                            string type = el["type"] != null ? el["type"].InnerText : "";

                            if (type == "Контакт")
                            {
                                var k = new Сигнальная_система.Контакт(сигнальныеСистемы[i], road, dist, Xml.GetDouble(el["minus"]) != 0.0);
                                сигнальныеСистемы[i].Добавить_элемент(k);
                            }
                            else if (type == "Сигнал")
                            {
                                // ★ ПРОВЕРКА НА СТАРУЮ КАРТУ
                                if (!oldSignalsLogged && (el["model"] == null || el["place"] == null || el["height"] == null))
                                {
                                    Logger.Log("LoadCity", "Old signals construction found!");
                                    oldSignalsLogged = true;
                                }

                                var v = new Visual_Signal(сигнальныеСистемы[i], Xml.GetString(el["model"], "Signal"));
                                сигнальныеСистемы[i].Добавить_сигнал(v);
                                v.road = road;
                                v.положение.расстояние = dist;

                                // Безопасное чтение с дефолтными значениями для старых карт
                                v.положение.отклонение = Xml.GetDouble(el["place"], -1.4 - road.НайтиШирину(dist) / 2.0);
                                v.положение.высота = Xml.GetDouble(el["height"], 0.0); // Если нет height, ставим 0

                                try { v.CreateBoundingSphere(); } catch { }
                            }
                        }
                    }
                }
            }
            catch (Exception ex) { Logger.Log("LoadCity", "Signals fail: " + ex); }

            // ======================== Svetofor systems =====================
            // ======================== Svetofor systems =====================
            Logger.Log("LoadCity", "step: svetofor systems");
            try
            {
                XmlElement sys = root["Svetofor_systems"];
                if (sys != null)
                {
                    bool oldSvetoforsLogged = false; // ★ Флаг для лога

                    var sysNodes = new List<XmlElement>();
                    foreach (XmlNode sn in sys.ChildNodes) if (sn.NodeType == XmlNodeType.Element) sysNodes.Add((XmlElement)sn);

                    светофорныеСистемы = new Светофорная_система[sysNodes.Count];
                    for (int i = 0; i < sysNodes.Count; i++)
                    {
                        XmlElement e = sysNodes[i];
                        светофорныеСистемы[i] = new Светофорная_система();
                        светофорныеСистемы[i].начало_работы = Xml.GetDouble(e["begin"]);
                        светофорныеСистемы[i].окончание_работы = Xml.GetDouble(e["end"]);
                        светофорныеСистемы[i].цикл = Xml.GetDouble(e["cycle"]);
                        светофорныеСистемы[i].время_переключения_на_зелёный = Xml.GetDouble(e["time_to_green"]);
                        светофорныеСистемы[i].время_зелёного = Xml.GetDouble(e["time_of_green"]);

                        XmlElement svetofors = e["svetofors"];
                        if (svetofors != null)
                        {
                            foreach (XmlNode sn in svetofors.ChildNodes)
                            {
                                if (sn.NodeType != XmlNodeType.Element) continue; // Защита от комментариев
                                XmlElement sNode = (XmlElement)sn;

                                // ★ ПРОВЕРКА НА СТАРУЮ КАРТУ (нет model и height, но есть arrow)
                                if (!oldSvetoforsLogged && (sNode["model"] == null || sNode["height"] == null))
                                {
                                    Logger.Log("LoadCity", "Old svetofors construction found!");
                                    oldSvetoforsLogged = true;
                                }

                                bool arrow = Xml.GetDouble(sNode["arrow"]) != 0.0;
                                var sv = new Светофор(Xml.GetString(sNode["model"], arrow ? "Tr. light (arrow)" : "Tr. light"));
                                светофорныеСистемы[i].светофоры.Add(sv);

                                int ri = (int)Xml.GetDouble(sNode["rail"]);
                                if (ri >= 0 && ri < ВсеДороги.Length) sv.положение.Дорога = ВсеДороги[ri];

                                sv.положение.расстояние = Xml.GetDouble(sNode["distance"]);
                                sv.положение.отклонение = Xml.GetDouble(sNode["place"]);
                                sv.положение.высота = Xml.GetDouble(sNode["height"], 0.0); // Безопасное чтение

                                sv.зелёная_стрелка = (int)Xml.GetDouble(sNode["arrow_green"]);
                                sv.жёлтая_стрелка = (int)Xml.GetDouble(sNode["arrow_yellow"]);
                                sv.красная_стрелка = (int)Xml.GetDouble(sNode["arrow_red"]);
                                try { sv.CreateBoundingSphere(); } catch { }
                            }
                        }
                        XmlElement svetSignals = e["svetofor_signals"];
                        if (svetSignals != null)
                        {
                            foreach (XmlNode sn in svetSignals.ChildNodes)
                            {
                                if (sn.NodeType != XmlNodeType.Element) continue;
                                XmlElement sNode = (XmlElement)sn;

                                int ri = (int)Xml.GetDouble(sNode["rail"]);
                                if (ri < 0 || ri >= ВсеДороги.Length) continue;
                                светофорныеСистемы[i].светофорные_сигналы.Add(new Светофорный_сигнал(ВсеДороги[ri], Xml.GetDouble(sNode["distance"])));
                            }
                        }
                    }
                }
            }
            catch (Exception ex) { Logger.Log("LoadCity", "Svetofor systems fail: " + ex); }

            // ============================ Objects ==========================
            Logger.Log("LoadCity", "step: objects");
			try
			{
				XmlElement objs = root["Objects"];
                if (objs != null)
                {
                    foreach (XmlNode n in objs.ChildNodes)
                    {
                        if (n.NodeType != XmlNodeType.Element) continue; // ★ ЗАЩИТА
                        XmlElement e = (XmlElement)n;
                        try
                        {
                            объекты.Add(new Объект(
                                e["filename"].InnerText,
                                Xml.GetDouble(e["x0"]),
                                Xml.GetDouble(e["y0"]),
                                Xml.GetDouble(e["angle0"]),
                                Xml.GetDouble(e["height0"])));
                        }
                        catch (Exception ex) { Logger.Log("LoadCity", "Object: " + ex.Message); }
                    }
                }
            }
			catch (Exception ex) { Logger.Log("LoadCity", "Objects fail: " + ex); }
            Mark("Object all types done");

            Logger.Log("LoadCity", "Success!");
			this.filename = filename;
			InvalidateRoadsCache();
		}

		public void LoadCitySimple1(string filename)
		{
            if (string.IsNullOrEmpty(filename)) return;
            Logger.Log("LoadCitySimple", "Loading " + filename);

            // ★ Проверяем кэш: тот же файл и не менялся?
            try
            {
                var fi = new System.IO.FileInfo(filename);
                if (_simpleCache != null
                    && _simpleCache.Path == filename
                    && _simpleCache.Mtime == fi.LastWriteTime
                    && _simpleCache.Size == fi.Length)
                {
                    // Копируем поля из кэша — без повторного парсинга XML.
                    listДороги.Clear();
                    foreach (Road r in _simpleCache.listДороги) listДороги.Add(r);

                    парки = _simpleCache.парки;
                    остановки = _simpleCache.остановки;
                    маршруты = _simpleCache.маршруты;

                    this.filename = filename;
                    InvalidateRoadsCache();

                    Logger.Log("LoadCitySimple",
                        "From cache (" + (fi.Length / 1024) + " KB, " +
                        _simpleCache.RailsCount + " rails, " +
                        _simpleCache.RoadsCount + " roads)");
                    return;
                }
            }
            catch (Exception ex)
            {
                Logger.Log("LoadCitySimple", "cache check fail: " + ex.Message);
            }

            if (filename == string.Empty) return;
			Logger.Log("LoadCitySimple", "Loading " + filename);
			XmlElement xmlElement = Xml.TryOpenDocument(filename)["City"];
			listДороги.Clear();
			InvalidateRoadsCache();
			if (xmlElement == null) return;

			XmlElement railsEl = xmlElement["Rails"];
			if (railsEl != null)
				for (int i = 0; i < railsEl.ChildNodes.Count; i++)
					listДороги.Add(new Рельс(0.0, 0.0, 0.0, 0.0, 0.0, 0.0));

			XmlElement roadsEl = xmlElement["Roads"];
			if (roadsEl != null)
				for (int j = 0; j < roadsEl.ChildNodes.Count; j++)
					listДороги.Add(new Road(0.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0));

			InvalidateRoadsCache();

			XmlElement parksEl = xmlElement["Parks"];
			if (parksEl != null)
			{
				парки = new Парк[parksEl.ChildNodes.Count];
				for (int k = 0; k < parksEl.ChildNodes.Count; k++)
				{
					XmlElement e = parksEl["park" + k];
					парки[k] = new Парк(e["name"] != null ? e["name"].InnerText : "");
					int outIdx = (int)Xml.GetDouble(e["out"]);
					if (outIdx >= 0 && outIdx < ВсеДороги.Length) парки[k].выезд = ВсеДороги[outIdx];
				}
			}

            // ============================ Stops ============================
            XmlElement stopsEl = xmlElement["Stops"];
            if (stopsEl != null)
            {
                остановки = new List<Stop>();
                for (int i = 0; i < stopsEl.ChildNodes.Count; i++)
                {
                    XmlElement e = stopsEl["stop" + i];
                    if (e == null) continue;

                    string name = e["name"] != null ? e["name"].InnerText : "";
                    int ri = (int)Xml.GetDouble(e["rail"]);
                    if (ri < 0 || ri >= ВсеДороги.Length)
                    {
                        // Индекс не сходится (может быть из-за несовпадения
                        // порядка Рельсы/Дороги) — всё равно добавим заглушку,
                        // чтобы индекс в списке совпал с индексом в массиве.
                        var stub = new Stop("Stop (4 routes)", new TypeOfTransport(0),
                                            null, 0.0);
                        stub.название = name;
                        остановки.Add(stub);
                        continue;
                    }

                    string modelName = Xml.GetString(e["model"], "Stop (4 routes)");
                    var stop = new Stop(modelName, new TypeOfTransport(0),
                                        ВсеДороги[ri], Xml.GetDouble(e["distance"]));
                    остановки.Add(stop);

                    XmlElement typeEl = e["type"];
                    if (typeEl != null)
                    {
                        if (typeEl.InnerText == "0" || typeEl.InnerText == "1" || typeEl.InnerText == "2")
                            stop.typeOfTransport[(int)Xml.GetDouble(e["type"])] = true;
                        else
                        {
                            var kids = typeEl.ChildNodes;
                            if (kids.Count >= 3)
                            {
                                stop.typeOfTransport[0] = kids[0].InnerText == "True";
                                stop.typeOfTransport[1] = kids[1].InnerText == "True";
                                stop.typeOfTransport[2] = kids[2].InnerText == "True";
                            }
                        }
                    }
                    stop.название = name;

                    // ★ UpdatePosition в preview-режиме не вызываем: дороги
                    //   тут с нулевыми координатами, а позиция остановки для
                    //   списка выбора не нужна.
                }
            }
            else
            {
                остановки = new List<Stop>();
            }

            XmlElement routesEl = xmlElement["Routes"];
			if (routesEl != null)
			{
				маршруты = new Route[routesEl.ChildNodes.Count];
				for (int l = 0; l < routesEl.ChildNodes.Count; l++)
				{
					XmlElement routeNode = routesEl["route" + l];
					if (routeNode == null) continue;
					маршруты[l] = new Route(0, routeNode["name"] != null ? routeNode["name"].InnerText : ("R" + l));
					if (routeNode["type"] != null) маршруты[l].typeOfTransport = (int)Xml.GetDouble(routeNode["type"]);
					XmlElement routeRuns = routeNode["route_runs"];
					if (routeRuns != null)
					{
						for (int m = 0; m < routeRuns.ChildNodes.Count; m++)
						{
							XmlElement r = routeRuns["run" + m];
							if (r == null) continue;
							Trip trip = new Trip { route = маршруты[l], время_прибытия = Xml.GetDouble(r["time"]) };
							XmlElement rr2 = r["run_rails"];
							if (rr2 != null)
							{
								trip.pathes = new Road[Math.Min(rr2.ChildNodes.Count, 1)];
								for (int n = 0; n < trip.pathes.Length; n++)
								{
									int idx = (int)Xml.GetDouble(rr2["run_rail" + n]);
									trip.pathes[n] = (idx >= 0 && idx < ВсеДороги.Length) ? ВсеДороги[idx] : null;
								}
							}
							маршруты[l].trips.Add(trip);
						}
					}
					XmlElement parkRuns = routeNode["park_runs"];
					if (parkRuns != null)
					{
						for (int m = 0; m < parkRuns.ChildNodes.Count; m++)
						{
							XmlElement r = parkRuns["run" + m];
							if (r == null) continue;
							Trip trip2 = new Trip
							{
								route = маршруты[l],
								inPark = Xml.GetDouble(r["to_park"]) != 0.0,
								inParkIndex = (int)Xml.GetDouble(r["to_park_index"]),
								время_прибытия = Xml.GetDouble(r["time"])
							};
							XmlElement rr2 = r["run_rails"];
							if (rr2 != null)
							{
								trip2.pathes = new Road[Math.Min(rr2.ChildNodes.Count, 1)];
								for (int n = 0; n < trip2.pathes.Length; n++)
								{
									int idx = (int)Xml.GetDouble(rr2["run_rail" + n]);
									trip2.pathes[n] = (idx >= 0 && idx < ВсеДороги.Length) ? ВсеДороги[idx] : null;
								}
							}
							маршруты[l].parkTrips.Add(trip2);
						}
					}
					XmlElement narads = routeNode["Narads"];
					if (narads != null)
					{
						маршруты[l].orders = new Order[narads.ChildNodes.Count];
						for (int nn = 0; nn < narads.ChildNodes.Count; nn++)
						{
							XmlElement nNode = narads["narad" + nn];
							if (nNode == null) continue;
							int parkIdx = (int)Xml.GetDouble(nNode["park"]);
							Парк p = (parkIdx >= 0 && parkIdx < парки.Length) ? парки[parkIdx] : null;
							маршруты[l].orders[nn] = new Order(p, маршруты[l],
								nNode["name"] != null ? nNode["name"].InnerText : "",
								Xml.GetString(nNode["transport"]))
							{
								поРабочим = Xml.GetDouble(nNode["po_rabochim"]) != 0.0,
								поВыходным = Xml.GetDouble(nNode["po_vihodnim"]) != 0.0
							};
							XmlElement naradRuns = nNode["runs"];
							if (naradRuns == null) continue;
							маршруты[l].orders[nn].рейсы = new Trip[naradRuns.ChildNodes.Count];
							for (int rr = 0; rr < naradRuns.ChildNodes.Count; rr++)
							{
								XmlElement rNode = naradRuns["run" + rr];
								if (rNode == null) continue;
								int idx = (int)Xml.GetDouble(rNode["index"]);
								double t = Xml.GetDouble(rNode["time"]);
								bool park = Xml.GetDouble(rNode["park"]) != 0.0;
								var src = park ? маршруты[l].parkTrips : маршруты[l].trips;
								if (idx >= 0 && idx < src.Count)
									маршруты[l].orders[nn].рейсы[rr] = src[idx].Clone(t);
							}
						}
					}
				}
			}
			Logger.Log("LoadCitySimple", "Success!");
			this.filename = filename;
			InvalidateRoadsCache();

            // ★ Сохраняем в кэш для следующих вызовов.
            try
            {
                var fi = new System.IO.FileInfo(filename);
                var c = new SimpleCityCache();
                c.Path = filename;
                c.Mtime = fi.LastWriteTime;
                c.Size = fi.Length;

                c.listДороги = new MyList(typeof(Road), typeof(Рельс));
                foreach (Road r in listДороги) c.listДороги.Add(r);

                c.парки = парки;
                c.остановки = остановки;
                c.маршруты = маршруты;
                c.RailsCount = Рельсы.Length;
                c.RoadsCount = Дороги.Length;

                _simpleCache = c;
            }
            catch { }
        }

        public void LoadCitySimple(string filename)
        {
            if (string.IsNullOrEmpty(filename)) return;
            Logger.Log("LoadCitySimple", "Loading (streaming) " + filename);

            // ---- Кэш ----
            try
            {
                var fi = new System.IO.FileInfo(filename);
                if (_simpleCache != null
                    && _simpleCache.Path == filename
                    && _simpleCache.Mtime == fi.LastWriteTime
                    && _simpleCache.Size == fi.Length)
                {
                    listДороги.Clear();
                    foreach (Road r in _simpleCache.listДороги) listДороги.Add(r);
                    парки = _simpleCache.парки;
                    остановки = _simpleCache.остановки;
                    маршруты = _simpleCache.маршруты;
                    SimpleTrolleyWiresCount = _simpleCache.TrolleyWiresCount;
                    this.filename = filename;
                    InvalidateRoadsCache();
                    Logger.Log("LoadCitySimple", "From cache (" + (fi.Length / 1024) + " KB)");
                    return;
                }
            }
            catch { }

            listДороги.Clear();
            InvalidateRoadsCache();

            int railsCount = 0, roadsCount = 0, trolleyWiresCount = 0;
            System.Xml.XmlDocument parksDoc = null, stopsDoc = null, routesDoc = null;

            // ---- Потоковый разбор ----
            var settings = new System.Xml.XmlReaderSettings();
            settings.IgnoreComments = true;
            settings.IgnoreWhitespace = true;
            settings.ProhibitDtd = false;

            using (var outer = System.Xml.XmlReader.Create(filename, settings))
            {
                outer.Read();
                while (!outer.EOF)
                {
                    if (outer.NodeType != System.Xml.XmlNodeType.Element) { outer.Read(); continue; }

                    switch (outer.Name)
                    {
                        case "Rails": railsCount = CountDirectChildren(outer); break;
                        case "Roads": roadsCount = CountDirectChildren(outer); break;
                        case "Trolleybus_lines": trolleyWiresCount = CountDirectChildren(outer); break;
                        case "Parks": parksDoc = LoadSubtree(outer); break;
                        case "Stops": stopsDoc = LoadSubtree(outer); break;
                        case "Routes": routesDoc = LoadSubtree(outer); break;
                        case "City": break;   // спускаемся внутрь
                        default:
                            outer.Skip();
                            continue;
                    }
                    outer.Read();
                }
            }

            // ---- Заглушки ----
            for (int i = 0; i < railsCount; i++)
                listДороги.Add(new Рельс(0.0, 0.0, 0.0, 0.0, 0.0, 0.0));
            for (int i = 0; i < roadsCount; i++)
                listДороги.Add(new Road(0.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0));
            InvalidateRoadsCache();

            // ---- Разбор мелких секций в порядке зависимостей ----
            var parksList = new List<Парк>();
            var stopsList = new List<Stop>();
            var routesList = new List<Route>();

            if (parksDoc != null) ParseParksSimple(parksDoc.DocumentElement, parksList, railsCount + roadsCount);
            парки = parksList.ToArray();

            if (routesDoc != null) ParseRoutesSimple(routesDoc.DocumentElement, routesList);
            маршруты = routesList.ToArray();

            if (stopsDoc != null) ParseStopsSimple(stopsDoc.DocumentElement, stopsList, railsCount + roadsCount);
            остановки = stopsList;

            SimpleTrolleyWiresCount = trolleyWiresCount;
            this.filename = filename;
            InvalidateRoadsCache();

            Logger.Log("LoadCitySimple", "Success! rails=" + railsCount + " roads=" + roadsCount);

            // ---- Кэш ----
            try
            {
                var fi = new System.IO.FileInfo(filename);
                var c = new SimpleCityCache();
                c.Path = filename; c.Mtime = fi.LastWriteTime; c.Size = fi.Length;
                c.listДороги = new MyList(typeof(Road), typeof(Рельс));
                foreach (Road r in listДороги) c.listДороги.Add(r);
                c.парки = парки; c.остановки = остановки; c.маршруты = маршруты;
                c.RailsCount = railsCount; c.RoadsCount = roadsCount;
                c.TrolleyWiresCount = trolleyWiresCount;
                _simpleCache = c;
            }
            catch { }
        }

        public Положение Найти_ближайшее_положение(DoublePoint pos) => Найти_ближайшее_положение(pos, ВсеДороги);

        public Положение Найти_ближайшее_положение(DoublePoint pos, Road[] нужные_дороги)
        {
            if (double.IsNaN(pos.x) || double.IsNaN(pos.y) || double.IsInfinity(pos.x) || double.IsInfinity(pos.y))
                return default(Положение);

            // Если сетка пуста (например, только загрузили карту) - строим её
            if (_roadGrid.Count == 0 && ВсеДороги.Length > 0)
                BuildRoadGrid();




            // ★ Берем только те дороги, которые находятся в ячейке курсора и соседних
            long centerKey = GetGridKey(pos.x, pos.y);
            long cx = centerKey >> 32;
            long cy = (int)(centerKey & 0xFFFFFFFF);

            List<Road> nearbyRoads = new List<Road>();
            for (long dx = -1; dx <= 1; dx++)
            {
                for (long dy = -1; dy <= 1; dy++)
                {
                    long k = (cx + dx << 32) | (uint)(cy + dy);
                    if (_roadGrid.TryGetValue(k, out List<Road> cellRoads))
                    {
                        foreach (var cr in cellRoads)
                        {
                            if (!nearbyRoads.Contains(cr)) nearbyRoads.Add(cr);
                        }
                    }
                }
            }

            // Если сетка не нашла (край карты), ищем по переданному массиву
            IEnumerable<Road> roadsToSearch;
            if (nearbyRoads.Count > 0)
                roadsToSearch = nearbyRoads;
            else
                roadsToSearch = нужные_дороги;

            return NearestSpline(pos, roadsToSearch, nearbyRoads.Count == 0 ? null : нужные_дороги);
        }

        internal static Положение NearestSpline(DoublePoint pos, IEnumerable<Road> roadsToSearch,
            Road[] filter = null, double editorTolerance = -1)
        {
            var list = new List<Положение>();
            var list2 = new List<double>();
            DoublePoint point = default(DoublePoint);
            DoublePoint point2 = default(DoublePoint);
            foreach (Road road in roadsToSearch)
            {
                if (road == null || (filter != null && Array.IndexOf(filter, road) < 0)) continue;

                if (road.кривая)
                {
                    if (!road.УглыДугиКорректны) continue;
                    pos.CopyTo(ref point); point.Subtract(ref road.структура.центр0);
                    road.концы[0].CopyTo(ref point2); point2.Subtract(ref road.структура.центр0);
                    double num = ((double)Math.Sign(road.структура.угол0) * (point.Angle - point2.Angle) + Math.PI * 4.0) % (Math.PI * 2.0);
                    if (num < Math.Abs(road.структура.угол0)) { list.Add(new Положение(road, road.структура.длина0 * num / Math.Abs(road.структура.угол0), (double)(-Math.Sign(road.структура.угол0)) * (point.Modulus - road.АбсолютныйРадиус))); list2.Add(Math.Abs(point.Modulus - road.АбсолютныйРадиус)); }
                    pos.CopyTo(ref point); point.Subtract(ref road.структура.центр1);
                    road.структура.серединка.CopyTo(ref point2); point2.Subtract(ref road.структура.центр1);
                    num = ((double)Math.Sign(road.структура.угол1) * (point.Angle - point2.Angle) + Math.PI * 4.0) % (Math.PI * 2.0);
                    if (num < Math.Abs(road.структура.угол1)) { list.Add(new Положение(road, road.структура.длина0 + road.структура.длина1 * num / Math.Abs(road.структура.угол1), (double)(-Math.Sign(road.структура.угол1)) * (point.Modulus - road.АбсолютныйРадиус))); list2.Add(Math.Abs(point.Modulus - road.АбсолютныйРадиус)); }
                }
                else
                {
                    pos.CopyTo(ref point); point.Subtract(ref road.концы[0]); point.Angle -= road.направления[0];
                    road.концы[1].CopyTo(ref point2); point2.Subtract(ref road.концы[0]); point2.Angle -= road.направления[0];
                    if (point2.x > 0 && point.x >= 0 && (point.x < point2.x ||
                        (editorTolerance >= 0 && point.x <= point2.x + 1e-6)))
                    {
                        point.y -= point2.y * point.x / point2.x;
                        point.x *= road.Длина / point2.x;
                        list.Add(new Положение(road, point.x, point.y));
                        list2.Add(Math.Abs(point.y));
                    }
                }
            }

            double best = double.PositiveInfinity;
            Положение result = default(Положение);
            for (int j = 0; j < list.Count; j++)
            {
                double offset = list2[j];
                if (offset >= best) continue;
                if (editorTolerance >= 0)
                {
                    var candidate = list[j];
                    double halfWidth = Math.Abs(candidate.Дорога.НайтиШирину(candidate.расстояние)) * 0.5;
                    if (!(offset <= Math.Max(editorTolerance, halfWidth) + 1e-6)) continue;
                }
                else if (offset >= 4) continue;
                best = offset;
                result = list[j];
            }
            return result;
        }

        public Положение[] Найти_все_положения(params Double3DPoint[] pos)
        {
            if (pos.Length == 0) return new Положение[0];
            for (int i = 0; i < pos.Length; i++)
                if (double.IsNaN(pos[i].x) || double.IsNaN(pos[i].y) || double.IsNaN(pos[i].z) ||
                    double.IsInfinity(pos[i].x) || double.IsInfinity(pos[i].y) || double.IsInfinity(pos[i].z))
                    return new Положение[0];

            Double3DPoint point = default(Double3DPoint);
            DoublePoint point2 = default(DoublePoint);

            // ★ 1. Очищаем кэш вместо создания нового списка
            _tempPosList.Clear();

            double num = 0.0;
            // Обе проверки ниже измеряют расстояния от первой точки.
            for (int j = 1; j < pos.Length; j++)
            {
                pos[0].CopyTo(ref point);
                point.Subtract(ref pos[j]);
                num = Math.Max(num, point.Modulus);
            }

            // ★ 2. Используем пространственную сетку, чтобы не перебирать ВСЕ дороги
            if (_roadGrid.Count == 0 && ВсеДороги.Length > 0)
                BuildRoadGrid();

            long centerKey = GetGridKey(pos[0].x, pos[0].z);
            long cx = centerKey >> 32;
            long cy = (int)(centerKey & 0xFFFFFFFF);

            if (!_nearbyCells.TryGetValue(centerKey, out List<Road> nearbyRoads))
            {
                nearbyRoads = new List<Road>();
                for (long dx = -1; dx <= 1; dx++)
                    for (long dy = -1; dy <= 1; dy++)
                    {
                        long k = ((cx + dx) << 32) | (uint)(cy + dy);
                        if (_roadGrid.TryGetValue(k, out List<Road> cellRoads))
                            foreach (var cr in cellRoads)
                                if (!nearbyRoads.Contains(cr)) nearbyRoads.Add(cr);
                    }
                if (nearbyRoads.Count != 0) _nearbyCells[centerKey] = nearbyRoads;
            }

            IEnumerable<Road> roadsToSearch;
            if (nearbyRoads.Count > 0)
                roadsToSearch = nearbyRoads;
            else
                roadsToSearch = ВсеДороги;

            foreach (Road road in roadsToSearch)
            {
                if (road == null) continue;

                double num2 = road.Длина + Math.Max(road.ширина[0], road.ширина[1]);
                pos[0].XZPoint.CopyTo(ref point2); point2.Subtract(ref road.концы[0]);
                if (!(point2.Modulus <= num2 + num)) continue;
                pos[0].XZPoint.CopyTo(ref point2); point2.Subtract(ref road.концы[1]);
                if (!(point2.Modulus <= num2 + num)) continue;
                for (int l = 0; l < pos.Length; l++)
                {
                    Положение item = Найти_положение(pos[l], road);
                    if (item.Дорога != null) _tempPosList.Add(item); // ★ 3. Пишем в кэш
                }
            }

            // Возвращаем массив. ToArray() создает массив, но это единственное место.
            return _tempPosList.ToArray();
        }

        public int Найти_индекс(Road дорога) => listДороги.IndexOf(дорога);

		public int Найти_индекс(Парк парк)
		{
			for (int i = 0; i < парки.Length; i++) if (парк == парки[i]) return i;
			return -1;
		}

		public int Найти_индекс(Trip рейс, Route маршрут, ref bool парковый)
		{
			for (int i = 0; i < маршрут.trips.Count; i++) if (рейс.pathes == маршрут.trips[i].pathes) { парковый = false; return i; }
			for (int j = 0; j < маршрут.parkTrips.Count; j++) if (рейс.pathes == маршрут.parkTrips[j].pathes) { парковый = true; return j; }
			return -1;
		}

		public int Найти_индекс_для_сохранения(Road дорога)
		{
			List<Road> list = new List<Road>(Рельсы);
			list.AddRange(Дороги);
			return list.IndexOf(дорога);
		}

		public Положение Найти_положение(Double3DPoint pos, Road дорога)
		{
			if (дорога == null || (дорога.кривая && !дорога.УглыДугиКорректны)) return default(Положение);
			if (double.IsNaN(pos.x) || double.IsNaN(pos.y) || double.IsNaN(pos.z) ||
			    double.IsInfinity(pos.x) || double.IsInfinity(pos.y) || double.IsInfinity(pos.z))
				return default(Положение);

			DoublePoint point = default(DoublePoint);
			DoublePoint point2 = default(DoublePoint);
			DoublePoint left = pos.XZPoint;
			double num = дорога.Длина + Math.Max(дорога.ширина[0], дорога.ширина[1]) / 2.0;
			if (DoublePoint.Distance(ref left, ref дорога.концы[0]) <= num && DoublePoint.Distance(ref left, ref дорога.концы[1]) <= num)
			{
				if (дорога.кривая)
				{
					left.CopyTo(ref point); point.Subtract(ref дорога.структура.центр0);
					дорога.концы[0].CopyTo(ref point2); point2.Subtract(ref дорога.структура.центр0);
					double num2 = ((double)Math.Sign(дорога.структура.угол0) * (point.Angle - point2.Angle) + Math.PI * 4.0) % (Math.PI * 2.0);
					if (num2 < Math.Abs(дорога.структура.угол0))
					{
						double расстояние = дорога.структура.длина0 * num2 / Math.Abs(дорога.структура.угол0);
						double num3 = pos.y - дорога.НайтиВысоту(расстояние);
						if (Math.Abs(point.Modulus - дорога.АбсолютныйРадиус) < дорога.НайтиШирину(расстояние) / 2.0 && num3 >= -1.0 && num3 < 5.0)
							return new Положение(дорога, расстояние, (double)(-Math.Sign(дорога.структура.угол0)) * (point.Modulus - дорога.АбсолютныйРадиус), num3);
					}
					left.CopyTo(ref point); point.Subtract(ref дорога.структура.центр1);
					дорога.структура.серединка.CopyTo(ref point2); point2.Subtract(ref дорога.структура.центр1);
					num2 = ((double)Math.Sign(дорога.структура.угол1) * (point.Angle - point2.Angle) + Math.PI * 4.0) % (Math.PI * 2.0);
					if (num2 < Math.Abs(дорога.структура.угол1))
					{
						double расстояние2 = дорога.структура.длина0 + дорога.структура.длина1 * num2 / Math.Abs(дорога.структура.угол1);
						double num4 = pos.y - дорога.НайтиВысоту(расстояние2);
						if (Math.Abs(point.Modulus - дорога.АбсолютныйРадиус) < дорога.НайтиШирину(расстояние2) / 2.0 && num4 >= -1.0 && num4 < 5.0)
							return new Положение(дорога, расстояние2, (double)(-Math.Sign(дорога.структура.угол1)) * (point.Modulus - дорога.АбсолютныйРадиус), num4);
					}
				}
				else
				{
					left.CopyTo(ref point); point.Subtract(ref дорога.концы[0]); point.Angle -= дорога.направления[0];
					дорога.концы[1].CopyTo(ref point2); point2.Subtract(ref дорога.концы[0]); point2.Angle -= дорога.направления[0];
					if (point.x >= 0.0 && point.x < point2.x)
					{
						point.y -= point2.y * point.x / point2.x;
						point.x *= дорога.Длина / point2.x;
						double num5 = pos.y - дорога.НайтиВысоту(point.x);
						if (Math.Abs(point.y) < дорога.НайтиШирину(point.x) / 2.0 && num5 >= -1.0 && num5 < 5.0)
							return new Положение(дорога, point.x, point.y, num5);
					}
				}
				return default(Положение);
			}
			return default(Положение);
		}

		public Положение Найти_положение(DoublePoint pos, Road дорога) => Найти_положение(new Double3DPoint(pos.x, 0.0, pos.y), дорога);

        private bool МежрейсовыйОтстой(Order order, Trip next)
        {
            if (next == null || order?.рейсы == null || time >= next.время_отправления ||
                next.pathes == null || next.дорога_отправления == null) return false;
            int index = Array.IndexOf(order.рейсы, next);
            if (index <= 0) return false;
            Trip previous = order.рейсы[index - 1];
            return previous != null && !previous.inPark && previous.pathes != null &&
                ВремяГодное(previous.время_прибытия) && time >= previous.время_прибытия &&
                previous.дорога_прибытия == next.дорога_отправления &&
                next.дорога_отправления != order.парк?.выезд;
        }

        private bool РазместитьНаКонечной(Transport vehicle, Road road)
        {
            if (road == null || road is Рельс || road.кривая) return false;
            double front = Math.Max(3, vehicle.length0);
            double rear = Math.Max(3, Math.Abs(vehicle.length1));
            double half = Math.Max(1, vehicle.width);
            double limit = Math.Min(road.НайтиШирину(0), road.НайтиШирину(road.Длина)) / 2 - half - 0.35;
            if (limit < 0) return false;
            for (double d = road.Длина - front - 1; d >= rear; d -= 1)
            {
                for (double shift = -Math.Min(7, limit); shift <= 0; shift += 0.5)
                {
                    bool free = true;
                    foreach (Transport other in транспорты)
                    {
                        if (other.текущее_положение.Дорога != road) continue;
                        // SetPosition задаёт центр кузова, текущее_положение относится к передней оси.
                        var p = Найти_положение(other.Координаты3D, road);
                        if (p.Дорога != road || Math.Abs(p.отклонение - shift) >= half + other.width + 0.8) continue;
                        if (d + front + 4 > p.расстояние - Math.Abs(other.length1) &&
                            d - rear - 4 < p.расстояние + other.length0) { free = false; break; }
                    }
                    if (!free) continue;
                    if (vehicle.маршрут.typeOfTransport == 1)
                    {
                        var probe = new Double3DPoint();
                        probe.XZPoint = road.НайтиКоординаты(d, shift);
                        if (!ЕстьПроводНадТочкой(probe, 2.3)) continue;
                    }
                    vehicle.SetPosition(road, d, shift, Double3DPoint.Zero, DoublePoint.Zero, this);
                    return true;
                }
            }
            return false;
        }

        public void Найти_положение_наряда(Order наряд, ref Trip рейс, ref Road дорога,
                                    ref double расстояние_по_дороге, ref bool from_park)
        {
            if (наряд == null || наряд.рейсы == null) return;

            for (int i = 0; i < наряд.рейсы.Length; i++)
            {
                var t = наряд.рейсы[i];
                if (t == null) continue;

                // ★ Битое время — игнорируем рейс целиком.
                if (!ВремяГодное(t.время_прибытия)) continue;

                if (time < t.время_прибытия)
                {
                    рейс = t;

                    if (time < t.время_отправления)
                    {
                        if (МежрейсовыйОтстой(наряд, t))
                        {
                            from_park = false;
                            дорога = t.дорога_отправления;
                            расстояние_по_дороге = Math.Max(0, дорога.Длина - 7);
                            break;
                        }
                        bool это_парк = (наряд.парк != null && наряд.парк.выезд != null)
                            && (t.дорога_отправления == наряд.парк.выезд
                                || (t.дорога_отправления != null &&
                                    (t.дорога_отправления.концы[0] - наряд.парк.выезд.концы[0]).Modulus < 0.1 &&
                                    (t.дорога_отправления.концы[1] - наряд.парк.выезд.концы[1]).Modulus < 0.1));

                        if (это_парк || наряд.парк != null && наряд.парк.пути_стоянки.Length > 0)
                        {
                            from_park = true;
                            дорога = наряд.парк.выезд ?? наряд.парк.пути_стоянки[0];
                            расстояние_по_дороге = Cheats._random.NextDouble()
                                * Math.Min(Math.Abs(дорога.Длина - 20.0), дорога.Длина);
                        }
                        else
                        {
                            дорога = t.дорога_отправления;
                            расстояние_по_дороге = Cheats._random.NextDouble() * (дорога.Длина * 0.4);
                        }
                        break;
                    }
                    // рейс в пути — едем по нему как раньше
                    double num = рейс.длина_пути * (time - t.время_отправления)
                               / (t.время_прибытия - t.время_отправления);
                    foreach (Road road in рейс.pathes)
                    {
                        if (num < road.Длина) { дорога = road; расстояние_по_дороге = num; break; }
                        num -= road.Длина;
                    }
                    break;
                }

                if (i == наряд.рейсы.Length - 1)
                {
                    рейс = t;
                    if (наряд.парк != null && наряд.парк.пути_стоянки.Length > 0)
                    {
                        from_park = true;
                        дорога = наряд.парк.выезд ?? наряд.парк.пути_стоянки[0];
                        расстояние_по_дороге = Cheats._random.NextDouble() * 20.0;
                    }
                    else
                    {
                        дорога = t.дорога_прибытия;
                        расстояние_по_дороге = Cheats._random.NextDouble() * (дорога.Длина * 0.4);
                    }
                }
            }
        }

        public void Обновить(Игрок[] игроки)
        {
            Обновить_время();
            double elapsed = прошлоВремени;
            // При ускорении за один кадр может пройти несколько шагов по 50 мс или меньше.
            // Делим весь интервал поровну и возвращаем его в finally для остальных систем кадра.
            int steps = SimulationSteps(elapsed);
            try
            {
                прошлоВремени = elapsed / steps;
                for (int step = 0; step < steps; step++) AdvanceTraffic(игроки);
            }
            finally { прошлоВремени = elapsed; }
        }

        internal static int SimulationSteps(double elapsed)
        {
            return Math.Max(1, (int)Math.Ceiling(elapsed / 0.05));
        }

        // Порядок одного шага: размещение машин, занятые участки, сигналы, решения всех
        // водителей, затем движение. Если двигать каждую машину сразу после её решения,
        // следующий бот будет видеть часть соседей уже в новых координатах.
        private void AdvanceTraffic(Игрок[] игроки)
        {
            time += прошлоВремени;
            if (time >= 97200.0) time -= 86400.0;

            BuildTransportGrid();
            if (pendingSpawns.Count > 0)
            {
                // После успешного выезда в списке транспорта появятся новые машины.
                // Вторая сборка сетки нужна до первого расчёта дистанций до них.
                ОбработатьPendingSpawns();
                BuildTransportGrid();
            }
            // Все боты видят одну картину движения до начала шага физики.
            foreach (Transport vehicle in транспорты)
            {
                vehicle.ПроверитьИндексРейса();
                vehicle.RefreshOccupancy(this);
            }

            // Фазы нужны ботам по всей карте независимо от камеры и частоты кадров.
            foreach (var system in светофорныеСистемы) system?.Обновить(this);

            // ★ ОБНОВЛЕНИЕ ИИ (уже перенесено сюда ранее)
            foreach (Transport t in транспорты)
            {
                if (t.управление.автоматическое)
                {
                    try { t.АвтоматическиУправлять(this); }
                    catch (Exception ex) { Logger.Log("World.AI", "AI crash: " + ex.Message); t.управление.автоматическое = false; }
                }
            }

            foreach (Transport item in транспорты) item.Обновить(this, игроки);


        }

        public void Обновить_время_old()
		{
			double num = (double)Environment.TickCount / time_speed;
			if (системноеВремя == 0.0) системноеВремя = num;
			прошлоВремени = num - системноеВремя;
			dtmax = Math.Max(dtmax, прошлоВремени);
			if (!MainForm.in_editor) прошлоВремени = Math.Min(прошлоВремени, 0.05); // было 0.25, все улетало // 0.05 с — это 20 FPS-эквивалент. Больше нельзя: при пропущенном
                                                                                    // кадре рендера (device lost) бот на 30 км/ч пролетит 4 метра
                                                                                    // и «проскочит» остановку. Лучше пусть игра «замедлится».
            системноеВремя = num;
		}

        public void Обновить_время()
        {
            // ★ 1. Получаем абсолютное реальное время в секундах (фиксированное деление на 1000.0)
            double num = (double)Environment.TickCount / 1000.0;

            if (системноеВремя == 0.0)
                системноеВремя = num;

            // ★ 2. Считаем чистую реальную дельту (разницу времени между кадрами)
            double realDelta = num - системноеВремя;

            // ★ 3. Защита от лагов (не больше 50 мс за один кадр)
            if (!MainForm.in_editor)
                realDelta = Math.Min(realDelta, 0.05);

            // ★ 4. Применяем множитель скорости.
            // time_speed = 1000.0 (стандарт) -> 1000.0 / 1000.0 = 1.0 (x1)
            // time_speed = 200.0 (ускорение) -> 1000.0 / 200.0 = 5.0 (x5)
            double speedMultiplier = 1000.0 / time_speed;

            // Итоговое игровое время за кадр
            прошлоВремени = realDelta * speedMultiplier;

            dtmax = Math.Max(dtmax, прошлоВремени);

            системноеВремя = num;
        }

        // ★ Кэш LoadCitySimple: разобранный лёгкий мир по (файл, mtime).
        //   Для 2.9 МБ карты парсинг занимает секунды; Options может
        //   открываться десятки раз за сессию, и каждый раз парсить заново —
        //   бессмысленно.
        private static SimpleCityCache _simpleCache;
        private int baseProgress;

        private class SimpleCityCache
        {
            public string Path;
            public DateTime Mtime;
            public long Size;
            public MyList listДороги;
            public Парк[] парки;
            public List<Stop> остановки;
            public Route[] маршруты;
            public int RailsCount;
            public int RoadsCount;
            public int TrolleyWiresCount;
        }

        /// <summary>
        /// Считает прямых детей текущего элемента без построения DOM.
        /// Для <Rails> и <Roads> это даёт count за O(N) без аллокаций.
        /// </summary>
        private static int CountDirectChildren(System.Xml.XmlReader reader)
        {
            if (reader.IsEmptyElement) return 0;
            int count = 0;
            int depth = reader.Depth;
            reader.Read();
            while (!reader.EOF && reader.Depth > depth)
            {
                if (reader.NodeType == System.Xml.XmlNodeType.Element) count++;
                reader.Skip();
            }
            return count;
        }

        /// <summary>
        /// Загружает поддерево текущего элемента в отдельный XmlDocument.
        /// Используется для маленьких секций (Parks/Stops/Routes).
        /// </summary>
        private static System.Xml.XmlDocument LoadSubtree(System.Xml.XmlReader outer)
        {
            try
            {
                var doc = new System.Xml.XmlDocument();
                using (var sub = outer.ReadSubtree())
                {
                    sub.Read();
                    doc.Load(sub);
                }
                return doc;
            }
            catch (Exception ex)
            {
                Logger.Log("LoadCitySimple.Subtree", ex.Message);
                return null;
            }
        }

        private void ParseParksSimple(XmlElement parksEl, List<Парк> outList, int totalRoads)
        {
            if (parksEl == null) return;
            // ★ Защита от комментариев
            foreach (XmlNode node in parksEl.ChildNodes)
            {
                if (node.NodeType != XmlNodeType.Element) continue;
                XmlElement e = (XmlElement)node;

                var park = new Парк(e["name"] != null ? e["name"].InnerText : "");
                int outIdx = (int)Xml.GetDouble(e["out"]);
                if (outIdx >= 0 && outIdx < ВсеДороги.Length) park.выезд = ВсеДороги[outIdx];
                outList.Add(park);
            }
        }

        private void ParseStopsSimple(XmlElement stopsEl, List<Stop> outList, int totalRoads)
        {
            if (stopsEl == null) return;
            // ★ Защита от комментариев
            foreach (XmlNode node in stopsEl.ChildNodes)
            {
                if (node.NodeType != XmlNodeType.Element) continue;
                XmlElement e = (XmlElement)node;

                string name = e["name"] != null ? e["name"].InnerText : "";
                int ri = (int)Xml.GetDouble(e["rail"]);

                if (ri < 0 || ri >= ВсеДороги.Length)
                {
                    var stub = new Stop("Stop (4 routes)", new TypeOfTransport(0), null, 0.0);
                    stub.название = name;
                    outList.Add(stub);
                    continue;
                }

                string modelName = Xml.GetString(e["model"], "Stop (4 routes)");
                var stop = new Stop(modelName, new TypeOfTransport(0), ВсеДороги[ri], Xml.GetDouble(e["distance"]));
                outList.Add(stop);

                XmlElement typeEl = e["type"];
                if (typeEl != null)
                {
                    if (typeEl.InnerText == "0" || typeEl.InnerText == "1" || typeEl.InnerText == "2")
                        stop.typeOfTransport[(int)Xml.GetDouble(e["type"])] = true;
                    else
                    {
                        var kids = typeEl.ChildNodes;
                        if (kids.Count >= 3)
                        {
                            stop.typeOfTransport[0] = kids[0].InnerText == "True";
                            stop.typeOfTransport[1] = kids[1].InnerText == "True";
                            stop.typeOfTransport[2] = kids[2].InnerText == "True";
                        }
                    }
                }
                stop.название = name;
            }
        }

        private void ParseRoutesSimple(XmlElement routesEl, List<Route> outList)
        {
            if (routesEl == null) return;
            // ★ Защита от комментариев
            foreach (XmlNode rNode in routesEl.ChildNodes)
            {
                if (rNode.NodeType != XmlNodeType.Element) continue;
                XmlElement routeNode = (XmlElement)rNode;

                var route = new Route(0, routeNode["name"] != null ? routeNode["name"].InnerText : ("R" + outList.Count));
                if (routeNode["type"] != null) route.typeOfTransport = (int)Xml.GetDouble(routeNode["type"]);

                // route_runs
                XmlElement routeRuns = routeNode["route_runs"];
                if (routeRuns != null)
                {
                    foreach (XmlNode n in routeRuns.ChildNodes)
                    {
                        if (n.NodeType != XmlNodeType.Element) continue;
                        XmlElement r = (XmlElement)n;
                        var trip = new Trip { route = route, время_прибытия = Xml.GetDouble(r["time"]) };
                        XmlElement rr = r["run_rails"];
                        if (rr != null)
                        {
                            var rrList = new List<XmlElement>();
                            foreach (XmlNode x in rr.ChildNodes) if (x.NodeType == XmlNodeType.Element) rrList.Add((XmlElement)x);

                            trip.pathes = new Road[Math.Min(rrList.Count, 1)];
                            for (int p = 0; p < trip.pathes.Length; p++)
                            {
                                int idx = (int)Xml.GetDouble(rrList[p]);
                                trip.pathes[p] = (idx >= 0 && idx < ВсеДороги.Length) ? ВсеДороги[idx] : null;
                            }
                        }
                        route.trips.Add(trip);
                    }
                }

                // park_runs
                XmlElement parkRuns = routeNode["park_runs"];
                if (parkRuns != null)
                {
                    foreach (XmlNode n in parkRuns.ChildNodes)
                    {
                        if (n.NodeType != XmlNodeType.Element) continue;
                        XmlElement r = (XmlElement)n;
                        var trip = new Trip
                        {
                            route = route,
                            inPark = Xml.GetDouble(r["to_park"]) != 0.0,
                            inParkIndex = (int)Xml.GetDouble(r["to_park_index"]),
                            время_прибытия = Xml.GetDouble(r["time"])
                        };
                        XmlElement rr = r["run_rails"];
                        if (rr != null)
                        {
                            var rrList = new List<XmlElement>();
                            foreach (XmlNode x in rr.ChildNodes) if (x.NodeType == XmlNodeType.Element) rrList.Add((XmlElement)x);

                            trip.pathes = new Road[Math.Min(rrList.Count, 1)];
                            for (int p = 0; p < trip.pathes.Length; p++)
                            {
                                int idx = (int)Xml.GetDouble(rrList[p]);
                                trip.pathes[p] = (idx >= 0 && idx < ВсеДороги.Length) ? ВсеДороги[idx] : null;
                            }
                        }
                        route.parkTrips.Add(trip);
                    }
                }

                // Narads
                XmlElement narads = routeNode["Narads"];
                if (narads != null)
                {
                    var naradList = new List<XmlElement>();
                    foreach (XmlNode x in narads.ChildNodes) if (x.NodeType == XmlNodeType.Element) naradList.Add((XmlElement)x);

                    route.orders = new Order[naradList.Count];
                    for (int nn = 0; nn < naradList.Count; nn++)
                    {
                        XmlElement nNode = naradList[nn];
                        int parkIdx = (int)Xml.GetDouble(nNode["park"]);
                        Парк p = (parkIdx >= 0 && parkIdx < парки.Length) ? парки[parkIdx] : null;
                        route.orders[nn] = new Order(p, route,
                            nNode["name"] != null ? nNode["name"].InnerText : "",
                            Xml.GetString(nNode["transport"]));

                        XmlElement naradRuns = nNode["runs"];
                        if (naradRuns == null) continue;

                        var runList = new List<XmlElement>();
                        foreach (XmlNode x in naradRuns.ChildNodes) if (x.NodeType == XmlNodeType.Element) runList.Add((XmlElement)x);

                        route.orders[nn].рейсы = new Trip[runList.Count];
                        for (int rr = 0; rr < runList.Count; rr++)
                        {
                            XmlElement rNode2 = runList[rr];
                            int idx = (int)Xml.GetDouble(rNode2["index"]);
                            double t = Xml.GetDouble(rNode2["time"]);
                            bool park = Xml.GetDouble(rNode2["park"]) != 0.0;
                            var src = park ? route.parkTrips : route.trips;
                            if (idx >= 0 && idx < src.Count)
                                route.orders[nn].рейсы[rr] = src[idx].Clone(t);
                        }
                    }
                }

                outList.Add(route);
            }
        }

        public bool Сохранить_город(string filename, bool replacingArchive = false)
		{
            // --- Защита от перезаписи пустым миром ---
            bool fileExists = System.IO.File.Exists(filename);
            int roadsCount = listДороги.Count;

            if ((fileExists || replacingArchive) && roadsCount == 0)
            {
                DialogResult r = MessageBox.Show(
                    Localization.Ui("Empty1", "В мире 0 дорог, а файл уже существует.\n", "The map has no roads and the file already exists.\n") +
                    Localization.Ui("Empty2", "Это может означать, что карта не загрузилась корректно.\n", "The map may not have loaded correctly.\n") +
                    Localization.Ui("Empty3", "Перезаписать файл пустым миром?", "Overwrite the file with an empty map?"),
                    Localization.Ui("Saving", "Transcity — сохранение", "Trancity — saving"),
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning);
                if (r != DialogResult.Yes)
                {
                    Logger.Log("SaveCity", "Save aborted: empty world, user declined");
                    return false;
                }
            }

            if (fileExists)
            {
                try
                {
                    string bak = filename + ".bak";
                    System.IO.File.Copy(filename, bak, overwrite: true);
                    Logger.Log("SaveCity", "Backup created: " + bak);
                }
                catch (Exception ex)
                {
                    Logger.Log("SaveCity", "Backup failed: " + ex.Message);
                    // не критично — продолжаем сохранение
                }
            }
            // --- конец защиты ---
            Logger.Log("SaveCity", "Trying to save current city...");
			Stopwatch stopwatch = new Stopwatch();
			stopwatch.Start();
			XmlDocument xmlDocument = new XmlDocument();
			XmlElement parent = Xml.AddElement(xmlDocument, "City");

			XmlElement rails = Xml.AddElement(xmlDocument, parent, "Rails");
			for (int i = 0; i < Рельсы.Length; i++)
			{
				XmlElement e = Xml.AddElement(xmlDocument, rails, "rail" + i);
				Xml.AddElement(xmlDocument, e, "x0", Рельсы[i].концы[0].x);
				Xml.AddElement(xmlDocument, e, "y0", Рельсы[i].концы[0].y);
				Xml.AddElement(xmlDocument, e, "x1", Рельсы[i].концы[1].x);
				Xml.AddElement(xmlDocument, e, "y1", Рельсы[i].концы[1].y);
				Xml.AddElement(xmlDocument, e, "angle0", Рельсы[i].направления[0]);
				Xml.AddElement(xmlDocument, e, "angle1", Рельсы[i].направления[1]);
				Xml.AddElement(xmlDocument, e, "height0", Рельсы[i].высота[0]);
				Xml.AddElement(xmlDocument, e, "height1", Рельсы[i].высота[1]);
				Xml.AddElement(xmlDocument, e, "d_strel", Рельсы[i].расстояние_добавочных_проводов);
				Xml.AddElement(xmlDocument, e, "iskriv", Рельсы[i].кривая ? 1.0 : 0.0);
				Xml.AddElement(xmlDocument, e, "name", Рельсы[i].name);
			}
			XmlElement roads = Xml.AddElement(xmlDocument, parent, "Roads");
			for (int j = 0; j < Дороги.Length; j++)
			{
				XmlElement e = Xml.AddElement(xmlDocument, roads, "road" + j);
				Xml.AddElement(xmlDocument, e, "x0", Дороги[j].концы[0].x);
				Xml.AddElement(xmlDocument, e, "y0", Дороги[j].концы[0].y);
				Xml.AddElement(xmlDocument, e, "x1", Дороги[j].концы[1].x);
				Xml.AddElement(xmlDocument, e, "y1", Дороги[j].концы[1].y);
				Xml.AddElement(xmlDocument, e, "angle0", Дороги[j].направления[0]);
				Xml.AddElement(xmlDocument, e, "angle1", Дороги[j].направления[1]);
				Xml.AddElement(xmlDocument, e, "wide0", Дороги[j].ширина[0]);
				Xml.AddElement(xmlDocument, e, "wide1", Дороги[j].ширина[1]);
				Xml.AddElement(xmlDocument, e, "height0", Дороги[j].высота[0]);
				Xml.AddElement(xmlDocument, e, "height1", Дороги[j].высота[1]);
				Xml.AddElement(xmlDocument, e, "iskriv", Дороги[j].кривая ? 1.0 : 0.0);
				Xml.AddElement(xmlDocument, e, "name", Дороги[j].name);
			}
			XmlElement trolWires = Xml.AddElement(xmlDocument, parent, "Trolleybus_lines");
			for (int k = 0; k < контактныеПровода.Length; k++)
			{
				XmlElement e = Xml.AddElement(xmlDocument, trolWires, "line" + k);
				Xml.AddElement(xmlDocument, e, "x0", контактныеПровода[k].начало.x);
				Xml.AddElement(xmlDocument, e, "y0", контактныеПровода[k].начало.y);
				Xml.AddElement(xmlDocument, e, "x1", контактныеПровода[k].конец.x);
				Xml.AddElement(xmlDocument, e, "y1", контактныеПровода[k].конец.y);
				Xml.AddElement(xmlDocument, e, "height0", контактныеПровода[k].высота[0]);
				Xml.AddElement(xmlDocument, e, "height1", контактныеПровода[k].высота[1]);
				Xml.AddElement(xmlDocument, e, "right", контактныеПровода[k].правый ? 1.0 : 0.0);
				Xml.AddElement(xmlDocument, e, "no_contact", контактныеПровода[k].обесточенный ? 1.0 : 0.0);
			}
			XmlElement tramWires = Xml.AddElement(xmlDocument, parent, "Tramway_lines");
			for (int l = 0; l < контактныеПровода2.Length; l++)
			{
				XmlElement e = Xml.AddElement(xmlDocument, tramWires, "line" + l);
				Xml.AddElement(xmlDocument, e, "x0", контактныеПровода2[l].начало.x);
				Xml.AddElement(xmlDocument, e, "y0", контактныеПровода2[l].начало.y);
				Xml.AddElement(xmlDocument, e, "x1", контактныеПровода2[l].конец.x);
				Xml.AddElement(xmlDocument, e, "y1", контактныеПровода2[l].конец.y);
				Xml.AddElement(xmlDocument, e, "height0", контактныеПровода2[l].высота[0]);
				Xml.AddElement(xmlDocument, e, "height1", контактныеПровода2[l].высота[1]);
				Xml.AddElement(xmlDocument, e, "no_contact", контактныеПровода2[l].обесточенный ? 1.0 : 0.0);
			}
			XmlElement parksEl = Xml.AddElement(xmlDocument, parent, "Parks");
			for (int m = 0; m < парки.Length; m++)
			{
				XmlElement e = Xml.AddElement(xmlDocument, parksEl, "park" + m);
				Xml.AddElement(xmlDocument, e, "name", парки[m].название);
				Xml.AddElement(xmlDocument, e, "in", Найти_индекс_для_сохранения(парки[m].въезд));
				Xml.AddElement(xmlDocument, e, "out", Найти_индекс_для_сохранения(парки[m].выезд));
				XmlElement pr = Xml.AddElement(xmlDocument, e, "park_rails");
				for (int n = 0; n < парки[m].пути_стоянки.Length; n++)
				{
					int idx = Найти_индекс_для_сохранения(парки[m].пути_стоянки[n]);
					if (idx >= 0) Xml.AddElement(xmlDocument, pr, "park_rail" + n, idx);
				}
			}
			XmlElement routesEl = Xml.AddElement(xmlDocument, parent, "Routes");
			for (int n = 0; n < маршруты.Length; n++)
			{
				XmlElement e = Xml.AddElement(xmlDocument, routesEl, "route" + n);
				Xml.AddElement(xmlDocument, e, "name", маршруты[n].number);
				Xml.AddElement(xmlDocument, e, "type", маршруты[n].typeOfTransport);
				XmlElement runsEl = Xml.AddElement(xmlDocument, e, "route_runs");
				for (int k = 0; k < маршруты[n].trips.Count; k++)
				{
					XmlElement r = Xml.AddElement(xmlDocument, runsEl, "run" + k);
					Xml.AddElement(xmlDocument, r, "time", маршруты[n].trips[k].время_прибытия);
					XmlElement rr = Xml.AddElement(xmlDocument, r, "run_rails");
					for (int i = 0; i < маршруты[n].trips[k].pathes.Length; i++)
						Xml.AddElement(xmlDocument, rr, "run_rail" + i, Найти_индекс_для_сохранения(маршруты[n].trips[k].pathes[i]));
					XmlElement st = Xml.AddElement(xmlDocument, r, "Stops");
					if (маршруты[n].trips[k].tripStopList != null)
						for (int s = 0; s < маршруты[n].trips[k].tripStopList.Count; s++)
						{
							var ts = маршруты[n].trips[k].tripStopList[s];
							if (ts.stop.typeOfTransport[маршруты[n].typeOfTransport])
							{
								int si = остановки.IndexOf(ts.stop);
								if (si >= 0) Xml.AddElement(xmlDocument, st, "Stop" + si, ts.active ? 1.0 : 0.0);
							}
						}
				}
				XmlElement pruns = Xml.AddElement(xmlDocument, e, "park_runs");
				for (int k = 0; k < маршруты[n].parkTrips.Count; k++)
				{
					XmlElement r = Xml.AddElement(xmlDocument, pruns, "run" + k);
					Xml.AddElement(xmlDocument, r, "to_park", маршруты[n].parkTrips[k].inPark ? 1.0 : 0.0);
					Xml.AddElement(xmlDocument, r, "to_park_index", маршруты[n].parkTrips[k].inParkIndex);
					Xml.AddElement(xmlDocument, r, "time", маршруты[n].parkTrips[k].время_прибытия);
					XmlElement rr = Xml.AddElement(xmlDocument, r, "run_rails");
					for (int i = 0; i < маршруты[n].parkTrips[k].pathes.Length; i++)
						Xml.AddElement(xmlDocument, rr, "run_rail" + i, Найти_индекс_для_сохранения(маршруты[n].parkTrips[k].pathes[i]));
				}
				XmlElement naradsEl = Xml.AddElement(xmlDocument, e, "Narads");
				for (int k = 0; k < маршруты[n].orders.Length; k++)
				{
					XmlElement nn = Xml.AddElement(xmlDocument, naradsEl, "narad" + k);
					Xml.AddElement(xmlDocument, nn, "name", маршруты[n].orders[k].номер);
					Xml.AddElement(xmlDocument, nn, "park", Найти_индекс(маршруты[n].orders[k].парк));
					Xml.AddElement(xmlDocument, nn, "transport", маршруты[n].orders[k].transport);
					Xml.AddElement(xmlDocument, nn, "po_rabochim", маршруты[n].orders[k].поРабочим ? 1.0 : 0.0);
					Xml.AddElement(xmlDocument, nn, "po_vihodnim", маршруты[n].orders[k].поВыходным ? 1.0 : 0.0);
					XmlElement runsEl2 = Xml.AddElement(xmlDocument, nn, "runs");
					for (int i = 0; i < маршруты[n].orders[k].рейсы.Length; i++)
					{
						var t = маршруты[n].orders[k].рейсы[i];
						XmlElement r = Xml.AddElement(xmlDocument, runsEl2, "run" + i);
						bool park = false;
						int idx = Найти_индекс(t, маршруты[n], ref park);
						if (idx < 0) idx = 0;
						Xml.AddElement(xmlDocument, r, "park", park ? 1.0 : 0.0);
						Xml.AddElement(xmlDocument, r, "index", idx);
						Xml.AddElement(xmlDocument, r, "time", t.время_отправления);
					}
				}
			}
			XmlElement stopsEl = Xml.AddElement(xmlDocument, parent, "Stops");
			for (int i = 0; i < остановки.Count; i++)
			{
				XmlElement e = Xml.AddElement(xmlDocument, stopsEl, "stop" + i);
				Xml.AddElement(xmlDocument, e, "name", остановки[i].название);
				Xml.AddElement(xmlDocument, e, "model", остановки[i].name);
				XmlElement t = Xml.AddElement(xmlDocument, e, "type");
				Xml.AddElement(xmlDocument, t, "Tramway", остановки[i].typeOfTransport[0].ToString());
				Xml.AddElement(xmlDocument, t, "Trolleybus", остановки[i].typeOfTransport[1].ToString());
				Xml.AddElement(xmlDocument, t, "Bus", остановки[i].typeOfTransport[2].ToString());
				Xml.AddElement(xmlDocument, e, "rail", Найти_индекс_для_сохранения(остановки[i].road));
				Xml.AddElement(xmlDocument, e, "distance", остановки[i].distance);
				XmlElement sp = Xml.AddElement(xmlDocument, e, "stop_path");
				for (int k = 0; k < остановки[i].частьПути.Length; k++)
				{
					int idx = Найти_индекс_для_сохранения(остановки[i].частьПути[k]);
					if (idx < 0) break;
					Xml.AddElement(xmlDocument, sp, "stop_rail" + k, idx);
				}
			}
			XmlElement signalsEl = Xml.AddElement(xmlDocument, parent, "Signals");
			for (int i = 0; i < сигнальныеСистемы.Length; i++)
			{
				XmlElement e = Xml.AddElement(xmlDocument, signalsEl, "signal" + i);
				Xml.AddElement(xmlDocument, e, "status", сигнальныеСистемы[i].состояние);
				Xml.AddElement(xmlDocument, e, "bound", сигнальныеСистемы[i].граница_переключения);
				XmlElement elements = Xml.AddElement(xmlDocument, e, "elements");
				for (int j = 0; j < сигнальныеСистемы[i].vsignals.Count; j++)
				{
					XmlElement el = Xml.AddElement(xmlDocument, elements, "element" + j);
					Xml.AddElement(xmlDocument, el, "type", "Сигнал");
					Xml.AddElement(xmlDocument, el, "model", сигнальныеСистемы[i].vsignals[j].name);
					Xml.AddElement(xmlDocument, el, "rail", Найти_индекс_для_сохранения(сигнальныеСистемы[i].vsignals[j].положение.Дорога));
					Xml.AddElement(xmlDocument, el, "distance", сигнальныеСистемы[i].vsignals[j].положение.расстояние);
					Xml.AddElement(xmlDocument, el, "place", сигнальныеСистемы[i].vsignals[j].положение.отклонение);
					Xml.AddElement(xmlDocument, el, "height", сигнальныеСистемы[i].vsignals[j].положение.высота);
				}
				for (int j = 0; j < сигнальныеСистемы[i].элементы.Count; j++)
				{
					XmlElement el = Xml.AddElement(xmlDocument, elements, "element" + (j + сигнальныеСистемы[i].vsignals.Count));
					Xml.AddElement(xmlDocument, el, "type", "Контакт");
					Xml.AddElement(xmlDocument, el, "rail", Найти_индекс_для_сохранения(сигнальныеСистемы[i].элементы[j].дорога));
					Xml.AddElement(xmlDocument, el, "distance", сигнальныеСистемы[i].элементы[j].расстояние);
					Xml.AddElement(xmlDocument, el, "minus", сигнальныеСистемы[i].элементы[j].минус ? 1.0 : 0.0);
				}
			}
			XmlElement svetEl = Xml.AddElement(xmlDocument, parent, "Svetofor_systems");
			for (int i = 0; i < светофорныеСистемы.Length; i++)
			{
				XmlElement e = Xml.AddElement(xmlDocument, svetEl, "svetofor_system" + i);
				Xml.AddElement(xmlDocument, e, "begin", светофорныеСистемы[i].начало_работы);
				Xml.AddElement(xmlDocument, e, "end", светофорныеСистемы[i].окончание_работы);
				Xml.AddElement(xmlDocument, e, "cycle", светофорныеСистемы[i].цикл);
				Xml.AddElement(xmlDocument, e, "time_to_green", светофорныеСистемы[i].время_переключения_на_зелёный);
				Xml.AddElement(xmlDocument, e, "time_of_green", светофорныеСистемы[i].время_зелёного);
				XmlElement sv = Xml.AddElement(xmlDocument, e, "svetofors");
				for (int j = 0; j < светофорныеСистемы[i].светофоры.Count; j++)
				{
					XmlElement s = Xml.AddElement(xmlDocument, sv, "svetofor" + j);
					Xml.AddElement(xmlDocument, s, "model", светофорныеСистемы[i].светофоры[j].name);
					Xml.AddElement(xmlDocument, s, "rail", Найти_индекс_для_сохранения(светофорныеСистемы[i].светофоры[j].положение.Дорога));
					Xml.AddElement(xmlDocument, s, "distance", светофорныеСистемы[i].светофоры[j].положение.расстояние);
					Xml.AddElement(xmlDocument, s, "place", светофорныеСистемы[i].светофоры[j].положение.отклонение);
					Xml.AddElement(xmlDocument, s, "height", светофорныеСистемы[i].светофоры[j].положение.высота);
					Xml.AddElement(xmlDocument, s, "arrow_green", светофорныеСистемы[i].светофоры[j].зелёная_стрелка);
					Xml.AddElement(xmlDocument, s, "arrow_yellow", светофорныеСистемы[i].светофоры[j].жёлтая_стрелка);
					Xml.AddElement(xmlDocument, s, "arrow_red", светофорныеСистемы[i].светофоры[j].красная_стрелка);
				}
				XmlElement ssig = Xml.AddElement(xmlDocument, e, "svetofor_signals");
				for (int j = 0; j < светофорныеСистемы[i].светофорные_сигналы.Count; j++)
				{
					XmlElement s = Xml.AddElement(xmlDocument, ssig, "svetofor_signal" + j);
					Xml.AddElement(xmlDocument, s, "rail", Найти_индекс_для_сохранения(светофорныеСистемы[i].светофорные_сигналы[j].дорога));
					Xml.AddElement(xmlDocument, s, "distance", светофорныеСистемы[i].светофорные_сигналы[j].расстояние);
				}
			}
			XmlElement objectsEl = Xml.AddElement(xmlDocument, parent, "Objects");
			for (int i = 0; i < объекты.Count; i++)
			{
				XmlElement e = Xml.AddElement(xmlDocument, objectsEl, "object" + i);
				Xml.AddElement(xmlDocument, e, "filename", объекты[i].filename);
				Xml.AddElement(xmlDocument, e, "x0", объекты[i].x0);
				Xml.AddElement(xmlDocument, e, "y0", объекты[i].y0);
				Xml.AddElement(xmlDocument, e, "angle0", объекты[i].angle0);
				Xml.AddElement(xmlDocument, e, "height0", объекты[i].height0);
			}
			xmlDocument.Save(filename);
			stopwatch.Stop();
			Logger.Log("SaveCity", "City saved to file " + filename);
			Logger.Log("SaveCity", "Elapsed time : " + stopwatch.Elapsed.ToString());
            return true;
		}

		public double GetHeight(DoublePoint pos) => земля.GetHeight(pos);

        /// <summary>
        /// Свободна ли точка (дорога, расстояние) — нет ли в радиусе minDist
        /// другого транспорта.
        /// </summary>
        public bool ТочкаСвободна(Road дорога, double расстояние, double minDist)
        {
            if (дорога == null) return false;
            DoublePoint p = дорога.НайтиКоординаты(расстояние, 0.0);
            double minDist2 = minDist * minDist;

            // Ищем только в радиусе 1 ячейки (200 метров)
            long centerKey = GetGridKey(p.x, p.y);
            long cx = centerKey >> 32;
            long cy = (int)(centerKey & 0xFFFFFFFF);

            for (long dx = -1; dx <= 1; dx++)
            {
                for (long dy = -1; dy <= 1; dy++)
                {
                    long k = (cx + dx << 32) | (uint)(cy + dy);
                    if (_transportGrid.TryGetValue(k, out List<Transport> cellTransport))
                    {
                        foreach (Transport t in cellTransport)
                        {
                            if (t == null || t.position == null) continue;
                            double tdx = t.position.x - p.x;
                            double tdy = t.position.y - p.y;
                            if (tdx * tdx + tdy * tdy < minDist2) return false;
                        }
                    }
                }
            }
            return true;
        }

        /// <summary>
        /// Проверяет, проходит ли КС над точкой position (в плоскости XZ),
        /// в пределах полосы width. Возвращает true, если есть хотя бы один
        /// необесточенный провод.
        /// </summary>
        public bool ЕстьПроводНадТочкой(Double3DPoint pos, double width)
        {
            if (контактныеПровода == null) return false;
            foreach (var wire in контактныеПровода)
            {
                if (wire == null || wire.обесточенный) continue;

                DoublePoint pt = pos.XZPoint - wire.начало;
                pt.Angle -= wire.направление;
                if (Math.Abs(pt.y) <= width && pt.x >= 0.0 && pt.x <= wire.длина)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Точка пригодна для спавна ПС вне парка:
        ///   - не у самого начала/конца сплайна;
        ///   - не у развилки/кольца (иначе автоматика на первом же
        ///     перекрёстке может уехать не по маршруту);
        ///   - для троллейбуса — провод должен быть не только «под точкой»,
        ///     но и тянуться вперёд хотя бы на 30 м.
        /// </summary>
        public bool ТочкаПригоднаДляСпавна(Road дорога, double расстояние, bool нуженПровод)
        {
            if (дорога == null) return false;
            if (дорога.Длина < 5.0) return false;

            // Не ближе 15 м к началу и к концу сплайна.
            if (расстояние < 15.0) return false;
            if (расстояние > дорога.Длина - 15.0) return false;

            // Не у развилки: если у дороги больше одного продолжения и мы
            // близко к её концу — это «спорное» место для спавна.
            if (дорога.следующиеДороги.Length > 1 && расстояние > дорога.Длина - 40.0)
                return false;
            // То же в начале: если дорога «сходится» с несколькими предыдущими.
            if (дорога.предыдущиеДороги.Length > 1 && расстояние < 40.0)
                return false;

            if (нуженПровод)
            {
                // Проверяем провод в нескольких точках вперёд: 0, 5, 10, ... 30 м.
                // Одной точки «под ПС» недостаточно — провод может просто
                // пересекать дорогу в этом месте и закончиться.
                for (double offset = 0.0; offset <= 30.0; offset += 5.0)
                {
                    double d = расстояние + offset;
                    if (d > дорога.Длина) break;

                    Double3DPoint probe = default(Double3DPoint);
                    probe.XZPoint = дорога.НайтиКоординаты(d, 0.0);
                    probe.y = дорога.НайтиВысоту(d);

                    if (!ЕстьПроводНадТочкой(probe, 1.5))
                        return false;
                }
            }
            return true;
        }

    }
}
