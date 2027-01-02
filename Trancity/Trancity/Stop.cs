using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace Trancity
{
	public class Stop : BaseStop, IComparable<Stop>
	{
		public class Расписание
		{
			public int[] поВыходным = new int[0];
			public int[] поРабочим = new int[0];

			public bool Ежедневное
			{
				get
				{
					if (поРабочим.Length != поВыходным.Length) return false;
					for (int i = 0; i < поРабочим.Length; i++)
						if (поРабочим[i] != поВыходным[i]) return false;
					return true;
				}
			}

			public string StrПоВыходным(int index)
			{
				int num = поВыходным[index] / 3600 % 24;
				int num2 = поВыходным[index] / 60 % 60;
				return num + ":" + num2.ToString("00");
			}

			public string StrПоРабочим(int index)
			{
				int num = поРабочим[index] / 3600 % 24;
				int num2 = поРабочим[index] / 60 % 60;
				return num + ":" + num2.ToString("00");
			}

			public string ИнтервалыПоВыходным(int timeIndex)
			{
				if (поВыходным == null || поВыходным.Length == 0) return "—";
				int[] array = new int[5];
				array[4] = поВыходным.Length - 1;
				array[0] = 0; array[1] = array[4]; array[2] = array[4]; array[3] = array[4];
				for (int i = 0; i < поВыходным.Length; i++)
				{
					if (array[1] == array[4] && поВыходным[i] >= 36000) array[1] = i;
					if (array[2] == array[4] && поВыходным[i] >= 57600) array[2] = i;
					if (array[3] == array[4] && поВыходным[i] >= 72000) array[3] = i;
				}
				int[] array2 = new int[4];
				for (int j = 0; j < array2.Length; j++) array2[j] = array[j + 1] - array[j];
				if (array2[timeIndex] == 0) return "—";
				int num = array[timeIndex + 1];
				if (timeIndex + 2 < 5 && array[timeIndex + 2] == num)
				{
					num--;
					if (array2[timeIndex] > 1) array2[timeIndex]--;
				}
				return (int)Math.Ceiling((double)(поВыходным[num] - поВыходным[array[timeIndex]]) / 60.0 / array2[timeIndex]) + " мин.";
			}

			public string ИнтервалыПоРабочим(int timeIndex)
			{
				if (поРабочим == null || поРабочим.Length == 0) return "—";
				int[] array = new int[5];
				array[4] = поРабочим.Length - 1;
				array[0] = 0; array[1] = array[4]; array[2] = array[4]; array[3] = array[4];
				for (int i = 0; i < поРабочим.Length; i++)
				{
					if (array[1] == array[4] && поРабочим[i] >= 36000) array[1] = i;
					if (array[2] == array[4] && поРабочим[i] >= 57600) array[2] = i;
					if (array[3] == array[4] && поРабочим[i] >= 72000) array[3] = i;
				}
				int[] array2 = new int[4];
				for (int j = 0; j < array2.Length; j++) array2[j] = array[j + 1] - array[j];
				if (array2[timeIndex] == 0) return "—";
				int num = array[timeIndex + 1];
				if (timeIndex + 2 < 5 && array[timeIndex + 2] == num)
				{
					num--;
					if (array2[timeIndex] > 1) array2[timeIndex]--;
				}
				return (int)Math.Ceiling((double)(поРабочим[num] - поРабочим[array[timeIndex]]) / 60.0 / array2[timeIndex]) + " мин.";
			}
		}

		// Статические шрифты и кисти — устраняем утечку GDI.
		private static readonly Font  _fSmall     = new Font("Verdana", 7f);
		private static readonly Font  _fRouteNum  = new Font("Verdana", 12f, FontStyle.Bold);
		private static readonly Font  _fRouteNum2 = new Font("Verdana", 8f,  FontStyle.Bold);
		private static readonly Font  _fTiny      = new Font("Verdana", 5.5f);
		private static readonly Font  _fMicro     = new Font("Verdana", 4f);
		private static readonly Brush _bBlack     = new SolidBrush(Color.Black);
		private static readonly Brush _bWorkday   = new SolidBrush(Color.FromArgb(-13749870));
		private static readonly Brush _bWeekend   = new SolidBrush(Color.FromArgb(-1237980));
		private static readonly Pen   _penBlack   = new Pen(Color.Black);

		private Route[] _маршруты;
		public string название;
		public static bool неЗагружаемКартинки;
		private Расписание[] _расписания;
		public Road[] частьПути;

		// Кэш: пересобирать текстуру только при изменении набора данных.
		private int _cacheSignature = int.MinValue;
		private bool _cacheTram, _cacheTrol, _cacheBus;
		private string _cacheName;

		public Stop(string mname, TypeOfTransport видТранспорта, Road дорога, double расстояние)
			: base(mname)
		{
			частьПути = new Road[0];
			название = "";
			_маршруты = new Route[0];
			_расписания = new Расписание[0];
			typeOfTransport = видТранспорта;
			base.road = дорога;
			distance = расстояние;
		}

		public Stop(string mname, TypeOfTransport видТранспорта, string название, Road дорога, double расстояние)
			: this(mname, видТранспорта, дорога, расстояние) { this.название = название; }

		public Stop(string mname, TypeOfTransport видТранспорта, Road дорога, double расстояние, bool служебная)
			: this(mname, видТранспорта, дорога, расстояние) { serviceStop = служебная; }

		private static void DrawCenteredString(Graphics graphics, string s, Font font, Brush brush, float x, float y)
		{
			graphics.DrawString(s, font, brush, x - 0.5f * graphics.MeasureString(s, font).Width, y);
		}

		private int ComputeRoutesSignature()
		{
			unchecked
			{
				int h = 17;
				if (_маршруты != null)
					foreach (var r in _маршруты) h = h * 31 + (r != null ? r.number.GetHashCode() : 0);
				return h;
			}
		}

		internal Stop PrepareModel(string next)
        {
            var temp = new Stop(next, typeOfTransport, null, distance);
            temp.название = название;
            temp._маршруты = _маршруты;
            temp._расписания = _расписания;
            temp.CreateMesh();
            if (temp.HasEditorMesh && !serviceStop) temp.ОбновитьКартинку();
            return temp;
        }

        internal void SwapModel(Stop temp)
        {
            SwapGeometry(temp);
            SwapField(ref name, ref temp.name);
            SwapField(ref model, ref temp.model);
            _cacheSignature = int.MinValue;
        }

        public void ОбновитьКартинку()
		{
			if (model == null || _meshTextureFilenames == null) return;
            string text = model.FindStringArg("tram_tex", string.Empty);
			string text2 = "";
			if (typeOfTransport[1]) text2 = model.FindStringArg("trol_tex", string.Empty);
			if (typeOfTransport[2]) text2 = model.FindStringArg("bus_tex", string.Empty);
			if (typeOfTransport[1] && typeOfTransport[2]) text2 = model.FindStringArg("trol_bus_tex", string.Empty);
			if (string.IsNullOrEmpty(text)) return;
			if (string.IsNullOrEmpty(text2)) text2 = text;

			if (неЗагружаемКартинки)
			{
				if (text2 == text) return;
				for (int i = 0; i < _meshTextures.Length; i++)
					if (!string.IsNullOrEmpty(_meshTextureFilenames[i]) && _meshTextureFilenames[i].ToLower() == text.ToLower())
						LoadTexture(i, meshDir + text2);
				return;
			}

			// Кэш: если набор маршрутов и типы не менялись — выходим.
			int sig = ComputeRoutesSignature();
			if (sig == _cacheSignature
			    && _cacheTram == typeOfTransport[0]
			    && _cacheTrol == typeOfTransport[1]
			    && _cacheBus == typeOfTransport[2]
			    && _cacheName == название)
			{
				return;
			}

			int pages = Math.Max(1, (_маршруты.Length + 3) / 4);
            var array2 = new string[4 * pages];
            var array3 = new Route[4 * pages];
            // Номера и расписания идут в одном порядке. Для двух маршрутов
            // дублируем расписания на обороте, оставляя номера в верхнем ряду.
            for (int slot = 0; slot < array2.Length; slot++)
            {
                Route route = slot < _маршруты.Length ? _маршруты[slot] : null;
                array2[slot] = route == null ? "" : route.number ?? "";
                array3[slot] = route;
                if (slot % 4 >= 2 && _маршруты.Length <= slot / 4 * 4 + 2)
                    array3[slot] = array3[slot - 2];
            }

            var layout = model != null ? model.textLayout : null;

			int num9 = 0;
			int num10 = 0;
			while (num9 < _meshTextures.Length)
			{
				if (!string.Equals(_meshTextureFilenames[num9], meshDir + text, StringComparison.OrdinalIgnoreCase))
				{
					num10--;
				}
				else
				{
					using (Image image = new Bitmap(meshDir + text2))
					using (Graphics graphics = Graphics.FromImage(image))
					{
						// --- Название остановки ---
						if (layout != null && layout.loaded && layout.stopName != null)
						{
							using (var f = new Font(layout.stopNameFont, (float)layout.stopNameSize,
							                       layout.stopNameBold ? FontStyle.Bold : FontStyle.Regular))
								DrawCenteredString(graphics, название, f, _bBlack, (float)layout.stopName.x, (float)layout.stopName.y);
						}
						else
							DrawCenteredString(graphics, название, _fSmall, _bBlack, 187f, 30f);

						// --- Номера маршрутов ---
						if (layout != null && layout.loaded && layout.routeNum[0] != null)
						{
							using (var f = new Font(layout.routeNumFont, (float)layout.routeNumSize, FontStyle.Bold))
							{
								for (int q = 0; q < 4; q++)
									if (layout.routeNum[q] != null)
										DrawCenteredString(graphics, array2[num10 / 2 * 4 + q], f, _bBlack, (float)layout.routeNum[q].x, (float)layout.routeNum[q].y);
							}
						}
						else
						{
							DrawCenteredString(graphics, array2[num10 / 2 * 4],     _fRouteNum, _bBlack, 230f, 70f);
							DrawCenteredString(graphics, array2[num10 / 2 * 4 + 1], _fRouteNum, _bBlack, 310f, 70f);
							DrawCenteredString(graphics, array2[num10 / 2 * 4 + 2], _fRouteNum, _bBlack, 230f, 110f);
							DrawCenteredString(graphics, array2[num10 / 2 * 4 + 3], _fRouteNum, _bBlack, 310f, 110f);
						}

                        for (int num11 = 0; num11 < 2; num11++)
                        {
                            Route route = array3[num10 * 2 + num11];
                            if (route == null) continue;

                            // ★ ПРОВЕРКА: Рисуем ли расписание вообще?
                            bool showSchedule = (layout == null || !layout.loaded || layout.show_schedule);

                            if (showSchedule)
                            {
                                int num12 = 0;
                                for (int num13 = 0; num13 < _маршруты.Length; num13++)
                                    if (_маршруты[num13] == route) { num12 = num13; break; }
                                Расписание расписание = _расписания[num12];

                                int num14 = 0;
                                num14 += (int)Math.Ceiling((double)расписание.поРабочим.Length / 10.0);
                                if (!расписание.Ежедневное) num14 += (int)Math.Ceiling((double)расписание.поВыходным.Length / 10.0);

                                // Номер нужен и в расписании, и в режиме работы с интервалами.
                                DrawCenteredString(graphics, route.number, _fRouteNum2, _bBlack, 186 * num11 + 33.5f, 179f);
                                if (num14 <= 5)
                                {
                                    // Компактный режим — оставляем как было, только с защитой от пустых
                                    DrawCenteredString(graphics, Localization.Ui("Timetable", "Расписание", "Timetable"), _fTiny, _bBlack, 186 * num11 + 126.5f, 183f);
                                    if (!расписание.Ежедневное)
                                    {
                                        if (расписание.поВыходным.Length == 0)
                                            graphics.DrawString(Localization.Ui("WeekdaysOnly", "только по будн.", "weekdays only"), _fMicro, _bWorkday, 186 * num11 + 5, 209f);
                                        else if (расписание.поРабочим.Length != 0)
                                            graphics.DrawString(Localization.Ui("Weekdays", "по будн.", "weekdays"), _fMicro, _bWorkday, 186 * num11 + 5, 209f);
                                    }
                                    else graphics.DrawString(Localization.Ui("Daily", "ежедневно", "daily"), _fMicro, _bBlack, 186 * num11 + 5, 209f);

                                    for (int num15 = 0; num15 < расписание.поРабочим.Length; num15++)
                                        DrawCenteredString(graphics, расписание.StrПоРабочим(num15), _fMicro, _bBlack, 186 * num11 + 18 + 37 * (num15 / 10), 222 + 12 * (num15 % 10));

                                    if (расписание.Ежедневное || расписание.поВыходным.Length == 0) continue;

                                    if (расписание.поРабочим.Length == 0)
                                    {
                                        graphics.DrawString(Localization.Ui("WeekendsOnly", "только по вых.", "weekends only"), _fMicro, _bWeekend, 186 * num11 + 5, 209f);
                                        for (int num16 = 0; num16 < расписание.поВыходным.Length; num16++)
                                            DrawCenteredString(graphics, расписание.StrПоВыходным(num16), _fMicro, _bBlack, 186 * num11 + 18 + 37 * (num16 / 10), 222 + 12 * (num16 % 10));
                                        continue;
                                    }

                                    int num17 = 0;
                                    if (расписание.поРабочим.Length <= 20 && расписание.поВыходным.Length <= 20) num17 = 93;
                                    else
                                    {
                                        int num18 = (int)Math.Ceiling((double)расписание.поРабочим.Length / 10.0);
                                        if (num18 == 1 && расписание.поВыходным.Length <= 30) num18 = 2;
                                        num17 = 37 * num18;
                                    }
                                    graphics.DrawLine(_penBlack, 186 * num11 + num17 - 1, 209, 186 * num11 + num17 - 1, 341);
                                    graphics.DrawString(Localization.Ui("Weekends", "по вых.", "weekends"), _fMicro, _bWeekend, 186 * num11 + num17 + 5, 209f);
                                    for (int num19 = 0; num19 < расписание.поВыходным.Length; num19++)
                                        DrawCenteredString(graphics, расписание.StrПоВыходным(num19), _fMicro, _bBlack, 186 * num11 + num17 + 18 + 37 * (num19 / 10), 222 + 12 * (num19 % 10));
                                    continue;
                                }

                                // Полный режим Localization.Ui("ServiceHours", "Режим работы", "Service hours")
                                DrawCenteredString(graphics, Localization.Ui("ServiceHours", "Режим работы", "Service hours"), _fTiny, _bBlack, 186 * num11 + 126.5f, 183f);
                                graphics.DrawLine(_penBlack, 186 * num11 + 67, 209, 186 * num11 + 67, 341);
                                graphics.DrawLine(_penBlack, 186 * num11, 252, 186 * num11 + 184, 252);
                                graphics.DrawString(Localization.Ui("FirstService", "нач.движ.", "first trip"), _fMicro, _bBlack, 186 * num11, 225f);
                                graphics.DrawString(Localization.Ui("LastService", "оконч.движ.", "last trip"), _fMicro, _bBlack, 186 * num11, 237f);

                                // ★ Интервалы рисуем только если show_interval_mode true
                                if (layout == null || !layout.loaded || layout.show_interval_mode)
                                {
                                    graphics.DrawString("06:00-10:00", _fMicro, _bBlack, 186 * num11, 285f);
                                    graphics.DrawString("10:00-16:00", _fMicro, _bBlack, 186 * num11, 297f);
                                    graphics.DrawString("16:00-20:00", _fMicro, _bBlack, 186 * num11, 309f);
                                    graphics.DrawString("20:00-00:00", _fMicro, _bBlack, 186 * num11, 321f);
                                    DrawCenteredString(graphics, Localization.Ui("IntervalTop", "интервал", "service"), _fMicro, _bBlack, 186 * num11 + 126.5f, 253f);
                                    DrawCenteredString(graphics, Localization.Ui("IntervalBottom", "движения", "interval"), _fMicro, _bBlack, 186 * num11 + 126.5f, 265f);
                                }

                                if (!расписание.Ежедневное && расписание.поРабочим.Length != 0 && расписание.поВыходным.Length != 0)
                                {
                                    DrawCenteredString(graphics, Localization.Ui("Weekdays", "по будн.", "weekdays"), _fMicro, _bWorkday, 186 * num11 + 97, 209f);
                                    DrawCenteredString(graphics, расписание.StrПоРабочим(0), _fMicro, _bBlack, 186 * num11 + 97, 225f);
                                    DrawCenteredString(graphics, расписание.StrПоРабочим(расписание.поРабочим.Length - 1), _fMicro, _bBlack, 186 * num11 + 97, 237f);

                                    if (layout == null || !layout.loaded || layout.show_interval_mode)
                                    {
                                        DrawCenteredString(graphics, расписание.ИнтервалыПоРабочим(0), _fMicro, _bBlack, 186 * num11 + 97, 285f);
                                        DrawCenteredString(graphics, расписание.ИнтервалыПоРабочим(1), _fMicro, _bBlack, 186 * num11 + 97, 297f);
                                        DrawCenteredString(graphics, расписание.ИнтервалыПоРабочим(2), _fMicro, _bBlack, 186 * num11 + 97, 309f);
                                        DrawCenteredString(graphics, расписание.ИнтервалыПоРабочим(3), _fMicro, _bBlack, 186 * num11 + 97, 321f);
                                    }

                                    DrawCenteredString(graphics, Localization.Ui("Weekends", "по вых.", "weekends"), _fMicro, _bWeekend, 186 * num11 + 156, 209f);
                                    DrawCenteredString(graphics, расписание.StrПоВыходным(0), _fMicro, _bBlack, 186 * num11 + 156, 225f);
                                    DrawCenteredString(graphics, расписание.StrПоВыходным(расписание.поВыходным.Length - 1), _fMicro, _bBlack, 186 * num11 + 156, 237f);

                                    if (layout == null || !layout.loaded || layout.show_interval_mode)
                                    {
                                        DrawCenteredString(graphics, расписание.ИнтервалыПоВыходным(0), _fMicro, _bBlack, 186 * num11 + 156, 285f);
                                        DrawCenteredString(graphics, расписание.ИнтервалыПоВыходным(1), _fMicro, _bBlack, 186 * num11 + 156, 297f);
                                        DrawCenteredString(graphics, расписание.ИнтервалыПоВыходным(2), _fMicro, _bBlack, 186 * num11 + 156, 309f);
                                        DrawCenteredString(graphics, расписание.ИнтервалыПоВыходным(3), _fMicro, _bBlack, 186 * num11 + 156, 321f);
                                    }
                                }
                                else if (расписание.Ежедневное || расписание.поВыходным.Length == 0)
                                {
                                    DrawCenteredString(graphics, расписание.Ежедневное ? Localization.Ui("Daily", "ежедневно", "daily") : Localization.Ui("WeekdaysOnly", "только по будн.", "weekdays only"), _fMicro, _bBlack, 186 * num11 + 126.5f, 209f);
                                    if (расписание.поРабочим.Length > 0)
                                    {
                                        DrawCenteredString(graphics, расписание.StrПоРабочим(0), _fMicro, _bBlack, 186 * num11 + 126.5f, 225f);
                                        DrawCenteredString(graphics, расписание.StrПоРабочим(расписание.поРабочим.Length - 1), _fMicro, _bBlack, 186 * num11 + 126.5f, 237f);
                                    }

                                    if (layout == null || !layout.loaded || layout.show_interval_mode)
                                    {
                                        DrawCenteredString(graphics, расписание.ИнтервалыПоРабочим(0), _fMicro, _bBlack, 186 * num11 + 126.5f, 285f);
                                        DrawCenteredString(graphics, расписание.ИнтервалыПоРабочим(1), _fMicro, _bBlack, 186 * num11 + 126.5f, 297f);
                                        DrawCenteredString(graphics, расписание.ИнтервалыПоРабочим(2), _fMicro, _bBlack, 186 * num11 + 126.5f, 309f);
                                        DrawCenteredString(graphics, расписание.ИнтервалыПоРабочим(3), _fMicro, _bBlack, 186 * num11 + 126.5f, 321f);
                                    }
                                }
                                else
                                {
                                    DrawCenteredString(graphics, Localization.Ui("WeekendsOnly", "только по вых.", "weekends only"), _fMicro, _bWeekend, 186 * num11 + 126.5f, 209f);
                                    DrawCenteredString(graphics, расписание.StrПоВыходным(0), _fMicro, _bBlack, 186 * num11 + 126.5f, 225f);
                                    DrawCenteredString(graphics, расписание.StrПоВыходным(расписание.поВыходным.Length - 1), _fMicro, _bBlack, 186 * num11 + 126.5f, 237f);

                                    if (layout == null || !layout.loaded || layout.show_interval_mode)
                                    {
                                        DrawCenteredString(graphics, расписание.ИнтервалыПоВыходным(0), _fMicro, _bBlack, 186 * num11 + 126.5f, 285f);
                                        DrawCenteredString(graphics, расписание.ИнтервалыПоВыходным(1), _fMicro, _bBlack, 186 * num11 + 126.5f, 297f);
                                        DrawCenteredString(graphics, расписание.ИнтервалыПоВыходным(2), _fMicro, _bBlack, 186 * num11 + 126.5f, 309f);
                                        DrawCenteredString(graphics, расписание.ИнтервалыПоВыходным(3), _fMicro, _bBlack, 186 * num11 + 126.5f, 321f);
                                    }
                                }
                            } // Конец if (showSchedule)
                        }

                        using (Stream stream = new MemoryStream())
						{
							image.Save(stream, ImageFormat.Bmp);
							stream.Seek(0L, SeekOrigin.Begin);
							LoadTextureFromStream(num9, stream);
						}
					}
				}
				num9++;
				num10 = (num10 + 1) % (pages * 2);
			}
			_cacheSignature = sig;
			_cacheTram = typeOfTransport[0];
			_cacheTrol = typeOfTransport[1];
			_cacheBus = typeOfTransport[2];
			_cacheName = название;
		}

        /// <summary>
        /// Старая версия — на случай, если вызывается из кода без индекса.
        /// Пробегает по всем маршрутам, что дорого на больших картах.
        /// </summary>
        public void ОбновитьМаршруты(Route[] всеМаршруты)
        {
            ОбновитьМаршруты(всеМаршруты, null);
        }

        /// <summary>
        /// Основная версия с индексом: если передан routesByRoad,
        /// просматриваются только те маршруты, чьи трипы реально проходят
        /// через base.road. Это O(1) вместо O(R) на каждой остановке.
        /// </summary>
        public void ОбновитьМаршруты(Route[] всеМаршруты,
                                     Dictionary<Road, List<Route>> routesByRoad)
        {
            // ─── 1. Собираем маршруты, подходящие под эту остановку ───
            List<Route> candidates = null;

            if (routesByRoad != null
                && base.road != null
                && routesByRoad.ContainsKey(base.road))
            {
                candidates = routesByRoad[base.road];
            }

            List<Route> list = new List<Route>();

            if (candidates != null)
            {
                // ★ Быстрый путь: просматриваем только маршруты этой дороги.
                for (int i = 0; i < candidates.Count; i++)
                {
                    Route route = candidates[i];
                    if (route == null) continue;
                    if (!typeOfTransport[route.typeOfTransport]) continue;

                    for (int t = 0; t < route.trips.Count; t++)
                    {
                        Trip trip2 = route.trips[t];
                        if (trip2 == null) continue;
                        if (ПутьПодходит(trip2.pathes)) { list.Add(route); break; }
                    }
                }
            }
            else
            {
                // ★ Fallback: индекс не передан — проходим по всем.
                for (int i = 0; i < всеМаршруты.Length; i++)
                {
                    Route route = всеМаршруты[i];
                    if (route == null) continue;
                    if (!typeOfTransport[route.typeOfTransport]) continue;

                    for (int t = 0; t < route.trips.Count; t++)
                    {
                        Trip trip2 = route.trips[t];
                        if (trip2 == null) continue;
                        if (ПутьПодходит(trip2.pathes)) { list.Add(route); break; }
                    }
                }
            }

            _маршруты = list.ToArray();

            // ─── 2. Для каждого маршрута собираем расписание по этой остановке ───
            _расписания = new Расписание[_маршруты.Length];

            for (int j = 0; j < _маршруты.Length; j++)
            {
                _расписания[j] = new Расписание();

                List<int> list2 = new List<int>();   // по рабочим
                List<int> list3 = new List<int>();   // по выходным

                Order[] orders = _маршруты[j].orders;
                for (int oi = 0; oi < orders.Length; oi++)
                {
                    Order order = orders[oi];
                    if (order == null) continue;

                    Trip[] рейсы = order.рейсы;
                    if (рейсы == null) continue;

                    for (int ti = 0; ti < рейсы.Length; ti++)
                    {
                        Trip trip = рейсы[ti];
                        if (trip == null) continue;
                        if (trip.pathes == null || trip.pathes.Length == 0) continue;

                        Road[] array = trip.pathes;

                        // ★ ВАЖНО: маршрут по парку — обрезаем путь до inParkIndex.
                        if (trip.inPark)
                        {
                            int cut = trip.inParkIndex;
                            if (cut < 0) cut = 0;
                            if (cut > trip.pathes.Length) cut = trip.pathes.Length;
                            array = new Road[cut];
                            for (int l = 0; l < cut; l++) array[l] = trip.pathes[l];
                        }

                        if (!ПутьПодходит(array)) continue;

                        double num = 0.0;
                        for (int ri = 0; ri < array.Length; ri++)
                        {
                            if (array[ri] != null) num += array[ri].Длина;
                        }

                        double num2 = 0.0;
                        for (int n = 0; n < array.Length - 1; n++)
                        {
                            if (array[n] == null) continue;
                            if (array[n] == base.road)
                            {
                                double denom = (num > 0.0) ? num : 1.0;
                                int item = (int)(trip.время_отправления
                                               + (trip.время_прибытия - trip.время_отправления)
                                                 * (num2 + distance) / denom);
                                if (order.поРабочим) list2.Add(item);
                                if (order.поВыходным) list3.Add(item);
                            }
                            num2 += array[n].Длина;
                        }
                    }
                }

                list2.Sort();
                list3.Sort();
                _расписания[j].поРабочим = list2.ToArray();
                _расписания[j].поВыходным = list3.ToArray();
            }

            // Сбрасываем кэш картинки, чтобы перерисовать расписание.
            _cacheSignature = int.MinValue;
        }

        public bool ПутьПодходит(Road[] arrayПуть)
        {
            if (arrayПуть == null || arrayПуть.Length == 0) return false;

            // Быстрая проверка: есть ли наша дорога в пути
            int ownIdx = -1;
            for (int i = 0; i < arrayПуть.Length; i++)
            {
                if (arrayПуть[i] == base.road) { ownIdx = i; break; }
            }
            if (ownIdx < 0) return false;

            if (частьПути.Length == 0) return true;

            if (частьПути.Length == 1)
            {
                for (int i = 0; i < arrayПуть.Length; i++)
                    if (arrayПуть[i] == частьПути[0]) return true;
                return false;
            }

            // Подпоследовательность частьПути в arrayПуть
            int need = частьПути.Length;
            for (int start = 0; start <= arrayПуть.Length - need; start++)
            {
                if (arrayПуть[start] != частьПути[0]) continue;
                bool ok = true;
                for (int k = 1; k < need; k++)
                {
                    if (arrayПуть[start + k] != частьПути[k]) { ok = false; break; }
                }
                if (ok) return true;
            }
            return false;
        }

        public int CompareTo(Stop stop)
		{
			if (stop == null) return 1;
			if (ReferenceEquals(this, stop)) return 0;
			if (stop.road == base.road) return distance.CompareTo(stop.distance);
			int h1 = base.road != null
				? System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(base.road) : 0;
			int h2 = stop.road != null
				? System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(stop.road) : 0;
			return h1.CompareTo(h2);
		}
	}
}
