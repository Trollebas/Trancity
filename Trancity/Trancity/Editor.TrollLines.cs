using Common;
using Engine;
using System;
using System.Collections.Generic;

namespace Trancity
{
	public partial class Editor
	{
        /// <summary>
        /// Снимок флагов обесточенности КС. Восстанавливается при Undo/Redo,
        /// чтобы отмена/повтор добавления проводов не оставляла чужие флаги
        /// в изменённом состоянии.
        /// </summary>
        private sealed class WireFlagsSnapshot
        {
            private readonly System.Collections.Generic.List<Контактный_провод> _wires
                = new System.Collections.Generic.List<Контактный_провод>();
            private readonly System.Collections.Generic.List<bool> _flags
                = new System.Collections.Generic.List<bool>();

            public void Add(Контактный_провод w)
            {
                if (w == null) return;
                _wires.Add(w);
                _flags.Add(w.обесточенный);
            }

            public void Restore()
            {
                for (int i = 0; i < _wires.Count; i++)
                    if (_wires[i] != null) _wires[i].обесточенный = _flags[i];
            }
        }

        private WireFlagsSnapshot CaptureWireFlags(Контактный_провод[] extra)
        {
            var s = new WireFlagsSnapshot();
            if (мир != null)
            {
                var tw = мир.контактныеПровода;
                if (tw != null) for (int i = 0; i < tw.Length; i++) s.Add(tw[i]);
                var tr = мир.контактныеПровода2;
                if (tr != null) for (int i = 0; i < tr.Length; i++) s.Add(tr[i]);
            }
            if (extra != null)
                for (int i = 0; i < extra.Length; i++) s.Add(extra[i]);
            return s;
        }

        //  Временный снимок "до" на время коммита провода.
        //   Заполняется прямо перед изменением флагов, потребляется в DoPendingAction.
        private WireFlagsSnapshot _wireFlagsBeforeCommit;

        public Контактный_провод[] ближайшие_провода
		{
			get
			{
				DoublePoint doublePoint = cursor_pos;
				List<Контактный_провод> list = new List<Контактный_провод>();
				List<int> list2 = new List<int>();
				for (int i = 0; i < мир.контактныеПровода.Length; i++)
				{
					Контактный_провод контактный_провод = мир.контактныеПровода[i];
					DoublePoint doublePoint2 = (doublePoint - контактный_провод.начало) / (контактный_провод.конец - контактный_провод.начало);
					if (doublePoint2.x >= 0.0 && doublePoint2.x < 1.0 && Math.Abs(контактный_провод.длина * doublePoint2.y) < 0.5)
					{
						list.Add(контактный_провод);
						list2.Add(i);
					}
				}
				if (list.Count == 2 && list2[0] / 2 == list2[1] / 2 && list[0].правый != list[1].правый)
				{
					return list.ToArray();
				}
				return null;
			}
		}

		public Трамвайный_контактный_провод ближайший_провод
		{
			get
			{
				DoublePoint doublePoint = cursor_pos;
				for (int i = 0; i < мир.контактныеПровода2.Length; i++)
				{
					Трамвайный_контактный_провод трамвайный_контактный_провод = мир.контактныеПровода2[i];
					DoublePoint doublePoint2 = (doublePoint - трамвайный_контактный_провод.начало) / (трамвайный_контактный_провод.конец - трамвайный_контактный_провод.начало);
					if (doublePoint2.x >= 0.0 && doublePoint2.x < 1.0 && Math.Abs(трамвайный_контактный_провод.длина * doublePoint2.y) < 0.5)
					{
						return трамвайный_контактный_провод;
					}
				}
				return null;
			}
		}

		private void ОбновитьРаскрашенныеПровода()
		{
            if (мир == null) return;
            Контактный_провод[] контактныеПровода;
			Трамвайный_контактный_провод[] контактныеПровода2;
			if (раскрашены_провода)
			{
				контактныеПровода = мир.контактныеПровода;
				for (int i = 0; i < контактныеПровода.Length; i++)
				{
					контактныеПровода[i].color = 0;
				}
				контактныеПровода2 = мир.контактныеПровода2;
				for (int i = 0; i < контактныеПровода2.Length; i++)
				{
					контактныеПровода2[i].color = 0;
				}
				раскрашены_провода = false;
			}
			if (!Troll_lines_Button.Pushed)
			{
				return;
			}
			контактныеПровода = мир.контактныеПровода;
			foreach (Контактный_провод контактный_провод in контактныеПровода)
			{
                контактный_провод.color = 0xF2B65C; // оранжевый цвет кс при редактировании
                if (контактный_провод.обесточенный)
				{
					контактный_провод.color = 16711680;
				}
			}
			контактныеПровода2 = мир.контактныеПровода2;
			foreach (Трамвайный_контактный_провод трамвайный_контактный_провод in контактныеПровода2)
			{
                трамвайный_контактный_провод.color = 0xF2B65C; // оранжевый цвет кс при редактировании
                if (трамвайный_контактный_провод.обесточенный)
				{
					трамвайный_контактный_провод.color = 16711680;
				}
			}
			раскрашены_провода = true;
		}
	}
}