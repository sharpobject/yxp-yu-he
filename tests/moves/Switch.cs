// Standalone simulation only. No game installation or connection required.
using UnityEngine.EventSystems;
using Yx.Shared;
using Yx.ModSdk;

enum Career { InvalidCareer, MingLiShi }
enum Subcategory { InvalidSubcategory, ZhuanHuan }
enum CardPosition { Hand, Used }
enum GameMode { Normal, TA27Mode, ReviewMode }
enum SceneType { 修炼阶段, 斗法阶段 }
class CardConfig {
    public Career career = Career.MingLiShi;
    public Subcategory subcategory = Subcategory.ZhuanHuan;
    public int id, linkageId;
}
class CardInfo {
    public int id, index;
    public CardPosition position;
}
class MoveCardReq {
    public CardPosition srcPos, dstPos;
    public int srcIndex, dstIndex;
}
class Response { public bool isSucceed; }
class GameClient {
    public readonly List<(CardPosition, int, CardPosition, int)> moves = new();
    public TaskCompletionSource<Response> pending;
    public Task<Response> SendRoomMessageAsync(MoveCardReq request) {
        if (pending != null) throw new Exception("Sent before previous reply");
        moves.Add((request.srcPos, request.srcIndex, request.dstPos, request.dstIndex));
        pending = new();
        return pending.Task;
    }
    public void Reply(bool success) {
        var reply = pending;
        pending = null;
        reply.SetResult(new Response { isSucceed = success });
    }
}
static class GameClientUtil {
    public const string uid = "self";
    public static GameClient client;
    public static bool isReconnectingToRoom = false;
}
class GameStatus {
    public GameStatus playerPrivateData => this;
    public int round = 8;
    public string uid = "self";
    public bool playing = true;
    public bool SelfIsPlayer() => playing;
    public bool SelfAlive() => true;
}
class BattleManager {
    public static BattleManager Instance = new();
    public bool selfHasShowSettled, isSpectating, isRealtimeSpectating;
    public GameMode gameMode;
    public SceneType currentScene = SceneType.修炼阶段;
    public GameStatus currentGameStatus = new();
}
static class BlockPanel {
    public static int depth;
    public static void ActiveDelayFadeIn() => depth++;
    public static void Deactive() => depth--;
}
static class ILRPanelBase {
    public static BattlePanel battle;
    public static TooltipsPanel tips = new();
    public static T FindILRPanel<T>() where T : class => tips as T ?? battle as T;
}
class TooltipsPanel {
    public CardDetailPanel detail = new();
    public T FindILRSubPanel<T>() where T : class => detail as T;
}
class CardDetailPanel {
    public CardDetailPanel panel => this;
    public bool isShow;
}
class BattlePanel {
    public CardPanel cards = new();
    public T FindILRSubPanel<T>() where T : class => cards as T;
}
class CardItem {
    public CardUseType useType;
    public static CardItem draggingCard;
    public CardInfo cardInfo;
    public CardConfig cardConfig;
    public int skinId = 23;
    public bool interactable = true;
    public List<bool> flips = new();
    public CardItem(int id, int other, int index, CardPosition position) {
        cardInfo = new() { id = id, index = index, position = position };
        cardConfig = new() { id = id, linkageId = other };
    }
    public void ResetMoveableRect() {}
    public int resets;
    public void ResetLocation() => resets++;
    public void ShowKeywordsDesc(bool isShow) {}
    public Task FlipCardFace(bool faceDown, bool useTween, float tweenDuration, bool rotateMoveableTransform) {
        flips.Add(faceDown);
        return Task.CompletedTask;
    }
    public void InitData(CardInfo info, int skin, GameStatus status) {
        if (info != cardInfo || info.id != cardConfig.linkageId || skin != skinId)
            throw new Exception("Changed card, skin or linked face");
        cardConfig = new() { id = info.id, linkageId = cardConfig.id };
    }
}
class CardScroll {
    public CardScroll cardScrollBehaviour => this;
    public List<int> changes = new();
    public void OnCardGridChanged(int slot) => changes.Add(slot);
}
static class EngravingPayload {
    public static void Moved(CardPanel cards) => cards.engravingChecks++;
}
class CardPanel {
    readonly List<CardItem> m_HandCards = new(), m_UsedCards = new();
    public List<CardItem> GetHandCards() => m_HandCards;
    public List<CardItem> GetUsedCards() => m_UsedCards;
    public void LocalMoveToHand(CardItem card) {
        if (!m_UsedCards.Remove(card)) throw new Exception("Card already removed");
        card.cardInfo.index = m_HandCards.Count;
        card.cardInfo.position = CardPosition.Hand;
        m_HandCards.Add(card);
        SortHandCards();
        removals++;
    }
    public CardItem[] visible;
    public CardScroll cardScroll = new();
    public int reloads, removals, ordinary, engravingChecks;
    public void ReloadCardOrder() => reloads++;
    public void MoveToHand(CardItem card) => ordinary++;
    public void RefreshCardDes() {}
    public void SortHandCards() => visible = m_HandCards.OrderBy(c => c.cardInfo.id).ToArray();
}

