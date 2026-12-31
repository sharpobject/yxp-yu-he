// Standalone simulation only. No game installation or connection required.
using static CardPosition;
enum CardPosition { Hand, Used, Relic1, Relic2, Relic3, Relic5, Talent199, YuanGuRongLu, YuanGuXingTu, DreamXiuWeiCunQu }
enum Subcategory { InvalidSubcategory, ZhuanHuan }
enum SceneType { 修炼阶段, 斗法阶段 }
enum SimpleClientPactType { Invalid, GameStatusReq }
enum CardOperation { Invalid, CardOperationXiuWeiCunQu }
enum RelicOperation { Invalid, RelicOperationVote, RelicOperationXiuWeiCunQu }
class SimpleClientPact { public SimpleClientPactType type; }
class CardOperationReq {
    public CardOperation operation;
    public CardPosition useCase;
    public List<int> operationParams = new();
}
class RelicOperationReq {
    public RelicOperation operation;
    public List<int> operationParams = new();
}
class CardOperationResp { public CardOperation operation; }
class RelicOperationResp { public RelicOperation operation; }
class MoveCardReq {
    public CardPosition srcPos, dstPos;
    public int srcIndex, dstIndex;
}
class Response { public bool isSucceed; }
class GameStatus {
    public GameStatus playerPrivateData => this;
    public int round = 8;
    public string uid = GameClientUtil.uid;
    public List<int> handCards = new();
    public bool SelfIsPlayer() => true;
    public bool SelfAlive() => true;
}
class BattleManager {
    public static BattleManager Instance;
    public SceneType currentScene = SceneType.修炼阶段;
    public GameStatus currentGameStatus = new();
    public bool isSpectating = false, isRealtimeSpectating = false, selfHasShowSettled = false;
    public int refreshes;
    public void GameStatusReq(bool useBlock = true, Action onSuccess = null) => refreshes++;
}
static class BlockPanel {
    public static int depth;
    public static void ActiveDelayFadeIn() => depth++;
    public static void Deactive() => depth--;
}
static class ILRPanelBase {
    public static BattlePanel battle;
    public static T FindILRPanel<T>() where T : class => battle as T;
}
class BattlePanel {
    public CardPanel cards = new();
    public Dictionary<CardPosition, int[]> storage = new();
    public T FindILRSubPanel<T>() where T : class => cards as T;
}
static class FeatherStoragePayload {
    public static int Stored(BattlePanel battle, CardPosition zone, int slot) =>
        battle.storage.TryGetValue(zone, out var ids) && slot >= 0 && slot < ids.Length ? ids[slot] : -1;
}
class CardConfig { public Subcategory subcategory; }
static class CardFactory {
    public static CardConfig FindCardConfig(int id) => new() {
        subcategory = id == 11000025 ? Subcategory.ZhuanHuan : Subcategory.InvalidSubcategory
    };
}
class CardInfo { public CardPosition position; public int index, id; }
class CardItem {
    public CardUseType useType;
    public static CardItem draggingCard;
    public bool interactable = true;
    public CardInfo cardInfo;
    public CardItem(CardPosition zone, int slot, int id) {
        cardInfo = new() { position = zone, index = slot, id = id };
    }
}
class CardPanel {
    public List<CardItem> hand = new(), used = new();
    public List<CardItem> GetHandCards() => hand;
    public List<CardItem> GetUsedCards() => used;
    public int reloads;
    public void ReloadCardOrder() => reloads++;
}
static class GameClientUtil {
    public const string uid = "self";
    public static GameClient client;
    public static bool isReconnectingToRoom = false;
}

// Keep one room send pending until the test completes it. Decode the move from
// its actual request family so the wrong opcode, zone or payload length fails.
record struct Move(CardPosition From, int Index, CardPosition To, int Slot) {
    public static readonly Move Snapshot = new(Hand, -1, Hand, -1);
}
class GameClient {
    public List<Move> sent = new();
    public Action<object> pending;
    Task<T> Send<T>(Move move) {
        if (pending != null) throw new Exception("Sent before the previous reply");
        var result = new TaskCompletionSource<T>();
        sent.Add(move);
        pending = reply => {
            pending = null;
            result.SetResult((T)reply);
        };
        return result.Task;
    }
    public Task<Response> SendRoomMessageAsync(MoveCardReq req) {
        if (req.srcPos is not (Hand or Used) || req.dstPos is not (Hand or Used))
            throw new Exception("Storage sent as a deck move");
        return Send<Response>(new(req.srcPos, req.srcIndex, req.dstPos, req.dstIndex));
    }
    public Task<T> SendRoomMessageForILRAsync<T>(object req, bool useBlock = true, float timeout = 10f,
                                                 bool ignoreFail = false) {
        if (useBlock) throw new Exception("Nested input block");
        if (req is SimpleClientPact { type: SimpleClientPactType.GameStatusReq })
            return Send<T>(Move.Snapshot);
        bool relic = req is RelicOperationReq;
        var args = req switch {
            RelicOperationReq {operation: RelicOperation.RelicOperationXiuWeiCunQu} r => r.operationParams,
            CardOperationReq {operation: CardOperation.CardOperationXiuWeiCunQu} c => c.operationParams,
            _ => throw new Exception("Wrong storage operation")
        };
        var src = (CardPosition)args[0];
        var dst = (CardPosition)args[2];
        var store = src == Hand ? dst : src;
        if (args.Count != (src == Hand ? 4 : 3) || (src == Hand) == (dst == Hand) ||
            relic != (store is Relic1 or Relic5) || (req is CardOperationReq op && op.useCase != store))
            throw new Exception("Wrong storage parameters");
        return Send<T>(new(src, args[1], dst, args.Count == 4 ? args[3] : -1));
    }
}

