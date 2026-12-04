using System;
using Horse.Core;
using Horse.Gameplay.Story.Eye;
using UnityEngine;

namespace Horse.Gameplay.Story
{
    /// <summary>
    /// Глаз в кампании: EyeDirector на каждом сюжетном забеге и финальный забег Главы VI.
    /// Финал: Глаз стартует со всей памятью кампании; 5 удачных обманов разбивают линзу → дуэль Алиби;
    /// линза выдержала → финал «Идеальный бросок» (EndingResolver.EyeBossLostFlag).
    /// </summary>
    public sealed partial class CampaignDirector
    {
        /// <summary>Флаг StoryState: линза разбита, финальный забег пройден, дальше дуэль Алиби.</summary>
        public const string FinalEyeWonFlag = "eye_boss.won";
        public const string FinalEyeChapterId = "chapter6";

        /// <summary>Финальный забег начался (true) / закончился победой игрока (true) или Глаза (false).</summary>
        public event Action OnFinalEyeRunStarted;
        public event Action<bool> OnFinalEyeRunFinished;

        public EyeDirector EyeView => _eye;
        public StoryRunScreen BoardRunView => _fallbackRunScreen;
        public bool IsFinalEyeRunActive => _finalEyeRunActive;

        private EyeDirector _eye;
        private bool _finalEyeRunActive;
        private StoryNodeView _finalEyeView;

        private void InitializeEye()
        {
            _eye = GetOrAdd<EyeDirector>();
            _eye.Configure(persistToDisk);
            _eye.LensShattered += HandleEyeLensShattered;
            _fallbackRunScreen.SessionStarted += AttachEye;
            if (_horseGame != null) _horseGame.StorySessionStarted += AttachEye;
        }

        private void ReleaseEye()
        {
            if (_eye != null) _eye.LensShattered -= HandleEyeLensShattered;
            if (_fallbackRunScreen != null) _fallbackRunScreen.SessionStarted -= AttachEye;
            if (_horseGame != null) _horseGame.StorySessionStarted -= AttachEye;
        }

        private void AttachEye(GameSession session)
        {
            if (_eye == null || session == null) return;
            string chapterId = CurrentChapter != null ? CurrentChapter.ChapterId : State.CurrentChapterId;
            _eye.Attach(session, State, chapterId, boss: _finalEyeRunActive);
        }

        /// <summary>
        /// Дуэль Алиби в Главе VI открывается только после финального забега. Возвращает true, если поток
        /// забрал финальный забег (или финал «Идеальный бросок» после проигрыша).
        /// </summary>
        private bool TryStartFinalEyeRun(StoryNodeView view)
        {
            string chapterId = view.Chapter != null ? view.Chapter.ChapterId : State.CurrentChapterId;
            if (!string.Equals(chapterId, FinalEyeChapterId, StringComparison.OrdinalIgnoreCase)) return false;
            if (State.HasFlag(FinalEyeWonFlag)) return false;

            if (State.HasFlag(EndingResolver.EyeBossLostFlag))
            {
                // Сохранение после проигрыша: Глаз уже победил, остаётся его финал.
                ShowEndingSlides(EndingResolver.Resolve(State));
                return true;
            }

            _mechanicBusy = true;
            _finalEyeRunActive = true;
            _finalEyeView = view;
            _pendingResumeChapterId = chapterId;
            _pendingResumeNodeId = string.Empty;
            _storyScreen.Hide();
            Save();

            OnFinalEyeRunStarted?.Invoke();
            _fallbackRunScreen.SetChapterName("ГЛАВА VI · ПОСЛЕДНИЙ БРОСОК");
            _fallbackRunScreen.OpenFinal(State, _eye.Memory.Profile.Clone());
            return true;
        }

        private void HandleEyeLensShattered()
        {
            if (_finalEyeRunActive) _fallbackRunScreen.EndRun();
        }

        /// <summary>Итог финального забега. Возвращает true, если забег был финальным.</summary>
        private bool TryCompleteFinalEyeRun(RunSummary summary)
        {
            if (!_finalEyeRunActive) return false;
            _finalEyeRunActive = false;
            _mechanicBusy = false;

            bool won = _eye != null && _eye.Lens.IsShattered;
            State.RecordRun(summary);
            ReconcileCaptureWard();
            State.SetFlag(won ? FinalEyeWonFlag : EndingResolver.EyeBossLostFlag, true);
            Save();
            OnRunRecorded?.Invoke(summary);
            OnFinalEyeRunFinished?.Invoke(won);

            StoryNodeView view = _finalEyeView;
            _finalEyeView = null;
            if (won && view != null)
            {
                OpenAlibiMechanic(view);
                return true;
            }
            if (won)
            {
                OpenChapterImmediate(FinalEyeChapterId, State.CurrentNodeId);
                return true;
            }
            ShowEndingSlides(EndingResolver.Resolve(State));
            return true;
        }
    }
}