static class Dispatch {
    static readonly ModContext ctx = new();
    static Dispatch() { MoveHooks.Install(ctx); }

    public static bool Click(CardItem card, PointerEventData pointer, BattlePanel panel) {
        ILRPanelBase.battle = panel;
        var h = new HookContext { Instance = card, Args = new object[] { pointer } };
        var count = GameClientUtil.client.moves.Count;
        if (!ctx.pre["OnPointerClick"](h)) throw new Exception("Native click suppressed");
        ctx.post["OnPointerClick"](h);
        // Dispatching a duplicate postfix must never spend another card.
        ctx.post["OnPointerClick"](h);
        return GameClientUtil.client.moves.Count > count;
    }

    static bool drag;
    public static void Remove(CardPanel panel, CardItem card) {
        drag = !drag;
        string method = drag ? "OnEndDrag" : "OnPointerClick";
        var input = new PointerEventData {
            button = drag ? PointerEventData.InputButton.Left : PointerEventData.InputButton.Right,
            dragging = drag
        };
        var h = new HookContext { Instance = card, Args = new object[] { input } };
        if (!ctx.pre[method](h)) throw new Exception("Native event suppressed");
        var move = new HookContext { Instance = panel, Args = new object[] { card } };
        if (ctx.pre["MoveToHand"](move)) panel.MoveToHand(card);
        else if (!move.skipped || !MoveHooks.SwitchRemoval(panel)) throw new Exception("Duplicate move");
        ctx.post[method](h);
        if (MoveHooks.SwitchRemoval(panel)) throw new Exception("Stale Switch removal");
    }

    public static void PassThrough(CardPanel panel, CardItem card) {
        var move = new HookContext { Instance = panel, Args = new object[] { card } };
        if (!ctx.pre["MoveToHand"](move) || move.skipped)
            throw new Exception("Intercepted an automatic move");
    }

    public static void Furnace() {
        var panel = ILRPanelBase.battle = new BattlePanel();
        bool called = false;
        var combine = new HookContext {
            Args = new object[] { null, null, null, new Action(() => called = true) }
        };
        if (!ctx.pre["RongLuCombine"](combine) || called || YuHePayload.refreshed != null)
            throw new Exception("Premature refresh");
        ((Action)combine.Args[3])();
        if (!called || YuHePayload.refreshed != panel.cards) throw new Exception("Furnace refresh");
    }
}

class Cases {
    const int Slot = 5;
    static void Check(bool ok, string message) {
        if (!ok) throw new Exception(message);
    }

    static void Run(int id, int linked, bool remove, int fail = 0) {
        var client = GameClientUtil.client = new GameClient();
        var battle = new BattlePanel();
        var panel = battle.cards;
        var card = new CardItem(id, linked, Slot, CardPosition.Used);
        var used = panel.GetUsedCards();
        var hand = panel.GetHandCards();
        used.Add(card);
        // Slot 5 is the only occupied grid. Visual order differs from hand indexes.
        int[] ids = { 2000006, 1000002, 1000001 };
        for (int i = 0; i < ids.Length; i++)
            hand.Add(new CardItem(ids[i], 0, i, CardPosition.Hand));
        panel.SortHandCards();
        var original = hand.ToArray();
        var visible = panel.visible;
        var take = (CardPosition.Used, Slot, CardPosition.Hand, -1);
        var put = (CardPosition.Hand, original.Length, CardPosition.Used, Slot);
        var expected = remove ? new[] { take, put, take } : new[] { take, put };
        if (remove) Dispatch.Remove(panel, card);
        else Check(Dispatch.Click(card, new(), battle), "Left click was ignored");

        int steps = fail == 0 ? expected.Length : fail;
        for (int step = 1; step <= steps; step++) {
            Check(panel.engravingChecks == 0, "Checked Carefree against an intermediate move");
            Check(client.moves.SequenceEqual(expected.Take(step)), $"Incorrect move at {step}");
            Check(BlockPanel.depth == 1, "Expected one block across all moves");
            Check(hand.Take(ids.Length).SequenceEqual(original), "Changed existing hand");
            Check(panel.visible.Where(c => c != card).SequenceEqual(visible), "Changed visible card order");
            Check(card.flips.Count == 0 && card.cardInfo.id == id, "Showed an intermediate face");
            Check(remove ? hand.Last() == card && !used.Any() : used.Single() == card && !card.interactable,
                  "Moved the card between requests");
            client.Reply(step != fail);
        }
        Check(client.pending == null && client.moves.Count == steps, "Sent a move after completion");
        Check(BlockPanel.depth == 0, "Left input blocked");
        Check(panel.reloads == (fail == 0 ? 0 : 1), "Failure should request authoritative order once");
        Check(panel.engravingChecks == (fail == 0 ? 1 : 0), "Unexpected final Carefree check");
        Check(original.Select((c, i) => c.cardInfo.index == i && c.cardInfo.id == ids[i]).All(b => b),
              "Mutated existing hand slots");
        if (fail != 0) {
            Check(!card.flips.Any() && card.interactable && card.cardInfo.id == id, "Flipped on failure");
            return;
        }
        Check(panel.cardScroll.changes.Single() == Slot, "Grid change did not target the original slot");
        Check(card.interactable && panel.ordinary == 0, "Switch left the card disabled or moved it twice");
        if (remove) {
            Check(panel.removals == 1 && hand.SequenceEqual(original.Append(card)) && !used.Any(),
                  "Expected one visible move to hand");
            Check(card.cardInfo.position == CardPosition.Hand && card.cardInfo.index == ids.Length &&
                  card.cardInfo.id == id && !card.flips.Any(), "Removal changed the visible face");
        } else {
            Check(panel.removals == 0 && hand.SequenceEqual(original) && used.Single() == card &&
                  panel.visible == visible,
                  "Flip visibly moved the card");
            Check(card.cardInfo.position == CardPosition.Used && card.cardInfo.index == Slot &&
                  card.cardInfo.id == linked && card.flips.SequenceEqual(new[] { true, false }),
                  "Expected one in-place flip to the linked face");
        }
    }

