using Common;
using Engine;
using System;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;

namespace Trancity
{
    public class ThreadPoolTest
    {
        private static Game _game;
        private static bool sound_flag = false;

        // ★ AutoResetEvent вместо Mutex.
        private static readonly AutoResetEvent _mainToRender = new AutoResetEvent(false);
        private static readonly AutoResetEvent _renderToMain = new AutoResetEvent(true);

        private static volatile bool _running = false;

        // ★ Счётчики для диагностики.
        private static volatile int _updatesThisSec = 0;
        private static volatile int _rendersThisSec = 0;

        // ★ Накопители времени за секунду (в миллисекундах).
        //   Инкрементируются в MainThread/RenderThread, читаются
        //   и обнуляются в MaybeLogStats.
        private static int _updateMsAccum = 0;
        private static int _renderMsAccum = 0;

        private static int _lastStatsTick = 0;
        private static int _statsEnabled = 0;


        private static int _inputMsAccum = 0;
        private static int _waitMsAccum = 0;



        // ★ Общий стопwatch. Не переиспользуется между потоками,
        //   только внутри каждого из них, поэтому гонок нет.


        private static readonly Stopwatch _swUpdate = new Stopwatch();
        private static readonly Stopwatch _swRender = new Stopwatch();

        public static bool IsMultiThreaded { get { return _running; } }

        public static void SetStatsEnabled(bool enabled)
        {
            _statsEnabled = enabled ? 1 : 0;
        }

        public static void RunGameProcess(Game game, bool sound)
        {
            var mainDone = new ManualResetEvent(false);
            var renderDone = new ManualResetEvent(false);

            _game = game;
            sound_flag = sound;
            _running = true;

            _renderToMain.Set();
            _mainToRender.Reset();

            _updatesThisSec = 0;
            _rendersThisSec = 0;
            _updateMsAccum = 0;
            _renderMsAccum = 0;
            _lastStatsTick = Environment.TickCount;

            ThreadPool.QueueUserWorkItem(MainThread, mainDone);
            ThreadPool.QueueUserWorkItem(RenderThread, renderDone);

            mainDone.WaitOne();
            renderDone.WaitOne();

            MyDirectInput.Free();
        }

        public static void RequestStop()
        {
            _running = false;
            try { _mainToRender.Set(); } catch { }
            try { _renderToMain.Set(); } catch { }
        }

        private static void MainThread(object arg)
        {
            try
            {
                try
                {
                    if (!MyDirectInput.Initialize(MainForm.instance,
                        !MainForm.instance.настройки.nonExclusiveKeyboard,
                        !MainForm.instance.настройки.nonExclusiveMouse))
                    {
                        Logger.Log("ThreadPoolTest", "DirectInput.Initialize returned false");
                        ((ManualResetEvent)arg).Set();
                        return;
                    }

                    bool acquired = false;
                    for (int attempt = 0; attempt < 10 && !acquired; attempt++)
                    {
                        try { MyDirectInput.Acquire(); acquired = true; }
                        catch (Exception ex) { Logger.Log("ThreadPoolTest", "Acquire try: " + ex.Message); }

                        if (!acquired)
                        {
                            Logger.Log("ThreadPoolTest",
                                "Acquire attempt " + (attempt + 1) + " failed, retrying...");
                            Thread.Sleep(100);
                        }
                    }
                    Logger.Log("ThreadPoolTest", acquired
                        ? "DirectInput.Acquire OK"
                        : "DirectInput.Acquire FAILED");
                }
                catch (Exception ex)
                {
                    Logger.Log("ThreadPoolTest", "DirectInput init fail: " + ex.Message);
                    ((ManualResetEvent)arg).Set();
                    return;
                }

                while (_running)
                {
                    if (MainForm.instance.PauseInBackground(_game.мир, false))
                    {
                        Thread.Sleep(32);
                        continue;
                    }
                    if (!MyDirectInput.Process() && MyDirectInput.alt_f4)
                        break;

                    // ══════════════════════════════════════════════════════
                    //  ★ ЗАМЕР UPDATE-ФАЗЫ.
                    //     Сюда входит: Input, обновление мира, звук,
                    //     сетевая логика (RenderMain).
                    // ══════════════════════════════════════════════════════
                    _swUpdate.Reset();
                    _swUpdate.Start();

                    _game.Process_Input();

                    if (_game.активна)
                        _game.мир.Обновить(_game.игроки);
                    else
                        _game.мир.Обновить_время();

                    if (sound_flag || Common.MyXAudio2.Device != null)
                        _game.мир.UpdateSound(_game.игроки, _game.активна);

                    _game.RenderMain();

                    _swUpdate.Stop();
                    int updateMs = (int)_swUpdate.ElapsedMilliseconds;
                    if (updateMs > 1000) updateMs = 1000;  // защита от мусора
                    _updateMsAccum += updateMs;
                    _updatesThisSec++;

                    MaybeLogStats();

                    // ★ Диагностика долгих кадров.
                    int totalMs = updateMs; // + inputMs + waitMs + ...
                                            // Пока только update — но этого хватит, чтобы увидеть пики.
                    if (updateMs > 30)
                    {
                        Logger.Log("SlowFrame",
                            "update took " + updateMs + "ms; " +
                            "tick=" + Environment.TickCount);
                    }

                    if (!_renderToMain.WaitOne(30000))
                    {
                        Logger.Log("ThreadPoolTest", "main: render unresponsive >30s");
                        if (!_running) break;
                        continue;
                    }
                    if (!_running) break;

                    _mainToRender.Set();
                }
            }
            catch (Exception ex)
            {
                Logger.LogException(ex, "MainThread");
                MessageBox.Show(
                    "Unhandled exception of type " + ex.GetType() + "\n" + ex +
                    "\n\nПожалуйста, сообщите создателю игры об этой ошибке.",
                    "Trancity", MessageBoxButtons.OK, MessageBoxIcon.Hand);
            }

            _running = false;
            try { _mainToRender.Set(); } catch { }
            ((ManualResetEvent)arg).Set();
        }

