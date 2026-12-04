using System;
using System.IO;
using System.Collections.Generic;
using Horse.Core;
#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
#endif

namespace Horse.Gameplay.Story.Editor
{
    /// <summary>Same assertions run in Unity's menu and a plain .NET harness, without NuGet.</summary>
    public static class StoryMechanicsChecks
    {
        static int assertions;
#if UNITY_EDITOR
        [MenuItem("Tools/Story/Check Auction and Alibi")]
#endif
        public static void Run()
        {
            assertions = 0;
            var history = new AuctionBidHistory();
            Equal(1, history.Predict(1, 10).Amount, "cold-start prediction");
            Equal(0, history.Predict(1, 10).ConfidencePercent, "no false confidence");
            foreach (int amount in new[] { 2, 4, 2, 4, 2 }) history.Observe(amount);
            Equal(4, history.Predict(1, 10).Amount, "bigram learns alternation");
            Equal(100, history.Predict(1, 10).ConfidencePercent, "bigram confidence");
            Equal(2, history.Predict(1, 3).Amount, "unaffordable bids excluded");
            int before = history.Bids.Count;
            history.Predict(1, 10);
            Equal(before, history.Bids.Count, "predict does not learn player input");
            for (int i = 0; i < 200; i++) history.Observe(2);
            Equal(AuctionBidHistory.Capacity, history.Bids.Count, "bounded bid history");
            Throws(() => history.Observe(0), "reject zero history");

            var state = new StoryState(42) { Coins = 20 };
            var hint = new AuctionLot { Id = "hint", Title = "Map", Reward = AuctionReward.RunHint };
            var round = new AuctionRound(state, history, hint);
            Throws(() => round.Bid(21), "reject unaffordable bid");
            Equal(20, state.Coins, "invalid bid preserves wallet");
            Equal(128, history.Bids.Count, "invalid bid preserves history");
            Check(!round.IsResolved, "invalid bid does not close lot");
            Check(round.Bid(3).Won, "unexpected bid wins");
            Equal(17, state.Coins, "only winning amount charged");
            Check(state.HasWonLot("hint"), "won lot recorded");
            Check(AuctionRewards.ConsumeRunHint(state), "hint is a usable reward");
            Check(!AuctionRewards.ConsumeRunHint(state), "hint consumed once");
            Throws(() => round.Bid(3), "same round cannot pay twice");
            Check(new AuctionRound(state, history, hint).IsResolved, "new instance cannot farm lot");

            var eyeLot = new AuctionLot { Id = "eye", Reward = AuctionReward.CaptureProtection };
            var eyeRound = new AuctionRound(state, history, eyeLot);
            var lost = eyeRound.Bid(eyeRound.Prediction.Amount);
            Check(!lost.Won && lost.EyeBid == lost.PlayerBid + 1, "Eye outbids exact prediction by one");
            Equal(17, state.Coins, "losing bid costs nothing");
            Check(!state.HasFlag(AuctionRewards.ProtectionFlag), "losing gives no ward");
            var ward = new AuctionRound(state, history, new AuctionLot { Id = "ward", Reward = AuctionReward.CaptureProtection });
            Check(ward.Bid(ward.Prediction.Amount == 1 ? 2 : 1).Won, "ward won");
            state.SetMadness(HeroClass.Bard, 95);
            Equal(99, AuctionRewards.AddMadness(state, HeroClass.Bard, 20), "ward blocks capture at 99");
            Check(!state.IsCapturedByEye(HeroClass.Bard), "ward really prevents capture");
            Check(!state.HasFlag(AuctionRewards.ProtectionFlag), "ward spent");
            AuctionRewards.AddMadness(state, HeroClass.Bard, 2);
            Check(state.IsCapturedByEye(HeroClass.Bard), "next capture remains possible");

            var claims = new[] {
                new AlibiClaim { Id = "eye_alone", Text = "Капитан решил один", AlibiTag = "alone" },
                new AlibiClaim { Id = "eye_first", Text = "Вы здесь впервые", AlibiTag = "first" },
                new AlibiClaim { Id = "eye_never_wrong", Text = "Я не ошибаюсь", AlibiTag = "infallible" }
            };
            state = new StoryState(42);
            state.AddTestimony(new TestimonyCard { Id = "hidden", Title = "Hidden", ContradictsTag = "alone", SharedWithParty = false });
            state.AddTestimony(new TestimonyCard { Id = "wrong", Title = "Wrong", ContradictsTag = "else" });
            var duel = new AlibiDuel(state, claims);
            Equal(AlibiAnswer.UnavailableCard, duel.Answer(0, "hidden"), "private card cannot answer");
            Equal(AlibiAnswer.UnavailableCard, duel.Answer(0, "missing"), "missing card cannot answer");
            Equal(0, duel.Mistakes, "invalid selection is not a player mistake");
            Equal(AlibiAnswer.WrongCard, duel.Answer(0, "wrong"), "first mistake");
            Equal(AlibiAnswer.WrongCard, duel.Answer(0, "wrong"), "second mistake");
            string save = StoryMechanicsJson.Save(state, history);
            StoryMechanicsJson.Load(save, out state, out var loadedHistory);
            Equal(save, StoryMechanicsJson.Save(state, loadedHistory), "exact deterministic save round-trip");
            duel = new AlibiDuel(state, claims);
            Equal(2, duel.Mistakes, "reopening/reloading cannot reset mistakes");
            Equal(AlibiAnswer.Pressure, duel.Answer(0, "wrong"), "third mistake raises pressure");
            Equal(10, state.GetMadness(HeroClass.Wizard), "pressure raises madness");
            Equal(8, state.GetMadness(HeroClass.Fighter), "pressure honors Fighter passive");
            Equal(10, state.EyeAlert, "pressure raises Eye alert");
            Check(!state.HasFlag(AlibiDuel.BrokenFlag), "mistakes never break alibi");
            for (int i = 0; i < 4; i++) state.AddTestimony(new TestimonyCard { Id = "correct" + i, Title = "Consent", ContradictsTag = "alone" });
            // Pre-recorded contradiction remains a valid answer, rather than a false mistake.
            state.RecordAlibi(new AlibiRecord { Id = claims[0].Id, Claim = claims[0].Text, AlibiTag = claims[0].AlibiTag });
            state.CompareAlibi(claims[0].Id, "correct0");
            Equal(AlibiAnswer.Contradiction, duel.Answer(0, "correct0"), "known contradiction still accepted");
            Check(state.HasFlag(AlibiDuel.BrokenFlag) && state.AlibiContradictionFound, "both integration flags set");
            Equal(AlibiAnswer.AlreadyAnswered, duel.Answer(0, "wrong"), "answered claim cannot punish player");
            Check(EndingResolver.CanUnlockWitness(state), "four cards plus contradiction unlock Witness");
            Equal(StoryEnding.Witness, EndingResolver.Resolve(state, EndingChoice.WitnessPact).Ending, "Witness ending uses real evidence");
            Equal(StoryEnding.FreeFall, EndingResolver.Resolve(state, EndingChoice.ShatterHeart).Ending, "player can choose Free Fall");
            Equal(StoryEnding.SeventhTurn, EndingResolver.Resolve(state, EndingChoice.SealAgain).Ending, "player can choose Seventh Turn");
            var isolated = new StoryState { TeamUnity = 10 };
            foreach (HeroDefinition hero in HeroCatalog.All) isolated.SetMadness(hero.Class, 80);
            Equal(StoryEnding.PerfectRoll, EndingResolver.Resolve(isolated).Ending, "disunity + no clues + madness forces Perfect Roll");

            string root = FindRepository();
            string authored = Path.Combine(root, "Unity/Assets/_Project/Story");
            var lots = StoryMechanicsJson.ReadLots(File.ReadAllText(Path.Combine(authored, "auction.json")));
            Equal(3, lots.Count, "three authored lots");
            Check(lots[0].Description.Contains("Клинк разворачивает пергамент"), "auction uses the author's pitch");
            var authoredClaims = StoryMechanicsJson.ReadClaims(File.ReadAllText(Path.Combine(authored, "alibi.json")));
            Equal(3, authoredClaims.Count, "three authored claims");
            Check(authoredClaims[0].Text.Contains("По этой лестнице"), "Alibi uses the author's accusation");

            var campaign = StoryChapter.FromJson(File.ReadAllText(Path.Combine(root, "Unity/Assets/_Project/Scripts/Story/Resources/Story/campaign_route.json")));
            Check(campaign.Nodes.Count >= 16, "campaign JSON validates");
            var runnerState = new StoryState(42);
            runnerState.AddTestimony(new TestimonyCard { Id = "trial_card_Bard", Hero = HeroClass.Bard,
                Title = "Previous save", SharedWithParty = false });
            string testimony = File.ReadAllText(Path.Combine(authored, "testimony.json"));
            StoryMechanicsJson.BindTrialTestimony(campaign, runnerState, testimony);
            Equal("Седьмая нота", runnerState.GetTestimony("trial_card_Bard").Title, "legacy card gets authored wording in place");
            Equal(0, runnerState.SharedTestimonyCount, "reloading a private legacy card keeps it private");
            var runner = new StoryRunner(campaign, runnerState);
            foreach (string hero in new[] { "Fighter", "Bard", "Wizard" })
            { runner.EnterNode("trial_" + hero); runner.Choose("share"); }
            runner.EnterNode("trial_Druid"); runner.Choose("hide");
            Equal(3, runnerState.SharedTestimonyCount, "private card does not meet the threshold");

            var realDuel = new AlibiDuel(runnerState, authoredClaims);
            Equal(AlibiAnswer.UnavailableCard, realDuel.Answer(0, "trial_card_Druid"), "a private authored card cannot answer the Eye");
            Equal(AlibiAnswer.Contradiction, realDuel.Answer(1, "trial_card_Bard"), "the author's card answers the author's accusation");
            Check(!EndingResolver.CanUnlockWitness(runnerState), "three public cards and an alibi do not unlock Witness");
            runner.EnterNode("trial_Druid"); runner.Choose("share");
            Equal(4, runnerState.SharedTestimonyCount, "the fourth distinct public card meets the threshold");
            runner.EnterNode("trial_Druid"); runner.Choose("hide");
            Equal(4, runnerState.SharedTestimonyCount, "a published card stays public");
            Equal(StoryEnding.Witness, EndingResolver.Resolve(runnerState, EndingChoice.WitnessPact).Ending, "authored cards unlock Witness");
            StoryMechanicsJson.Load(StoryMechanicsJson.Save(runnerState, new AuctionBidHistory()), out var reloaded, out _);
            Check(EndingResolver.CanUnlockWitness(reloaded), "published cards and alibi survive reload");

            var rewardState = new StoryState { Coins = 10 };
            var rewardRound = new AuctionRound(rewardState, new AuctionBidHistory(), lots[2]);
            Check(rewardRound.Bid(lots[2].MinimumBid + 1).Won, "authored testimony lot can be won");
            Equal(1, rewardState.SharedTestimonyCount, "authored lot gives a shared card");
            Check(!new AuctionRound(rewardState, new AuctionBidHistory(), lots[0]).IsResolved, "unrelated lot remains available");
            Throws(() => StoryMechanicsJson.ReadClaims("{\"formatVersion\":2,\"claims\":[]}"), "reject future schema");
            Throws(() => StoryMechanicsJson.Load("{\"bids\":[1.5],\"story\":\"{}\"}", out _, out _), "reject noninteger saved bid");
#if UNITY_EDITOR
            Debug.Log("Story mechanics: " + assertions + " assertions passed.");
#else
            Console.WriteLine("Story mechanics: " + assertions + " assertions passed.");
#endif
        }

        static string FindRepository()
        {
            DirectoryInfo dir = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Gambits_Eye_README_Claude.md"))) dir = dir.Parent;
            return dir?.FullName ?? throw new DirectoryNotFoundException("Run from the repository or Unity project directory");
        }
        static void Check(bool value, string message) { assertions++; if (!value) throw new Exception(message); }
        static void Equal<T>(T expected, T actual, string message) => Check(EqualityComparer<T>.Default.Equals(expected, actual), message + ": expected " + expected + ", got " + actual);
        static void Throws(Action action, string message)
        {
            bool threw = false;
            try { action(); } catch (ArgumentException) { threw = true; } catch (InvalidOperationException) { threw = true; } catch (FormatException) { threw = true; }
            Check(threw, message);
        }
    }
}
