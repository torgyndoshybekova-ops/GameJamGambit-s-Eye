using System;
using System.Collections.Generic;
using System.Globalization;
using Horse.Core;
using Horse.Gameplay.Story;
using UnityEngine;
using UnityEngine.UI;

namespace Horse.Gameplay.Auction
{
    public readonly struct AuctionScreenContext
    {
        public StoryState State { get; }
        public AuctionBidHistory History { get; }
        public string LotsJson { get; }

        public AuctionScreenContext(StoryState state, AuctionBidHistory history, string lotsJson)
        {
            State = state ?? throw new ArgumentNullException(nameof(state));
            History = history ?? throw new ArgumentNullException(nameof(history));
            LotsJson = lotsJson ?? throw new ArgumentNullException(nameof(lotsJson));
        }
    }

    public readonly struct AuctionLotOutcome
    {
        public string LotId { get; }
        public AuctionBidResult Bid { get; }
        public bool Passed => Bid == null;

        internal AuctionLotOutcome(string lotId, AuctionBidResult bid)
        {
            LotId = lotId;
            Bid = bid;
        }
    }

    public readonly struct AuctionScreenResult
    {
        public IReadOnlyList<AuctionLotOutcome> Outcomes { get; }
        public int CoinsRemaining { get; }

        internal AuctionScreenResult(List<AuctionLotOutcome> outcomes, int coinsRemaining)
        {
            Outcomes = Array.AsReadOnly(outcomes.ToArray());
            CoinsRemaining = coinsRemaining;
        }
    }

    public sealed class AuctionScreen : MonoBehaviour
    {
        public event Action StateChanged;
        public event Action Finished;
        public event Action<AuctionScreenResult> Closed;
        public event Action<AuctionBidResult> BidResolved;
        public AuctionRound CurrentRound { get; private set; }
        public bool IsOpen => canvas != null && canvas.gameObject.activeSelf;
        Canvas canvas;
        Text title, description, confidence, wallet, feedback;
        InputField bid;
        Button submit;
        StoryState state;
        AuctionBidHistory history;
        IReadOnlyList<AuctionLot> lots;
        int index;
        readonly List<AuctionLotOutcome> outcomes = new();

        public void Open(StoryState state, AuctionBidHistory history, string lotsJson) =>
            Open(new AuctionScreenContext(state, history, lotsJson));

        public void Open(AuctionScreenContext context)
        {
            if (IsOpen) throw new InvalidOperationException("Auction is already open");
            if (context.State == null || context.History == null) throw new ArgumentException("Incomplete auction context", nameof(context));
            lots = StoryMechanicsJson.ReadLots(context.LotsJson);
            state = context.State;
            history = context.History;
            outcomes.Clear();
            Build();
            canvas.gameObject.SetActive(true);
            index = -1;
            Advance();
        }

        void Advance()
        {
            do { index++; }
            while (index < lots.Count && (state.HasWonLot(lots[index].Id) || state.HasFlag(AuctionRound.ClosedPrefix + lots[index].Id)));
            if (index >= lots.Count)
            {
                CurrentRound = null;
                canvas.gameObject.SetActive(false);
                var result = new AuctionScreenResult(outcomes, state.Coins);
                Closed?.Invoke(result);
                Finished?.Invoke();
                return;
            }
            AuctionLot lot = lots[index];
            CurrentRound = new AuctionRound(state, history, lot);
            title.text = "АУКЦИОН КЛИНКА • " + (index + 1) + "/" + lots.Count + "\n" + lot.Title;
            description.text = lot.Description;
            confidence.text = "Глаз уверен на " + CurrentRound.Prediction.ConfidencePercent + "%";
            wallet.text = "Монеты: " + state.Coins + " • Минимальная ставка: " + lot.MinimumBid;
            feedback.text = "Глаз уже выбрал свой прогноз. Если он угадает ставку, то перебьёт её на 1 монету.";
            bid.text = lot.MinimumBid.ToString(CultureInfo.InvariantCulture);
            bid.interactable = submit.interactable = state.Coins >= lot.MinimumBid;
            if (!submit.interactable) feedback.text = "Не хватает монет. Этот лот можно пропустить.";
        }

        public void SubmitBid()
        {
            if (!IsOpen || CurrentRound == null || CurrentRound.IsResolved) return;
            if (!int.TryParse(bid.text, NumberStyles.None, CultureInfo.InvariantCulture, out int amount))
            { feedback.text = "Введите ставку целым числом."; return; }
            try
            {
                AuctionBidResult result = CurrentRound.Bid(amount);
                outcomes.Add(new AuctionLotOutcome(lots[index].Id, result));
                feedback.text = result.Won ? "Лот ваш. Эффект добавлен команде." : "Глаз предсказал вашу ставку и поставил " + result.EyeBid + ". Лот забирает Глаз; монеты остаются у вас.";
                wallet.text = "Монеты: " + state.Coins;
                bid.interactable = submit.interactable = false;
                BidResolved?.Invoke(result);
                StateChanged?.Invoke();
            }
            catch (ArgumentOutOfRangeException) { feedback.text = "Ставка должна быть не ниже минимальной и не больше ваших монет."; }
        }

        public void NextLot()
        {
            if (!IsOpen || CurrentRound == null) return;
            if (!CurrentRound.IsResolved)
            {
                CurrentRound.Pass();
                outcomes.Add(new AuctionLotOutcome(lots[index].Id, null));
                StateChanged?.Invoke();
            }
            Advance();
        }

        void Build()
        {
            if (canvas != null) return;
            RectTransform frame = MechanicsUi.Frame(transform, "AuctionCanvas", out canvas);
            title = MechanicsUi.Label(frame, "", .04f, .79f, .92f, .17f, 27);
            description = MechanicsUi.Label(frame, "", .04f, .59f, .92f, .19f, 22);
            confidence = MechanicsUi.Label(frame, "", .04f, .49f, .92f, .09f, 23);
            confidence.color = StoryUiStyle.EyeViolet;
            wallet = MechanicsUi.Label(frame, "", .04f, .40f, .92f, .08f);
            Image inputBg = StoryUiStyle.CreatePanel(frame, "BidInput", StoryUiStyle.ButtonBg, true);
            StoryUiStyle.SetAnchors(inputBg.rectTransform, .04f, .29f, .32f, .38f);
            Text valueText = MechanicsUi.Label(inputBg.transform, "1", .05f, 0, .90f, 1f, 24);
            bid = inputBg.gameObject.AddComponent<InputField>();
            bid.targetGraphic = inputBg;
            bid.textComponent = valueText;
            bid.contentType = InputField.ContentType.IntegerNumber;
            bid.characterLimit = 10;
            submit = MechanicsUi.Button(frame, "Поставить", .36f, .29f, .28f, .09f, SubmitBid);
            MechanicsUi.Button(frame, "Дальше / пропустить", .67f, .29f, .29f, .09f, NextLot);
            feedback = MechanicsUi.Label(frame, "", .04f, .04f, .92f, .22f, 19);
        }
    }
}
