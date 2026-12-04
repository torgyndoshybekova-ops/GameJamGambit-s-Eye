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
        private string _finalEyeResumeNode;
        private Canvas _eyeDefeatCanvas;
        internal bool IsEyeDefeatVisible => _eyeDefeatCanvas != null && _eyeDefeatCanvas.gameObject.activeSelf;

        private void InitializeEye()
        {
            _eye = GetOrAdd<EyeDirector>();
            _eye.Configure(persistToDisk);
            _eye.LensShattered += HandleEyeLensShattered;
            _fallbackRunScreen.SessionStarted += AttachEye;
            _auctionScreen.BidResolved += SpeakAuctionResult;
            _alibiScreen.AnswerResolved += SpeakAlibiResult;
            if (_horseGame != null) _horseGame.StorySessionStarted += AttachEye;
        }

        private void ReleaseEye()
        {
            if (_eye != null) _eye.LensShattered -= HandleEyeLensShattered;
            if (_fallbackRunScreen != null) _fallbackRunScreen.SessionStarted -= AttachEye;
            if (_horseGame != null) _horseGame.StorySessionStarted -= AttachEye;
            if (_auctionScreen != null) _auctionScreen.BidResolved -= SpeakAuctionResult;
            if (_alibiScreen != null) _alibiScreen.AnswerResolved -= SpeakAlibiResult;
        }

        private void AttachEye(GameSession session)
        {
            if (_eye == null || session == null) return;
            string chapterId = CurrentChapter != null ? CurrentChapter.ChapterId : State.CurrentChapterId;
            _eye.Attach(session, State, chapterId, boss: _finalEyeRunActive, worldEye: _fallbackRunScreen.EyeFor(session));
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

            _finalEyeResumeNode = view.Node.Id;
            StartFinalEyeRun();
            return true;
        }

        private void StartFinalEyeRun()
        {
            HideEyeDefeat();
            _mechanicBusy = true;
            _finalEyeRunActive = true;
            IsAwaitingBoardRun = true;
            _pendingResumeChapterId = FinalEyeChapterId;
            _pendingResumeNodeId = _finalEyeResumeNode;
            _storyScreen.Hide();
            Save();

            OnFinalEyeRunStarted?.Invoke();
            _fallbackRunScreen.SetChapterName("ГЛАВА VI · ПОСЛЕДНИЙ БРОСОК");
            _fallbackRunScreen.OpenFinal(State, _eye.Memory.Profile.Clone());
        }

        /// <summary>Автопроход: нажать «Принять» на экране «Линза выдержала».</summary>
        internal void AcceptEyeDefeatForWalk() => AcceptEyeDefeat();

        private void ShowEyeDefeat()
        {
            _mechanicBusy = true;
            if (_eyeDefeatCanvas == null)
            {
                var frame = MechanicsUi.Frame(transform, "EyeDefeat", out _eyeDefeatCanvas);
                MechanicsUi.Label(frame, "Линза выдержала", .07f, .67f, .86f, .15f, 28);
                MechanicsUi.Label(frame, "Начать бой заново или принять исход Глаза?", .07f, .46f, .86f, .14f);
                MechanicsUi.Button(frame, "Повторить бой", .07f, .20f, .40f, .12f, StartFinalEyeRun);
                MechanicsUi.Button(frame, "Принять", .53f, .20f, .40f, .12f, AcceptEyeDefeat);
            }
            _eyeDefeatCanvas.gameObject.SetActive(true);
        }

        private void HideEyeDefeat()
        {
            if (_eyeDefeatCanvas != null) _eyeDefeatCanvas.gameObject.SetActive(false);
        }

        private void AcceptEyeDefeat()
        {
            if (!IsEyeDefeatVisible) return;
            HideEyeDefeat();
            _mechanicBusy = false;
            State.SetFlag(EndingResolver.EyeBossLostFlag);
            Save();
            if (CurrentChapter?.GetNode("ending.perfect_roll") != null)
                OpenChapterImmediate(FinalEyeChapterId, "ending.perfect_roll");
            else ShowEndingSlides(EndingResolver.Resolve(State));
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
            IsAwaitingBoardRun = false;
            _mechanicBusy = false;

            bool won = _eye != null && _eye.Lens.IsShattered;
            State.RecordRun(summary);
            ReconcileCaptureWard();
            if (won) State.SetFlag(FinalEyeWonFlag);
            Save();
            OnRunRecorded?.Invoke(summary);
            OnFinalEyeRunFinished?.Invoke(won);

            if (won) OpenChapterImmediate(FinalEyeChapterId, _finalEyeResumeNode);
            else ShowEyeDefeat();
            return true;
        }

        private void SpeakAuctionResult(AuctionBidResult result) =>
            _eye.Speak(result.Won ? EyeTrigger.AuctionLostToPlayer : EyeTrigger.AuctionPredicted, State, State.CurrentChapterId, number: result.PlayerBid);

        private void SpeakAlibiResult(AlibiAnswer answer)
        {
            if (answer == AlibiAnswer.Contradiction)
                _eye.Speak(EyeTrigger.AlibiContradiction, State, State.CurrentChapterId);
            else if (answer == AlibiAnswer.WrongCard || answer == AlibiAnswer.Pressure)
                _eye.Speak(EyeTrigger.AlibiWrong, State, State.CurrentChapterId);
        }
    }
}
