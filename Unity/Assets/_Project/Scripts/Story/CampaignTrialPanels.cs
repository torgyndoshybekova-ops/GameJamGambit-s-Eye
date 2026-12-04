using System;
using System.Collections.Generic;
using Horse.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Horse.Gameplay.Story
{
    public sealed class CampaignTrialPanels : MonoBehaviour
    {
        static readonly (string Id, string Memory, string First, string Second)[] Heroes =
        {
            ("warrior", "Перед тем как закрыть проход, я дождался сигнала команды.", "Я останусь у рычага.", "Я расскажу, как держал рычаг."),
            ("bard", "Мы договорились закрывать печать только после седьмой ноты.", "Каждому — своя строка.", "Я верну седьмое имя."),
            ("wizard", "Под чертой — ряд других исходов. Условие можно изменить.", "Записывать исход после броска.", "Дать каждому изменить правило."),
            ("druid", "Корни хранят тех, кого Глаз снова зовёт в те же комнаты.", "Отпустить тех, кто устал.", "Оставить место тем, кто сохранится."),
            ("warlock", "Я слышал, как покровитель прервал приказ Глаза.", "Дать покровителю право возразить.", "Вернуть покровителю его голос."),
            ("ranger", "Под свежими следами — старые. Семь наших костей катились вверх.", "Оставить дорогу тем, кто придёт.", "Рассказать, где началась дорога."),
            ("sorcerer", "Линза назвала восемнадцать. Кость упала на шесть.", "Отпустить обод, когда все готовы.", "Доверить свой вес семи броскам."),
        };

        [Serializable] sealed class Catalog { public Entry[] cards; }
        [Serializable] sealed class Entry { public string id, heroId, title, alibiTag, contradictsTag; }

        Canvas canvas;
        Text title, detail, feedback;
        Button primary, secondary, proceed;
        readonly List<(TestimonyCard Card, Text Label)> testimony = new();
        StoryState state;
        Action changed, finished;
        int selected, roller;

        public bool IsOpen => canvas != null && canvas.gameObject.activeSelf;

        internal void OpenTestimony(StoryState state, string json, Action changed, Action finished)
        {
            this.state = state;
            var catalog = JsonUtility.FromJson<Catalog>(json);
            if (catalog?.cards == null || catalog.cards.Length != Heroes.Length)
                throw new FormatException("Expected seven cards in testimony.json");

            var frame = Open("WitnessHall", changed, finished);
            testimony.Clear();
            selected = -1;
            for (int i = 0; i < Heroes.Length; i++)
            {
                int index = i;
                var entry = Array.Find(catalog.cards, item => item.heroId == Heroes[index].Id)
                    ?? throw new FormatException("Missing testimony: " + Heroes[index].Id);
                if (!HeroCatalog.TryParse(entry.heroId, out HeroClass hero))
                    throw new FormatException("Unknown testimony hero: " + entry.heroId);
                var card = new TestimonyCard
                {
                    Id = entry.id, Hero = hero, Title = entry.title, Claim = Heroes[i].Memory,
                    AlibiTag = entry.alibiTag, ContradictsTag = entry.contradictsTag, SharedWithParty = false
                };
                var button = MechanicsUi.Button(frame, HeroCatalog.NameRu(hero), .05f + (i % 2) * .46f,
                    .70f - (i / 2) * .09f, .43f, .076f, () => SelectTestimony(index));
                testimony.Add((card, button.GetComponentInChildren<Text>()));
            }

            detail = MechanicsUi.Label(frame, "Выберите дверь и решите, открывать ли показание.", .05f, .24f, .90f, .12f);
            primary = MechanicsUi.Button(frame, "Рассказать всем", .05f, .10f, .43f, .10f, PublishTestimony);
            proceed = MechanicsUi.Button(frame, "К голосу капитана", .52f, .10f, .43f, .10f, Close);
            RefreshTestimony();
        }

        public void SelectTestimony(int index)
        {
            selected = index;
            TestimonyCard card = testimony[index].Card;
            if (!state.HasTestimony(card.Id))
            {
                state.AddTestimony(card);
                changed();
            }
            RefreshTestimony();
        }

        public void PublishTestimony()
        {
            if (selected < 0) return;
            string id = testimony[selected].Card.Id;
            if (state.ShareTestimony(id))
            {
                state.SetFlag(id);
                changed();
            }
            RefreshTestimony();
        }

        void RefreshTestimony()
        {
            title.text = $"Свидетель, открыто {state.SharedTestimonyCount} из {EndingResolver.MinWitnessCards}";
            foreach (var item in testimony)
            {
                bool shared = state.GetTestimony(item.Card.Id)?.SharedWithParty == true;
                item.Label.text = HeroCatalog.NameRu(item.Card.Hero) + (shared ? ", рассказано" : "");
            }
            if (selected >= 0) detail.text = testimony[selected].Card.Claim;
            primary.interactable = selected >= 0 && state.GetTestimony(testimony[selected].Card.Id)?.SharedWithParty != true;
            proceed.interactable = state.SharedTestimonyCount >= EndingResolver.MinWitnessCards;
        }

        internal void OpenRitual(StoryState state, Action changed, Action finished)
        {
            this.state = state;
            var frame = Open("WitnessRitual", changed, finished);
            detail = MechanicsUi.Label(frame, "", .07f, .61f, .86f, .13f, 24);
            feedback = MechanicsUi.Label(frame, "", .07f, .47f, .86f, .10f, 21);
            primary = MechanicsUi.Button(frame, "", .07f, .31f, .86f, .11f, () => RollIntention(true));
            secondary = MechanicsUi.Button(frame, "", .07f, .16f, .86f, .11f, () => RollIntention(false));
            proceed = MechanicsUi.Button(frame, "Закончить обряд", .07f, .16f, .86f, .11f, Close);
            feedback.text = "";
            RefreshRitual();
        }

        public void RollIntention(bool first)
        {
            if (roller < 0) return;
            string role = Heroes[roller].Id;
            HeroCatalog.TryParse(role, out HeroClass hero);
            D20RollResult roll = D20Roll.Roll(state, hero);
            int cost = roll.Band switch { D20Band.CritFail => 10, D20Band.Fail => 7, D20Band.SuccessWithCost => 4, _ => 0 };
            if (hero == HeroClass.Warlock && (roll.Band == D20Band.CritFail || roll.Band == D20Band.Fail)) cost += 2;
            if (cost > 0) AuctionRewards.AddMadness(state, hero, cost);
            state.SetFlag("intent." + role + (first ? ".first" : ".second"));
            state.SetFlag("ritual_throws." + role);
            feedback.text = $"{HeroCatalog.NameRu(hero)} бросает D20: выпало {roll.NaturalRoll}, итог {roll.ClampedTotal}";
            changed();
            RefreshRitual();
        }

        void RefreshRitual()
        {
            roller = Array.FindIndex(Heroes, hero => !state.HasFlag("ritual_throws." + hero.Id));
            int completed = 0;
            foreach (var hero in Heroes)
                if (state.HasFlag("ritual_throws." + hero.Id)) completed++;
            title.text = $"Семь намерений, названо {completed} из {Heroes.Length}";
            primary.gameObject.SetActive(roller >= 0);
            secondary.gameObject.SetActive(roller >= 0);
            proceed.gameObject.SetActive(roller < 0);
            if (roller < 0)
            {
                detail.text = "Все семеро назвали намерение и бросили кость.";
                return;
            }
            HeroCatalog.TryParse(Heroes[roller].Id, out HeroClass active);
            detail.text = HeroCatalog.NameRu(active) + ", объявите намерение перед броском";
            primary.GetComponentInChildren<Text>().text = Heroes[roller].First;
            secondary.GetComponentInChildren<Text>().text = Heroes[roller].Second;
        }

        RectTransform Open(string name, Action changed, Action finished)
        {
            if (canvas != null)
            {
                canvas.gameObject.SetActive(false);
                if (Application.isPlaying) Destroy(canvas.gameObject);
                else DestroyImmediate(canvas.gameObject);
            }
            this.changed = changed;
            this.finished = finished;
            var frame = MechanicsUi.Frame(transform, name, out canvas);
            title = MechanicsUi.Label(frame, "", .05f, .83f, .90f, .13f, 28);
            return frame;
        }

        public bool CanClose => proceed != null && proceed.gameObject.activeSelf && proceed.interactable;

        public void Close()
        {
            if (!IsOpen || !CanClose) return;
            Hide();
            finished();
        }

        internal void Hide()
        {
            if (canvas != null) canvas.gameObject.SetActive(false);
        }
    }
}
