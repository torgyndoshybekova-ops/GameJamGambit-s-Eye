using System;
using System.Collections.Generic;

namespace Horse.Core
{
    /// <summary>JSON catalogs for the campaign mechanics and the shared save envelope.</summary>
    public static class StoryMechanicsJson
    {
        public static List<AuctionLot> ReadLots(string json)
        {
            var root = Root(json);
            var entries = JsonReader.Arr(root, "lots");
            if (entries == null || entries.Count != 3) throw new FormatException("Auction requires exactly three lots");
            var result = new List<AuctionLot>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (object entry in entries)
            {
                var obj = entry as Dictionary<string, object> ?? throw new FormatException("Invalid lot");
                string id = Required(obj, "id");
                if (!ids.Add(id)) throw new FormatException("Duplicate lot id: " + id);
                if (!Enum.TryParse(JsonReader.Str(obj, "reward"), false, out AuctionReward reward) ||
                    !Enum.IsDefined(typeof(AuctionReward), reward)) throw new FormatException("Invalid reward");
                var lot = new AuctionLot { Id = id, Title = Required(obj, "title"), Description = JsonReader.Str(obj, "description"),
                    MinimumBid = JsonReader.Int(obj, "minimumBid", 1), Reward = reward };
                if (lot.MinimumBid < 1 || lot.MinimumBid == int.MaxValue) throw new FormatException("Invalid minimumBid");
                if (reward == AuctionReward.Testimony)
                {
                    var card = JsonReader.Obj(obj, "card") ?? throw new FormatException("Missing testimony card");
                    if (!HeroCatalog.TryParse(Required(card, "hero"), out HeroClass hero)) throw new FormatException("Invalid hero");
                    lot.Card = new TestimonyCard { Id = Required(card, "id"), Hero = hero, Title = Required(card, "title"),
                        Claim = Required(card, "claim"), AlibiTag = JsonReader.Str(card, "alibiTag"),
                        ContradictsTag = Required(card, "contradictsTag"), SharedWithParty = true };
                }
                result.Add(lot);
            }
            return result;
        }

        public static List<AlibiClaim> ReadClaims(string json)
        {
            var root = Root(json);
            var entries = JsonReader.Arr(root, "claims");
            if (entries == null || entries.Count < 3 || entries.Count > 5) throw new FormatException("Need 3–5 alibi claims");
            var result = new List<AlibiClaim>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (object entry in entries)
            {
                var obj = entry as Dictionary<string, object> ?? throw new FormatException("Invalid claim");
                string id = Required(obj, "id");
                if (!ids.Add(id)) throw new FormatException("Duplicate claim id: " + id);
                result.Add(new AlibiClaim { Id = id, Text = Required(obj, "text"), AlibiTag = Required(obj, "alibiTag") });
            }
            return result;
        }

        public static void BindTrialTestimony(StoryChapter chapter, StoryState state, string json)
        {
            if (chapter == null) throw new ArgumentNullException(nameof(chapter));
            if (state == null) throw new ArgumentNullException(nameof(state));
            var root = Root(json);
            if (JsonReader.Int(root, "schemaVersion", 1) != 1)
                throw new FormatException("Unsupported testimony schemaVersion");
            var entries = JsonReader.Arr(root, "cards");
            if (entries == null || entries.Count != HeroCatalog.Count)
                throw new FormatException("Testimony requires one card per hero");

            var cards = new Dictionary<HeroClass, (TestimonyCard Card, string Speaker, string Observation)>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (object entry in entries)
            {
                var item = entry as Dictionary<string, object> ?? throw new FormatException("Invalid testimony card");
                if (!HeroCatalog.TryParse(Required(item, "heroId"), out HeroClass hero) || cards.ContainsKey(hero))
                    throw new FormatException("Invalid or duplicate testimony hero");
                string id = Required(item, "id");
                if (!ids.Add(id)) throw new FormatException("Duplicate testimony card: " + id);
                var card = new TestimonyCard
                {
                    Id = id,
                    Hero = hero,
                    Title = Required(item, "title"),
                    Claim = Required(item, "testimony"),
                    AlibiTag = Required(item, "alibiTag"),
                    ContradictsTag = Required(item, "contradictsTag")
                };
                cards.Add(hero, (card, Required(item, "speaker"), Required(item, "observation")));
            }

            foreach (StoryNode node in chapter.Nodes)
            {
                if (node.Kind != StoryNodeKind.Trial || !HeroCatalog.TryParse(node.Hero, out HeroClass hero))
                    continue;
                var entry = cards[hero];
                if (node.Lines.Count > 0)
                {
                    node.Lines[0].Text = entry.Card.Claim;
                    node.Lines[0].Speaker = entry.Speaker;
                }
                foreach (StoryChoice choice in node.Choices)
                foreach (StoryEffect effect in choice.Effects)
                {
                    if (effect.Type != StoryEffectType.AddTestimony && effect.Type != StoryEffectType.AddClue)
                        continue;
                    effect.Title = entry.Card.Title;
                    effect.AlibiTag = entry.Card.AlibiTag;
                    effect.ContradictsTag = entry.Card.ContradictsTag;
                    if (effect.Type == StoryEffectType.AddClue)
                    {
                        effect.Description = entry.Observation;
                        continue;
                    }
                    effect.Claim = entry.Card.Claim;
                    // Keep the campaign's original key for saved evidence and existing alibi records.
                    var saved = state.GetTestimony(effect.Id);
                    if (saved != null)
                    {
                        var updated = entry.Card.Clone();
                        updated.Id = saved.Id;
                        updated.SharedWithParty = saved.SharedWithParty;
                        state.AddTestimony(updated);
                    }
                }
            }
        }

        public static string Save(StoryState state, AuctionBidHistory history)
        {
            if (state == null || history == null) throw new ArgumentNullException();
            var writer = new JsonWriter(false);
            writer.BeginObject().Name("formatVersion").Value(1).Name("story").Value(state.ToJson(false)).Name("bids").BeginArray();
            foreach (int bid in history.Bids) writer.Value(bid);
            return writer.EndArray().EndObject().ToString();
        }

        public static void Load(string json, out StoryState state, out AuctionBidHistory history)
        {
            var root = Root(json);
            var loaded = new AuctionBidHistory();
            var bids = JsonReader.Arr(root, "bids") ?? throw new FormatException("Missing bid history");
            if (bids.Count > AuctionBidHistory.Capacity) throw new FormatException("Bid history too large");
            foreach (object bid in bids)
            {
                if (!(bid is long value) || value < 1 || value >= int.MaxValue) throw new FormatException("Invalid saved bid");
                loaded.Observe((int)value);
            }
            state = StoryState.FromJson(Required(root, "story"));
            history = loaded;
        }

        static Dictionary<string, object> Root(string json)
        {
            var root = JsonReader.Parse(json) as Dictionary<string, object> ?? throw new FormatException("Expected JSON object");
            if (JsonReader.Int(root, "formatVersion", 1) != 1) throw new FormatException("Unsupported mechanics formatVersion");
            return root;
        }
        static string Required(Dictionary<string, object> obj, string key)
        {
            string value = JsonReader.Str(obj, key);
            if (string.IsNullOrWhiteSpace(value)) throw new FormatException("Missing " + key);
            return value;
        }
    }
}
