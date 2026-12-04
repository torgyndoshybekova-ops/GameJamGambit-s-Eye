using System;
using System.Collections.Generic;
using Horse.Core;
using Horse.Gameplay.Enemies;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Horse.Gameplay.Gambit
{
    public sealed class ExpeditionRoute : MonoBehaviour
    {
        internal const string TrialScene = "GambitExpedition";
        internal static bool Reviewing;
        internal static int Witnesses;

        [SerializeField] Shader surface;
        const int Extent = 5;
        const int MaxEnergy = 48;
        static readonly Cell Exit = new(2, 4);
        static readonly Cell Auction = new(4, 1);
        static readonly Cell[] Testimonies = { new(0, 1), new(4, 2), new(0, 4), new(3, 3) };
        static readonly string[] Records =
        {
            "Следопыт узнал следы семи костей. Они старше вашего спуска.",
            "Воин узнал зарубки. Его щит однажды служил рычагом печати.",
            "В дневнике описано закрытие печати. Последние страницы вырваны.",
            "Чародей увидел вспышку и падающие кости. Голоса тогда уже путались."
        };

        static readonly Cell[] Directions = { new(0,1), new(-1,0), new(0,-1), new(1,0) };
        static readonly string[] Names = { "↑ Вперёд", "← Влево", "↓ Назад", "→ Вправо" };
        readonly HashSet<int> collected = new();
        readonly Dictionary<Cell, Transform> marks = new();

        GambitStage stage;
        PackBEncounter encounter;
        Transform board, pawn;
        Text title, resources, algorithm, witness, description, effects, section;
        Button[] steps;
        Button attack, rest, enter, buyCoins, buyMemory, leaveAuction, compare, defer, restart, menu;
        Text attackCaption;
        Cell player = new(2, 0);
        int energy = MaxEnergy, coins = 3, memories = 2, lastDirection = -1;
        bool medallion, auctionOpen, finished, clearToExplore;
        string message = "Соберите записи о первой экспедиции. Сердце находится на дальнем краю.";
        string effectLine = "";

        void Start()
        {
            stage = new GambitStage(surface);
            var camera = GambitStage.Camera(transform, 42f);
            camera.rect = new Rect(0f, 0f, .68f, 1f);
            GambitStage.Aim(camera, new Vector3(2.20f, 6.8f, -3.6f), new Vector3(2, .02f, 2.05f));
            GambitStage.Light(transform, GambitStage.Hex("#bad4e6"), 1.95f, new Vector3(45, 26, 0));
            board = GambitStage.Group(transform, "Expedition board", Vector3.zero);
            var light = stage.Surface("#678e91");
            var dark = stage.Surface("#2a3d51");
            var gold = stage.Surface("#d7ad56", .39f, .36f);
            var veil = stage.Surface("#75c8ce", .31f);
            var danger = stage.Surface("#df8466", .42f);
            GambitStage.Shape(board, "Foundation", PrimitiveType.Cube, new Vector3(2,-.43f,2),
                new Vector3(5.31f,.61f,5.31f), stage.Surface("#212b41"));
            for (int row = 0; row < Extent; ++row)
            for (int col = 0; col < Extent; ++col)
            {
                var cell = new Cell(col, row);
                GambitStage.Shape(board, cell.ToString(), PrimitiveType.Cube, Position(cell, -.10f),
                    new Vector3(.95f,.20f,.95f), Bright(cell) ? light : dark);
            }
            for (int i = 0; i < Testimonies.Length; ++i)
                marks.Add(Testimonies[i], Marker(Testimonies[i], "Свидетель", veil));
            marks.Add(Auction, Marker(Auction, "Аукцион", gold));
            marks.Add(Exit, Marker(Exit, "Сердце", danger));
            pawn = Marker(player, "Герой", stage.Surface("#f1aa66", .51f));
            pawn.localScale *= 1.65f;
            BuildInterface();
            if (Reviewing)
            {
                RefreshInterface();
                return;
            }

            encounter = new PackBEncounter(Bright, () => energy, cost => energy = Mathf.Max(0, energy - cost));
            encounter.Effect += OnEffect;
            encounter.Spawn(EnemyType.Darkling, new Cell(1, 2), board, null);
            encounter.Spawn(EnemyType.Gargoyle, new Cell(3, 4), board, null);
            encounter.Spawn(EnemyType.WillOWisp, new Cell(2, 2), board, null);
            encounter.BeginTurn(player);
            clearToExplore = true;
            RefreshInterface();
        }

        void Update()
        {
            if (pawn) pawn.Rotate(0, 44 * Time.unscaledDeltaTime, 0);
            encounter?.TickVisuals(Time.unscaledDeltaTime);
            if (!clearToExplore || auctionOpen || energy == 0) return;
            var keys = Keyboard.current;
            if (keys == null) return;
            // WASD and the arrows both move the pawn, as on the story board.
            if (keys.upArrowKey.wasPressedThisFrame || keys.wKey.wasPressedThisFrame) Step(0);
            else if (keys.leftArrowKey.wasPressedThisFrame || keys.aKey.wasPressedThisFrame) Step(1);
            else if (keys.downArrowKey.wasPressedThisFrame || keys.sKey.wasPressedThisFrame) Step(2);
            else if (keys.rightArrowKey.wasPressedThisFrame || keys.dKey.wasPressedThisFrame) Step(3);
        }

        static Vector3 Position(Cell cell, float y) => new(cell.Col, y, cell.Row);
        static bool Bright(Cell cell) => (cell.Col + 2 * cell.Row) % 4 == 0;
        static bool Valid(Cell cell) => cell.Col >= 0 && cell.Row >= 0 && cell.Col < Extent && cell.Row < Extent;

        Transform Marker(Cell cell, string name, Material material)
        {
            var marker = GambitStage.Group(board, name, Position(cell, .21f));
            marker.localScale = Vector3.one * .19f;
            marker.gameObject.AddComponent<MeshFilter>().sharedMesh = GambitD20.Mesh;
            marker.gameObject.AddComponent<MeshRenderer>().sharedMaterial = material;
            return marker;
        }

        void Step(int index)
        {
            var dir = Directions[index];
            var dest = new Cell(player.Col + dir.Col, player.Row + dir.Row);
            if (!Valid(dest) || !encounter.TryBeginJump()) return;
            effectLine = "";
            bool predicted = index == lastDirection;
            lastDirection = index;
            int loss = predicted ? 3 : 0;
            energy = Mathf.Max(0, energy - loss);
            player = dest;
            pawn.localPosition = Position(player, .28f);
            message = predicted ? "Алгоритм угадал ход. Глаз забрал 3 энергии." : "Глаз пропустил ваш ход.";
            if (Bright(dest)) energy = Mathf.Min(MaxEnergy, energy + 3);
            encounter.Land(dest);

            int record = Array.IndexOf(Testimonies, player);
            if (record >= 0 && collected.Add(record))
            {
                marks[dest].gameObject.SetActive(false);
                energy = Mathf.Min(MaxEnergy, energy + 4);
                message = Records[record];
            }
            if (player == Auction && !medallion) auctionOpen = true;
            EndEnemyTurn();
            RefreshInterface();
        }

        void EndEnemyTurn()
        {
            encounter.EndTurn();
            if (energy > 0) encounter.BeginTurn(player);
        }

        PackBEnemy Target()
        {
            foreach (var unit in encounter.Units)
            {
                int steps = Mathf.Max(Mathf.Abs(unit.Cell.Col - player.Col), Mathf.Abs(unit.Cell.Row - player.Row));
                if (unit.IsAlive && steps <= 1 && unit is not WillOWispEnemy { IsInvisible: true }) return unit;
            }
            return null;
        }

        void Strike(PackBEnemy target)
        {
            if (!target || energy == 0 || !encounter.TryBeginJump()) return;
            effectLine = "";
            int roll = UnityEngine.Random.Range(1, 21);
            int force = roll + 5;
            bool hit = target.TryHit(force, 17);
            message = hit
                ? $"D20: {roll} + 5. {target.Stats.displayName}: {target.Hp} здоровья."
                : $"D20: {roll} + 5. {target.Stats.displayName} уклоняется.";
            EndEnemyTurn();
            RefreshInterface();
        }

        void OnEffect(PackBEffect effect)
        {
            effectLine = effect switch
            {
                PackBEffect.Ambush => "Тенегран ударил из тени.",
                PackBEffect.Dagger => "На свету кинжал Тенеграна задел вас вскользь.",
                PackBEffect.DeathFlash => "Вспышка Тенеграна скрыла следующий прогноз.",
                PackBEffect.Bite => "Каменная статуя ожила и укусила.",
                PackBEffect.Claws => "Горгулья ударила когтями после укуса.",
                PackBEffect.Shock => "Огонёк ударил током.",
                PackBEffect.LifeDrain => "Огонёк вытянул энергию и восстановил здоровье.",
                _ => effectLine
            };
        }

        void Bid(bool memory)
        {
            if (!auctionOpen || medallion || energy <= 0) return;
            if (memory)
            {
                if (memories < 1 || energy <= 5) return;
                memories--;
                energy -= 5;
            }
            else
            {
                if (coins < 3) return;
                coins -= 3;
            }
            medallion = true;
            auctionOpen = false;
            marks[Auction].gameObject.SetActive(false);
            message = "Клинк отдал медальон. На внутренней стороне — метка печати и след старой ставки.";
            RefreshInterface();
        }

        void Rest()
        {
            if (!Bright(player) || coins == 0 || energy >= MaxEnergy) return;
            coins--;
            energy = Mathf.Min(MaxEnergy, energy + 6);
            message = "Вы зажгли лампу и восстановили 6 энергии.";
            RefreshInterface();
        }

        void EnterHeart()
        {
            if (player != Exit || energy == 0) return;
            Witnesses = collected.Count + (medallion ? 1 : 0);
            GoTo("Cutscene_Heart");
        }

        void BuildInterface()
        {
            var root = GambitHud.Create(transform);
            var right = new Vector2(1, .5f);
            var panel = GambitHud.Box(root, "Expedition panel", right, right, right, new Vector2(-12, 0),
                new Vector2(396, 690), GambitHud.Ink);
            var corner = new Vector2(0, 1);
            GambitHud.Box(panel, "Brass divider", corner, corner, corner, new Vector2(23, -108),
                new Vector2(350, 1f), GambitHud.Brass);
            Text Add(string name, float top, float height, int size, Color color) =>
                GambitHud.Label(panel, name, "", corner, new Vector2(23, -top), new Vector2(350, height), size, color);
            Button AddAction(string text, float top, Action action, float height = 42f, float left = 23f, float width = 350f) =>
                GambitHud.Action(panel, text, corner, new Vector2(left, -top), new Vector2(width, height), () => action());

            title = Add("Title", 18, 48, 31, GambitHud.Paper);
            resources = Add("Resources", 71, 28, 16, GambitHud.Muted);
            algorithm = Add("Prediction", 122, 36, 20, GambitHud.Brass);
            witness = Add("Testimony", 160, 30, 17, GambitHud.Muted);
            description = Add("Description", 201, 109, 20, GambitHud.Paper);
            effects = Add("Combat", 312, 60, 17, GambitHud.Muted);
            section = Add("Navigation or auction", 379, 38, 17, GambitHud.Brass);

            steps = new Button[4];
            for (int i = 0; i < steps.Length; ++i)
            {
                int direction = i;
                steps[i] = AddAction(Names[i], 425 + i / 2 * 49, () => Step(direction), 42, 23 + i % 2 * 179, 171);
            }
            attack = AddAction("Бросок атаки", 525, () => Strike(Target()));
            attackCaption = attack.GetComponentInChildren<Text>();
            rest = AddAction("Зажечь лампу · 1 монета", 575, Rest);
            enter = AddAction("Открыть Сердце", 575, EnterHeart);
            buyCoins = AddAction("Перебить ставку · 3 монеты", 424, () => Bid(false));
            buyMemory = AddAction("Ставка · воспоминание и 5 энергии", 475, () => Bid(true));
            leaveAuction = AddAction("Выйти из торгов", 526, () =>
            {
                auctionOpen = false;
                RefreshInterface();
            });
            compare = AddAction("Сопоставить показания · 4 улики", 329, () => Review(true), 51);
            defer = AddAction("Сохранить вопрос открытым", 391, () => Review(false));
            restart = AddAction("Повторить спуск", 329, () =>
            {
                if (Reviewing) GoTo("Cutscene_Prologue");
                else GoTo(TrialScene);
            });
            menu = AddAction("В главное меню", 381, () => SceneManager.LoadScene("Ride"));
        }

        void RefreshInterface()
        {
            bool exploring = !Reviewing && energy > 0;
            bool moving = exploring && !auctionOpen;
            title.text = Reviewing ? "Алиби капитана" : exploring ? "Спуск к Сердцу" : "Силы иссякли";
            resources.text = exploring ? $"Энергия {energy}/{MaxEnergy}     Монеты {coins}     Память {memories}" : "";
            algorithm.text = exploring ? Prediction() : "";
            witness.text = exploring ? $"Свидетель  ·  {collected.Count + (medallion ? 1 : 0)} улик" : "";
            description.text = Reviewing && !finished
                ? $"Улик собрано: {Witnesses}. Глаз винит капитана. Какими показаниями воспользуется команда?"
                : energy <= 0 ? "Глаз удерживает вас у порога. Начните спуск снова." : message;
            effects.text = exploring ? effectLine : "";
            section.text = exploring
                ? auctionOpen ? "Аукцион Клинка · чужая ставка 2 монеты" : "Бирюза — показания. Золото — аукцион."
                : "";

            for (int i = 0; i < steps.Length; ++i)
            {
                var dir = Directions[i];
                steps[i].gameObject.SetActive(moving);
                steps[i].interactable = Valid(new Cell(player.Col + dir.Col, player.Row + dir.Row));
            }
            var enemy = moving ? Target() : null;
            attack.gameObject.SetActive(enemy);
            if (enemy) attackCaption.text = "Бросок атаки · " + enemy.Stats.displayName;
            enter.gameObject.SetActive(moving && player == Exit);
            rest.gameObject.SetActive(moving && player != Exit && Bright(player) && coins > 0 && energy < MaxEnergy);
            buyCoins.gameObject.SetActive(exploring && auctionOpen);
            buyCoins.interactable = coins >= 3;
            buyMemory.gameObject.SetActive(exploring && auctionOpen);
            buyMemory.interactable = memories > 0 && energy > 5;
            leaveAuction.gameObject.SetActive(exploring && auctionOpen);
            compare.gameObject.SetActive(Reviewing && !finished);
            compare.interactable = Witnesses >= 4;
            defer.gameObject.SetActive(Reviewing && !finished);
            restart.gameObject.SetActive(energy <= 0 || (Reviewing && finished));
            menu.gameObject.SetActive(Reviewing && finished && Application.CanStreamedLevelBeLoaded("Ride"));
        }

        string Prediction()
        {
            if (encounter.HintsHidden) return "Алгоритм  ·  прогноз скрыт";
            return lastDirection < 0 ? "Алгоритм  ·  ждёт первого хода" : "Алгоритм  ·  " + Names[lastDirection];
        }

        void Review(bool compareTestimonies)
        {
            if (!Reviewing || finished || (compareTestimonies && Witnesses < 4)) return;
            finished = true;
            message = compareTestimonies
                ? "Показания сходятся на закрытии печати, но расходятся на том, чьим было решение. Команда сохраняет улики для последнего броска."
                : "Вы сохраняете обе версии. Решение о судьбе печати команда примет после последнего броска.";
            RefreshInterface();
        }

        internal static void GoTo(string scene)
        {
#if UNITY_EDITOR
            if (!Application.CanStreamedLevelBeLoaded(scene))
            {
                UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(
                    "Assets/_Project/Scenes/" + scene + ".unity", new LoadSceneParameters(LoadSceneMode.Single));
                return;
            }
#endif
            SceneManager.LoadScene(scene);
        }

        void OnDestroy()
        {
            if (encounter != null)
            {
                encounter.Effect -= OnEffect;
                encounter.Dispose();
            }
            stage?.Release();
        }
    }
}