class Cases {
    enum Reply { Success, Failure, NewRound, Reconnect, WrongSource, WrongTarget, WrongOwner, WrongOperation }
    static int successes, failures, interruptions, mismatches;
    static readonly CardPosition[] zones = { Hand, Used, Relic1, Relic5, Talent199, YuanGuRongLu, DreamXiuWeiCunQu };
    static object Accept(CardPosition zone) => zone switch {
        Hand or Used => new Response { isSucceed = true },
        Relic1 or Relic5 => new RelicOperationResp { operation = RelicOperation.RelicOperationXiuWeiCunQu },
        _ => new CardOperationResp { operation = CardOperation.CardOperationXiuWeiCunQu }
    };

    static void Exercise(CardPosition target, CardPosition cost, int id, int feather,
                         bool empty = false, bool reverseSlots = false) {
        const int linked = 11000026;
        int t = target == Used ? 6 : target == Hand ? 2 : 1;
        int c = cost == Used ? 4 : cost == Hand ? 1 : 0;
        if (reverseSlots) (t, c) = (c, t);
        var battle = ILRPanelBase.battle = new();
        var panel = battle.cards;
        // Use sparse deck slots and unrelated cards on both sides of a hand input.
        int[] initial = empty ? Array.Empty<int>() : new[] { 1000017, 1000009, 1000013, 1000001 };
        for (int i = 0; i < initial.Length; i++) panel.hand.Add(new(Hand, i, initial[i]));
        panel.used.Add(new(Used, 3, 1000040));
        foreach (var zone in zones.Skip(2)) battle.storage[zone] = new int[2];
        void Place(CardPosition zone, int slot, int value) {
            if (zone == Hand) panel.hand[slot].cardInfo.id = value;
            else if (zone == Used) panel.used.Add(new(zone, slot, value));
            else battle.storage[zone][slot] = value;
        }
        Place(target, t, id);
        Place(cost, c, feather);
        if (target == cost && id == feather) {
            var manager = BattleManager.Instance = new();
            var client = GameClientUtil.client = new();
            FeatherUpgradePayload.Upgrade(panel, target, t, id, target, t, id);
            if (client.sent.Count != 0 || BlockPanel.depth != 0 || manager.refreshes != 0 || panel.reloads != 1)
                throw new Exception($"A single {target} slot cannot supply both Feathers");
        }
        if (FeatherUpgradePayload.Matches(panel, target, t, id + 10000) ||
            FeatherUpgradePayload.Matches(panel, cost, 99, feather))
            throw new Exception("A replaced card or missing storage slot still matched");
        var hand = panel.hand.Select(card => card.cardInfo.id).ToList();
        var steps = new List<(Move move, object reply)>();
        // Derive indices by actually appending and consuming entries. A switch
        // flips on each removal from the deck, never on return or storage moves.
        int Take(CardPosition zone, int slot, int value) {
            if (zone == Hand) return slot;
            steps.Add((new(zone, slot, Hand, -1), Accept(zone)));
            if (zone == Used && value is 11000025 or linked)
                value = value == linked ? 11000025 : linked;
            hand.Add(value);
            return hand.Count - 1;
        }
        int Put(CardPosition zone, int slot, int index) {
            steps.Add((new(Hand, index, zone, slot), Accept(zone)));
            int value = hand[index];
            hand.RemoveAt(index);
            return value;
        }
        void Snapshot() => steps.Add((Move.Snapshot, new GameStatus { handCards = new(hand) }));
        int src = Take(cost, c, feather);
        int dst = Take(target, t, id);
        if (hand[dst] == linked) dst = Take(target, t, Put(target, t, dst));
        Snapshot();
        steps.Add((new(Hand, src, Hand, dst), Accept(Hand)));
        hand[dst] += 10000;
        hand.RemoveAt(src);
        if (target != Hand) {
            Snapshot();
            int restored = Put(target, t, hand.Count - 1);
            if (restored != id + 10000) throw new Exception("Wrong final face");
        }

        var before = panel.hand.Concat(panel.used).Select(card => (card.cardInfo.position,
                     card.cardInfo.index, card.cardInfo.id)).ToArray();
        void Run(Reply kind, int stop) {
            string where = $"{target}[{t}] {id} with {cost}[{c}] {feather}, {kind} step {stop}";
            void Check(bool condition, string message) {
                if (!condition) throw new Exception($"{where}: {message}");
            }
            var manager = BattleManager.Instance = new();
            var client = GameClientUtil.client = new();
            panel.reloads = 0;
            FeatherUpgradePayload.Upgrade(panel, target, t, id, cost, c, feather);
            for (int i = 0; i <= stop; i++) {
                var (expected, reply) = steps[i];
                Check(client.pending != null && client.sent.Count == i + 1 &&
                      client.sent[i] == expected, $"Expected {expected} at {i}, saw {client.sent.LastOrDefault()}");
                Check(BlockPanel.depth == 1 && manager.refreshes == 0 && panel.reloads == 0,
                      "Premature refresh or input unblock");
                Check(panel.hand.Concat(panel.used).Select(card => (card.cardInfo.position,
                      card.cardInfo.index, card.cardInfo.id)).SequenceEqual(before),
                      "Displayed an intermediate move or face");
                if (i == stop) switch (kind) {
                    case Reply.Failure:
                        reply = reply is Response ? new Response() : null;
                        break;
                    case Reply.NewRound:
                        manager.currentGameStatus.round++;
                        break;
                    case Reply.Reconnect:
                        GameClientUtil.isReconnectingToRoom = true;
                        break;
                    case Reply.WrongOwner:
                        reply = new GameStatus { uid = "other", handCards = ((GameStatus)reply).handCards };
                        break;
                    case Reply.WrongSource:
                    case Reply.WrongTarget:
                        var wrong = new GameStatus { handCards = new(((GameStatus)reply).handCards) };
                        var next = steps[i + 1].move;
                        // A failed merge can leave the old Lv2 in the slot where
                        // we expect the Lv3. Do not restore that stale copy.
                        wrong.handCards[kind == Reply.WrongSource ? next.Index : next.Slot] =
                            next.To != Hand && id == 10381 ? 10381 : 1000003;
                        reply = wrong;
                        break;
                    case Reply.WrongOperation:
                        reply = reply is CardOperationResp ? new CardOperationResp() : new RelicOperationResp();
                        break;
                }
                client.pending(reply);
            }
            GameClientUtil.isReconnectingToRoom = false;
            Check(client.pending == null && client.sent.Count == stop + 1, "Unexpected follow-up move");
            Check(BlockPanel.depth == 0, "Input remained blocked");
            Check(manager.refreshes == (kind == Reply.Success ? 1 : 0), "Wrong final refresh count");
            Check(panel.reloads == (kind is Reply.Success or Reply.NewRound or Reply.Reconnect ? 0 : 1),
                  "Wrong recovery count");
        }
        Run(Reply.Success, steps.Count - 1);
        successes++;
        for (int i = 0; i < steps.Count; ++i) {
            Run(Reply.Failure, i);
            failures++;
            Run(Reply.NewRound, i);
            Run(Reply.Reconnect, i);
            interruptions += 2;
            if (steps[i].reply is GameStatus) {
                Run(Reply.WrongSource, i);
                Run(Reply.WrongOwner, i);
                mismatches += 2;
                if (steps[i + 1].move.To == Hand) {
                    Run(Reply.WrongTarget, i);
                    mismatches++;
                }
            }
            if (steps[i].reply is RelicOperationResp or CardOperationResp) {
                Run(Reply.WrongOperation, i);
                mismatches++;
            }
        }
    }

