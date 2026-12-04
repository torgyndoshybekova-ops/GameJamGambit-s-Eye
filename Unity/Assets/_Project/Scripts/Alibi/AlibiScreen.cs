using System;
using System.Collections.Generic;
using Horse.Core;
using Horse.Gameplay.Story;
using UnityEngine;
using UnityEngine.UI;

namespace Horse.Gameplay.Alibi
{
    public readonly struct AlibiScreenContext
    {
        public StoryState State { get; }
        public string ClaimsJson { get; }

        public AlibiScreenContext(StoryState state, string claimsJson)
        {
            State = state ?? throw new ArgumentNullException(nameof(state));
            ClaimsJson = claimsJson ?? throw new ArgumentNullException(nameof(claimsJson));
        }
    }

    public readonly struct AlibiScreenResult
    {
        public int AnsweredClaims { get; }
        public int Mistakes { get; }
        public bool WitnessUnlocked { get; }

        internal AlibiScreenResult(int answeredClaims, int mistakes, bool witnessUnlocked)
        {
            AnsweredClaims = answeredClaims;
            Mistakes = mistakes;
            WitnessUnlocked = witnessUnlocked;
        }
    }

    public sealed class AlibiScreen : MonoBehaviour
    {
        public event Action StateChanged;
        public event Action Finished;
        public event Action<AlibiScreenResult> Closed;
        public event Action<AlibiAnswer> AnswerResolved;
        public AlibiDuel Duel { get; private set; }
        public bool IsOpen => canvas != null && canvas.gameObject.activeSelf;
        Canvas canvas;
        RectTransform frame;
        Text claim, status, feedback;
        readonly List<GameObject> cardButtons = new List<GameObject>();
        StoryState state;
        int current, cardPage;

        public void Open(StoryState state, string claimsJson) => Open(new AlibiScreenContext(state, claimsJson));

        public void Open(AlibiScreenContext context)
        {
            if (IsOpen) throw new InvalidOperationException("Alibi is already open");
            if (context.State == null) throw new ArgumentException("Incomplete alibi context", nameof(context));
            Duel = new AlibiDuel(context.State, StoryMechanicsJson.ReadClaims(context.ClaimsJson));
            state = context.State;
            if (canvas == null)
            {
                frame = MechanicsUi.Frame(transform, "AlibiCanvas", out canvas);
                MechanicsUi.Label(frame, "ДУЭЛЬ АЛИБИ", .04f, .89f, .65f, .08f, 27);
                status = MechanicsUi.Label(frame, "", .04f, .81f, .92f, .07f, 19);
                claim = MechanicsUi.Label(frame, "", .04f, .63f, .92f, .17f, 22);
                feedback = MechanicsUi.Label(frame, "", .04f, .07f, .92f, .12f, 18);
                MechanicsUi.Button(frame, "Другое утверждение", .04f, .02f, .43f, .06f, NextClaim);
                MechanicsUi.Button(frame, "Завершить дуэль", .53f, .02f, .43f, .06f, Close);
                MechanicsUi.Button(frame, "Ещё карты →", .72f, .87f, .24f, .08f, () => { cardPage++; Refresh(); });
            }
            canvas.gameObject.SetActive(true);
            current = 0;
            cardPage = 0;
            feedback.text = "Ответьте открытой картой показаний. Три ошибки повышают давление и безумие команды.";
            Refresh();
        }

        public void Answer(string cardId)
        {
            if (!IsOpen) return;
            AlibiAnswer answer = Duel.Answer(current, cardId);
            feedback.text = answer switch
            {
                AlibiAnswer.Contradiction => "Противоречие доказано. Алиби Глаза сломано.",
                AlibiAnswer.Pressure => "Третья ошибка: Глаз усиливает давление. Безумие команды растёт.",
                AlibiAnswer.AlreadyAnswered => "Это утверждение уже опровергнуто.",
                AlibiAnswer.UnavailableCard => "Нужна карта, открытая всей команде.",
                _ => "Эта карта не опровергает утверждение. Сопоставьте смысл показания с версией Глаза."
            };
            AnswerResolved?.Invoke(answer);
            StateChanged?.Invoke();
            Refresh();
        }

        public void NextClaim()
        {
            if (!IsOpen) return;
            current = (current + 1) % Duel.Claims.Count;
            Refresh();
        }

        public void Close()
        {
            if (!IsOpen) return;
            int answered = 0;
            for (int i = 0; i < Duel.Claims.Count; i++)
                if (Duel.IsAnswered(i)) answered++;
            var result = new AlibiScreenResult(answered, Duel.Mistakes, EndingResolver.CanUnlockWitness(state));
            canvas.gameObject.SetActive(false);
            Closed?.Invoke(result);
            Finished?.Invoke();
        }

        void Refresh()
        {
            claim.text = "Глаз, утверждение " + (current + 1) + "/" + Duel.Claims.Count + ":\n«" + Duel.Claims[current].Text + "»";
            status.text = "Ошибок: " + Duel.Mistakes + " • Безумие команды: " + state.AverageMadness +
                " • " + (state.HasFlag(AlibiDuel.BrokenFlag) ? "Алиби сломано" : "Противоречие ещё не доказано");
            foreach (GameObject button in cardButtons)
            {
                button.SetActive(false);
                if (Application.isPlaying) Destroy(button);
                else DestroyImmediate(button);
            }
            cardButtons.Clear();
            var shared = new List<TestimonyCard>();
            foreach (TestimonyCard card in state.TestimonyCards) if (card.SharedWithParty) shared.Add(card);
            int page = cardPage % Math.Max(1, (shared.Count + 6) / 7);
            for (int i = page * 7; i < Math.Min(shared.Count, (page + 1) * 7); i++)
            {
                TestimonyCard card = shared[i];
                Button button = MechanicsUi.Button(frame, card.Title + " — " + card.Claim, .04f,
                    .56f - (i % 7) * .058f, .92f, .052f, () => Answer(card.Id));
                button.interactable = !Duel.IsAnswered(current);
                cardButtons.Add(button.gameObject);
            }
            if (shared.Count == 0) feedback.text = "Открытых карт нет. Вернитесь к свидетельствам команды; остальные финальные решения остаются доступны.";
        }
    }
}
