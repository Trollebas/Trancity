using Common;
using Engine;
using System;

namespace Trancity
{
	public partial class Editor
	{
		// Завершённое действие сразу попадает в историю. Для операций, которым
		// ещё нужна точка на карте, используется RegisterPendingAction.
		private void DoRegisterAction(EditorAction action)
		{
			if (action == null)
			{
				throw new ArgumentNullException("action", "IEditorAction can not be null");
			}
			action.Parent = this;
			_undoStack.Push(action);
			_redoStack.Clear();
			action.Do();
			UpdateUndoRedoState();
		}

		private void UpdateUndoRedoState()
		{
			Undo_Item.Enabled = _undoStack.Count > 0;
			Redo_Item.Enabled = _redoStack.Count > 0;
		}

        private void UndoAction()
        {
            if (_undoStack.Count == 0) return;
            EditorAction editorAction = _undoStack.Pop();
            _redoStack.Push(editorAction);
            try
            {
                editorAction.Undo();
            }
            catch (Exception ex)
            {
                Logger.Log("Editor.UndoAction", "Undo failed: " + ex);
            }

            // ★ Перекрашиваем провода, чтобы флаги обесточенности сразу
            //   отражались визуально. Метод сам выходит, если режим проводов
            //   сейчас не активен.
            try { ОбновитьРаскрашенныеПровода(); } catch { }
            try { ОбновитьРаскрашенныеСплайны(); } catch { }

            UpdateUndoRedoState();
        }

        private void RedoAction()
        {
            if (_redoStack.Count == 0) return;
            EditorAction editorAction = _redoStack.Pop();
            _undoStack.Push(editorAction);
            try
            {
                editorAction.Do();
            }
            catch (Exception ex)
            {
                Logger.Log("Editor.RedoAction", "Redo failed: " + ex);
            }

            // ★ Симметрично — после Redo.
            try { ОбновитьРаскрашенныеПровода(); } catch { }
            try { ОбновитьРаскрашенныеСплайны(); } catch { }

            UpdateUndoRedoState();
        }

        // doNow означает, что предварительный результат уже нужен на карте.
        // До подтверждения действие хранится отдельно от истории. DoPendingAction
        // добавляет его в историю без повторного Do, а ClearPendingAction откатывает
        // только применённый результат. Так отмена размещения сохраняет стек повтора.
        private void RegisterPendingAction(EditorAction action, bool doNow = false)
		{
			if (_pendingAction != null)
			{
				throw new InvalidOperationException("Pending action is not null");
			}
			if (action == null)
			{
				throw new ArgumentNullException("action", "IEditorAction can not be null");
			}
			action.Parent = this;
			if (doNow)
			{
				action.Do();
			}
			_pendingAction = action;
			_pendingActionApplied = doNow;
		}

		private void DoPendingAction()
		{
			if (_pendingAction == null)
			{
				throw new InvalidOperationException("Pending action is null");
			}
			_undoStack.Push(_pendingAction);
			_redoStack.Clear();
			if (!_pendingActionApplied)
			{
				_pendingAction.Do();
			}
			_pendingAction = null;
			UpdateUndoRedoState();
		}

		private void ClearPendingAction()
		{
			if (_pendingAction == null)
			{
				throw new InvalidOperationException("Pending action is null");
			}
			if (_pendingActionApplied)
			{
				_pendingAction.Undo();
			}
			_pendingAction = null;
		}

		private void Undo_Item_Click(object sender, EventArgs e)
		{
			UndoAction();
			UpdateUndoRedoState();
		}

		private void Redo_Item_Click(object sender, EventArgs e)
		{
			RedoAction();
			UpdateUndoRedoState();
		}
	}
}