    static void CheckGuards() {
        var client = GameClientUtil.client = new GameClient();
        var battle = new BattlePanel();
        var manager = BattleManager.Instance;
        var card = new CardItem(11000003, 11000004, Slot, CardPosition.Used);
        void Ignored(string reason, PointerEventData pointer = null) =>
            Check(!Dispatch.Click(card, pointer ?? new(), battle), reason);

        Ignored("Off-grid");
        battle.cards.GetUsedCards().Add(card);
        Dispatch.PassThrough(battle.cards, card);
        Ignored("Right click", new() { button = PointerEventData.InputButton.Right });
        Ignored("Drag", new() { dragging = true });
        ILRPanelBase.tips.detail.isShow = true;
        Ignored("Details panel open");
        ILRPanelBase.tips.detail.isShow = false;
        GameClientUtil.isReconnectingToRoom = true;
        Ignored("Reconnecting");
        Dispatch.Remove(battle.cards, card);
        Check(card.resets == 1, "Reconnect should cancel drag");
        GameClientUtil.isReconnectingToRoom = false;
        manager.isRealtimeSpectating = true;
        Ignored("Live spectator");
        manager.isRealtimeSpectating = false;
        manager.isSpectating = true;
        Ignored("Spectator");
        manager.isSpectating = false;
        manager.gameMode = GameMode.TA27Mode;
        Ignored("TA27");
        manager.gameMode = GameMode.ReviewMode;
        Ignored("Review");
        manager.gameMode = GameMode.Normal;
        manager.currentGameStatus.uid = "other";
        Ignored("Another player");
        manager.currentGameStatus.uid = GameClientUtil.uid;
        card.cardInfo.position = CardPosition.Hand;
        Ignored("Hand card");
        card.cardInfo.position = CardPosition.Used;
        card.cardConfig.subcategory = Subcategory.InvalidSubcategory;
        Ignored("Ordinary card");
        Dispatch.Remove(battle.cards, card);
        Check(battle.cards.ordinary == 1 && !client.moves.Any(), "Ordinary removal did not use native path");
    }

    static void Interrupted(bool remove) {
        var client = GameClientUtil.client = new GameClient();
        var battle = new BattlePanel();
        var card = new CardItem(11000007, 11000008, Slot, CardPosition.Used);
        battle.cards.GetUsedCards().Add(card);
        if (remove) {
            Dispatch.Remove(battle.cards, card);
            battle.cards.GetHandCards().Clear();
        } else {
            Dispatch.Click(card, new(), battle);
            BattleManager.Instance.currentGameStatus.round++;
        }
        client.Reply(true);
        Check(client.moves.Count == 1 && client.pending == null && BlockPanel.depth == 0 &&
              battle.cards.reloads == (remove ? 1 : 0) && !card.flips.Any() && card.interactable,
              "Continued after hand or round changed");
    }

    public static void Main() {
        CheckGuards();
        Dispatch.Furnace();
        Interrupted(true);
        Interrupted(false);
        foreach (int face in new[] { 3, 7, 11, 25, 19 })
        foreach (int rank in new[] { 0, 10000, 20000 })
        foreach (bool remove in new[] { false, true }) {
            int id = 11000000 + face + rank;
            Run(id, id + 1, remove);
            Run(id + 1, id, remove);
        }
        foreach (bool remove in new[] { false, true })
            for (int fail = 1; fail <= (remove ? 3 : 2); fail++)
                Run(11000003, 11000004, remove, fail);
        Console.WriteLine("Fortune Teller: 30 faces, 60 successful actions, 5 failed replies, 2 interruptions, 12 ignored clicks, native fallback");
    }
}