    public static void Main() {
        MoveHooks.Install(new Yx.ModSdk.ModContext());
        foreach (var target in zones)
        foreach (var cost in zones) {
            // Exercise the move sequencer with two identical IDs, including
            // the cost on either side. The picker normally delegates two
            // in-hand cards to the game's TryUpgradeHandCard.
            Exercise(target, cost, 10381, 10381);
            if (target == cost) Exercise(target, cost, 10381, 10381, reverseSlots: true);
            if (target == Hand && cost == Hand) continue;
            Exercise(target, cost, 10000039, 10381);
            Exercise(target, cost, 11000025, 20381);
            if (target != Hand && cost != Hand) Exercise(target, cost, 10381, 10381, empty: true);
        }
        Console.WriteLine($"Spirit Feather: {successes} upgrades, {failures} failed sends or missing replies, " +
                          $"{interruptions} round changes or reconnects, {mismatches} incorrect snapshots or operations");
    }
}

static class FortuneSwitchPayload {
    public static bool IsSwitch(CardItem card) => throw new Exception("Unexpected Switch lookup");
    public static void Click(CardItem card, UnityEngine.EventSystems.PointerEventData pointer, BattlePanel battle) =>
        throw new Exception("Unexpected flip");
    public static void Remove(CardPanel panel, CardItem card) => throw new Exception("Unexpected removal");
}