        private static void RenderThread(object arg)
        {
            
            try
            {
                while (_running)
                {
                    if (!_mainToRender.WaitOne(30000))
                    {
                        if (!_running) break;
                        Logger.Log("ThreadPoolTest", "render: main unresponsive >30s");
                        continue;
                    }

                    if (!_running) break;

                    _swRender.Reset();
                    _swRender.Start();

                    _game.RenderThread();       // ← только это

                    _swRender.Stop();
                    int renderMs = (int)_swRender.ElapsedMilliseconds;
                    if (renderMs > 1000) renderMs = 1000;
                    _renderMsAccum += renderMs;
                    _rendersThisSec++;

                    MaybeLogStats();

                    if (renderMs > 100)
                    {
                        Logger.Log("SlowFrame",
                            "render took " + renderMs + "ms; " +
                            "tick=" + Environment.TickCount);
                    }
                    _renderToMain.Set();
                }
            }
            catch (Exception ex)
            {
                Logger.LogException(ex, "RenderThread");
                MessageBox.Show(
    "Unhandled exception of type " + ex.GetType() + "\n" + ex +
    "\n\nПожалуйста, сообщите создателю игры об этой ошибке.",
    "Trancity", MessageBoxButtons.OK, MessageBoxIcon.Hand);
            }
            ((ManualResetEvent)arg).Set();
        }

        private static void MaybeLogStats()
        {
            if (_statsEnabled == 0) return;
            int now = Environment.TickCount;
            if (now - _lastStatsTick < 1000) return;

            int updates = _updatesThisSec;
            int renders = _rendersThisSec;
            int avgIn = updates > 0 ? _inputMsAccum / updates : 0;
            int avgUpd = updates > 0 ? _updateMsAccum / updates : 0;
            int avgWait = updates > 0 ? _waitMsAccum / updates : 0;
            int avgRen = renders > 0 ? _renderMsAccum / renders : 0;

            Logger.Log("ThreadPoolTest.Stats",
                "updates/sec=" + updates +
                " renders/sec=" + renders +
                " input_ms=" + avgIn +
                " update_ms=" + avgUpd +
                " wait_ms=" + avgWait +
                " render_ms=" + avgRen);

            Logger.Log("ThreadPoolTest.Stats",
    "updates/sec=" + updates +
    " renders/sec=" + renders +
    " update_ms=" + avgUpd +
    " render_ms=" + avgRen +
    " draws=" + MeshObject.Stat_DrawCalls +
    " tex_sw=" + MeshObject.Stat_TextureSwitches +
    " mat_sw=" + MeshObject.Stat_MaterialSwitches +
    " mesh_sw=" + MeshObject.Stat_MeshSwitches);

            _lastStatsTick = now;
            _updatesThisSec = 0;
            _rendersThisSec = 0;
            _inputMsAccum = 0;
            _updateMsAccum = 0;
            _waitMsAccum = 0;
            _renderMsAccum = 0;
        }
    }
}