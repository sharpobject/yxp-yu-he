using System.Globalization;
using Yx.ModSdk;
using Yx.ModSdk.Hooks;
using Yx.Shared;
using I2.Loc;
using Proto;
using UniRx;
using UniRx.Triggers;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

internal sealed class EngravingPayload
{
    // The manager loads us separately, so the active preparation panel owns
    // one set of tabs, indexed just like the game's fixed seasonal fate row.
    static CardPanel tabPanel;
    static EngravingPayload[] tabs;
    static ModContext context;

    internal static void Install(ModContext ctx)
    {
        context = ctx;
        ctx.Hooks.Postfix("SeasonMec_XianMo", "Refresh", 0, h => Refresh((SeasonMec_XianMo)h.Instance));
        ctx.Hooks.Postfix("CardPanel", "RefreshCardDes", 0, h => RefreshWarning((CardPanel)h.Instance));
        ctx.Hooks.Postfix("CardScroll", "RefreshScale", 0, Scroll);
        ctx.Hooks.Postfix("CardScroll", "SetCardGridVisible", 1, Scroll);
        ctx.Hooks.Postfix("CardScroll", "set_isOpen", 1, Scroll);
        ctx.Hooks.Prefix("CardPanel", "MoveToGrid", 2, BeforeMove);
        ctx.Hooks.Postfix("CardPanel", "MoveToGrid", 2, AfterMove);
        ctx.Hooks.Prefix("CardPanel", "MoveToHand", 1, BeforeMove);
        ctx.Hooks.Postfix("CardPanel", "MoveToHand", 1, AfterMove);
        ctx.Hooks.Prefix("CardPanel", "InsertCard", 1, BeforeMove);
        ctx.Hooks.Postfix("CardPanel", "InsertCard", 1, AfterMove);
        ctx.Hooks.Prefix("CardPanel", "ReloadCardOrder", 0, CancelMove);
        ctx.Hooks.Prefix("SelectedXianMoStrategyItem", "OnFuMoEffectSelectGridConfirm", 1, CancelMove);
        ctx.Hooks.Prefix("CardPanel", "OnDestroy", 0, Closing);
    }

    static void Scroll(HookContext h) => ScrollChanged((CardScroll)h.Instance);

    static bool Closing(HookContext h)
    {
        var cards = (CardPanel)h.Instance;
        if (pending != null && pending.cards == cards) StopWaiting();
        if (cards == tabPanel) ClearTabs(false);
        HandCopyPayload.Close(cards);
        return true;
    }

    internal static void Uninstall()
    {
        context = null;
        StopWaiting();
        HandCopyPayload.Close(null);
        ClearTabs(true);
        Release(pullTab);
        Release(warningSprite);
        pullTab = warningSprite = null;
    }

    static void Release(Sprite image)
    {
        if (image == null) return;
        Object.Destroy(image.texture);
        Object.Destroy(image);
    }

    static void ClearTabs(bool resetLayout)
    {
        if (tabs == null) return;
        if (resetLayout && tabPanel.transform != null)
        {
            var battle = ILRPanelBase.FindILRPanel<BattlePanel>();
            var season = Season(battle);
            var rows = season == null ? null : season.m_SelectedXianMoStrategyItems;
            if (rows != null && rows.Count != 0 && battle.FindILRSubPanel<CardPanel>() == tabPanel)
                Arrange(tabPanel, battle.readyLayer.playerSelfInfoItem.transform, rows[0].transform.parent, false);
        }
        for (int i = 0; i < tabs.Length; i++) if (tabs[i] != null) tabs[i].DestroyTab();
        tabs = null;
        tabPanel = null;
    }

    void DestroyTab()
    {
        dragging = false;
        if (frame == null) return;
        frame.gameObject.SetActive(false);
        Object.Destroy(frame.gameObject);
    }

    // MoveToGrid can delegate to InsertCard. In each case the game moves
    // the card locally before its first await. A rejected drop does not
    // change the source position. The input block lasts until the send
    // completes. A failed grid or hand move calls ReloadCardOrder.
    sealed class Move
    {
        internal CardPanel cards;
        internal CardItem card;
        internal CardPosition zone;
        internal int index, round;
        internal GameStatus status;
        internal ISubscription wait;
    }
    static Move pending;

    static bool BeforeMove(HookContext h)
    {
        StopWaiting();
        if (!CanChange() || CarefreeItem() == null) return true;
        var card = (CardItem)h.Args[0];
        var status = BattleManager.Instance.currentGameStatus;
        pending = new Move {
            cards = (CardPanel)h.Instance, card = card,
            zone = card.cardInfo.position, index = card.cardInfo.index,
            status = status, round = status.round
        };
        return true;
    }

    static void AfterMove(HookContext h)
    {
        var move = pending;
        if (move == null || move.wait != null || move.cards != h.Instance) return;
        var info = move.card.cardInfo;
        if (MoveHooks.SwitchRemoval(move.cards) || info == null ||
            (info.position == move.zone && info.index == move.index))
        {
            StopWaiting();
            return;
        }
        // A Switch removal uses a separate sequence which invokes Moved
        // itself after the last send. Normal moves need the final deck,
        // including any cards the game's CheckDeckLimit returned to hand.
        move.wait = context.MainThread.EveryFrame(FinishMove);
    }

    static void FinishMove()
    {
        var move = pending;
        if (move == null) return;
        if (!CanChange() || BattleManager.Instance.currentGameStatus != move.status ||
            move.round != move.status.round || GameClientUtil.client == null ||
            !GameClientUtil.client.isInRoom)
        {
            StopWaiting();
            return;
        }
        if (BlockPanel.GetIsBlocking()) return;
        StopWaiting();
        Moved(move.cards);
    }

    static void StopWaiting()
    {
        if (pending == null) return;
        pending.wait?.Cancel();
        pending = null;
    }

    static bool CancelMove(HookContext h)
    {
        StopWaiting();
        return true;
    }

    const int Carefree = 5001;
    const float FateRowY = -135f;
    const float TabSize = EngravingTabArt.Size;
    static Sprite pullTab;
    static Sprite warningSprite;
    readonly SelectedXianMoStrategyItem item;
    readonly Image frame;
    readonly Image icon;
    Image warning;
    int displayedStrategy;
    bool dragging;

    static SeasonMec_XianMo Season(BattlePanel battle)
    {
        if (battle == null || battle.readyLayer == null) return null;
        var dispatcher = battle.readyLayer.m_SeasonDispatcher;
        return dispatcher == null ? null : dispatcher.m_Mechanism as SeasonMec_XianMo;
    }

    static bool Local()
    {
        var manager = BattleManager.Instance;
        if (manager == null || manager.isSpectating || manager.isRealtimeSpectating ||
            manager.gameMode == GameMode.ReviewMode || manager.gameMode == GameMode.TA27Mode) return false;
        var status = manager.currentGameStatus;
        return status != null && status.playerPrivateData != null && status.SelfIsPlayer() &&
            status.playerPrivateData.uid == GameClientUtil.uid;
    }

    static bool CanChange()
    {
        if (!Local() || GameClientUtil.isReconnectingToRoom) return false;
        var manager = BattleManager.Instance;
        return manager.currentScene == SceneType.修炼阶段 && !manager.selfHasShowSettled &&
            manager.currentGameStatus.SelfAlive();
    }

    static int Slot(SelectedXianMoStrategyItem row)
    {
        row.xianMoData.tempDatas.TryGetValue(row.strategyId, out int slot);
        return slot;
    }

    static bool IsEngraving(SelectedXianMoStrategyItem row)
    {
        return row.gameObject.activeSelf && row.xianMoStrategyConfig != null &&
            row.xianMoStrategyConfig.category == FateStrategyCategory.FuMo &&
            row.xianMoData == BattleManager.Instance.currentGameStatus.playerPrivateData.xianMoData;
    }

    static bool Allowed(SelectedXianMoStrategyItem row, int slot, int unlocked) =>
        slot >= 0 && slot < unlocked &&
        XianMoStrategyFunctions.IsGridInFreeParams(slot, unlocked, row.xianMoStrategyConfig.freeParams);

    static void Assign(SelectedXianMoStrategyItem row, int slot)
    {
        if (!CanChange() || !IsEngraving(row) || Slot(row) == slot) return;
        if (Allowed(row, slot, BattleManager.Instance.currentGameStatus.playerPrivateData.unlockGrids))
            row.OnFuMoEffectSelectGridConfirm(slot);
    }

    static bool FitsCarefree(CardItem card) =>
        card != null && !card.cardConfig.hidden && card.cardConfig.level == Level.LianQi;

    static SelectedXianMoStrategyItem CarefreeItem()
    {
        var season = Season(ILRPanelBase.FindILRPanel<BattlePanel>());
        if (season == null) return null;
        var rows = season.m_SelectedXianMoStrategyItems;
        if (rows == null) return null;
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            if (row.strategyId == Carefree && IsEngraving(row)) return row;
        }
        return null;
    }

    // A grid replacement or insertion may change several slots at once.
    // The final used-card list is sparse and ordered by placement time.
    public static void Moved(CardPanel cards)
    {
        if (!CanChange()) return;
        var row = CarefreeItem();
        if (row == null) return;
        int target = -1;
        var used = cards.GetUsedCards();
        for (int j = 0; j < used.Count; j++)
        {
            var card = used[j];
            if (!FitsCarefree(card)) continue;
            if (target >= 0) return;
            target = card.cardInfo.index;
        }
        if (target >= 0) Assign(row, target);
    }

    // A refresh can change the marked card without a successful move request.
    // Read the grid under the tab without moving it or interrupting a drag.
    public static void RefreshWarning(CardPanel cards)
    {
        if (!Local()) return;
        var row = CarefreeItem();
        if (row == null) return;
        if (cards != tabPanel || tabs == null) return;
        EngravingPayload tab = null;
        for (int i = 0; i < tabs.Length; ++i)
            if (tabs[i] != null && tabs[i].item == row) { tab = tabs[i]; break; }
        if (tab == null || tab.dragging || tab.frame == null || !tab.frame.gameObject.activeSelf) return;
        int slot = Slot(row);
        var grids = cards.GetCardGrids();
        if (slot >= 0 && slot < grids.Count) tab.Warning(!FitsCarefree(grids[slot].GetCard()));
    }

    static Sprite Print(string data, int pixels)
    {
        var texture = new Texture2D(pixels, pixels, TextureFormat.RGBA32, false);
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.LoadRawTextureData(System.Convert.FromBase64String(data));
        texture.Apply(false, true);
        return Sprite.Create(texture, new Rect(0, 0, pixels, pixels), new Vector2(.5f, .5f),
            100f, 0, SpriteMeshType.FullRect);
    }

    void Warning(bool show)
    {
        if (warning == null)
        {
            if (!show) return;
            if (warningSprite == null) warningSprite = Print(EngravingTabArt.Warning, EngravingTabArt.WarningPixels);
            warning = new GameObject("CarefreeWarning").AddComponent<Image>();
            warning.rectTransform.SetParent(frame.transform, false);
            warning.rectTransform.sizeDelta = new Vector2(EngravingTabArt.WarningSize, EngravingTabArt.WarningSize);
            warning.rectTransform.anchoredPosition = new Vector2(20f, -20f);
            warning.sprite = warningSprite;
            warning.raycastTarget = false;
            frame.OnPointerEnterAsObservable().Subscribe(ExplainWarning).AddTo(frame);
        }
        if (warning.gameObject.activeSelf != show) warning.gameObject.SetActive(show);
    }

    void ExplainWarning(PointerEventData data)
    {
        if (dragging || !warning.gameObject.activeSelf || CardItem.draggingCard != null) return;
        var grids = ILRPanelBase.FindILRPanel<BattlePanel>().FindILRSubPanel<CardPanel>().GetCardGrids();
        var language = InternalSettingsManager.settings.language;
        bool en = language == LanguageType.English, tw = language == LanguageType.繁體中文;
        string slots = "";
        int unlocked = BattleManager.Instance.currentGameStatus.playerPrivateData.unlockGrids;
        for (int i = 0; i < grids.Count && i < unlocked; i++)
            if (FitsCarefree(grids[i].GetCard()))
                slots += (slots.Length == 0 ? "" : en ? ", " : "、") + (i + 1).ToString(CultureInfo.InvariantCulture);
        string reason = en ? "Needs a regular Meditation card." : tw ? "需要煉氣期常規牌。" : "需要炼气期常规牌。";
        if (slots.Length != 0)
            reason += (en ? "\nEligible slots  " : "可用卡位  ") + slots;
        ILRPanelBase.FindILRPanel<TooltipsPanel>()?.FindILRSubPanel<TalentDescriptionPanel>()?.ShowBox(
            frame.rectTransform, item.nameLabel.text, reason, item.xianMoStrategyConfig.GetKeywordsDesc(), TooltipBoxAlignment.Left);
    }

    EngravingPayload(SelectedXianMoStrategyItem row, Transform parent)
    {
        item = row;
        var source = row.transform.Find("XianMoStrategyIconItem");
        frame = new GameObject().AddComponent<Image>();
        frame.rectTransform.SetParent(parent, false);
        frame.rectTransform.sizeDelta = new Vector2(TabSize, TabSize);
        if (pullTab == null) pullTab = Print(EngravingTabArt.Tab, EngravingTabArt.Pixels);
        frame.sprite = pullTab;
        frame.raycastTarget = true;
        icon = Object.Instantiate(source.Find("CommonIcon").GetComponent<Image>(), frame.transform, false);
        icon.rectTransform.sizeDelta = new Vector2(-18f, -18f);
        icon.rectTransform.anchoredPosition = new Vector2(0, -1f);
        // A press on either the grip or the icon drags the whole tab.
        icon.raycastTarget = true;
        icon.gameObject.SetActive(true);
        frame.OnBeginDragAsObservable().Subscribe(Begin).AddTo(frame);
        frame.OnDragAsObservable().Subscribe(Drag).AddTo(frame);
        frame.OnEndDragAsObservable().Subscribe(End).AddTo(frame);
    }

    void Art()
    {
        displayedStrategy = item.strategyId;
        frame.name = "Engraving_" + displayedStrategy.ToString(CultureInfo.InvariantCulture);
        var path = item.xianMoStrategyConfig.overrideSpritePath;
        if (string.IsNullOrEmpty(path)) path = XianMoAssetUtil.GetStrategyIconPath(item.strategyId);
        icon.LoadSprite(path, AssetNameUtil.DEFAULT_TALENT_SPRITE_NAME, false, default);
    }

    // A Feather or Tea can arrive after the player picked the engraving.
    public static float MaterialY(ReadyLayer layer)
    {
        var dispatcher = layer.m_SeasonDispatcher;
        var season = dispatcher == null ? null : dispatcher.m_Mechanism as SeasonMec_XianMo;
        var rows = season == null ? null : season.m_SelectedXianMoStrategyItems;
        return rows == null || rows.Count == 0 ? FateRowY :
            ((RectTransform)rows[0].transform.parent).anchoredPosition.y;
    }

    static void SetY(Transform target, float y)
    {
        var rect = (RectTransform)target;
        if (rect != null && rect.anchoredPosition.y != y)
            rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, y);
    }

    static void Arrange(CardPanel cards, Transform self, Transform row, bool hasTab)
    {
        // Leave the scroll and its ornament at the game's own position.
        // The tilted exchange pile has less clearance at the bottom edge.
        const float fateDrop = 57f;
        const float pileDrop = 42f;
        var hand = (RectTransform)cards.GetHanCardContainer();
        float handY = hasTab ? 119f : 150f;
        if (hand != null && hand.anchoredPosition.y != handY)
        {
            var pile = (RectTransform)cards.replaceArea.transform;
            pile.anchoredPosition += new Vector2(0, hasTab ? -pileDrop : pileDrop);
            SetY(hand, handY);
        }
        float y = hasTab ? FateRowY - fateDrop : FateRowY;
        if (((RectTransform)row).anchoredPosition.y != y)
        {
            SetY(row, y);
            SetY(self.Find("SpiritFeatherUpgrade"), y);
            SetY(self.Find("SpringCourseTeaUpgrade"), y);
        }
    }

    // Tuck the straight edge into the bottom border of the card slot.
    static Vector3 At(CardGrid grid, float offset)
    {
        var rect = (RectTransform)grid.transform;
        return rect.TransformPoint(new Vector3(rect.rect.center.x + offset, rect.rect.yMin - 27f, 0));
    }

    public static void Refresh(SeasonMec_XianMo season)
    {
        var rows = season.m_SelectedXianMoStrategyItems;
        if (rows == null || rows.Count == 0) return;
        var battle = ILRPanelBase.FindILRPanel<BattlePanel>();
        var cards = battle?.FindILRSubPanel<CardPanel>();
        var grids = cards?.GetCardGrids();
        var scroll = cards?.cardScroll;
        bool local = grids != null && scroll != null && Local() && season.gameObject.activeSelf;
        if (tabs != null && (tabPanel != cards || tabs.Length != rows.Count))
            ClearTabs(false);
        bool hasTab = false;
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var tab = tabs == null ? null : tabs[i];
            if (tab != null && (tab.item != row || tab.frame == null))
            {
                tab.DestroyTab();
                tabs[i] = tab = null;
            }
            int slot = local && IsEngraving(row) ? Slot(row) : -1;
            bool placed = slot >= 0 && slot < grids.Count;
            if (placed && !hasTab)
            {
                Arrange(cards, battle.readyLayer.playerSelfInfoItem.transform, row.transform.parent, true);
                hasTab = true;
            }
            if (!placed || !scroll.isOpen || !scroll.cardScrollVisibleLogic)
            {
                if (tab != null)
                {
                    tab.dragging = false;
                    tab.frame.gameObject.SetActive(false);
                }
                continue;
            }
            if (tab == null)
            {
                tab = new EngravingPayload(row, battle.readyLayer.playerSelfInfoItem.transform);
                if (tabs == null)
                {
                    tabPanel = cards;
                    tabs = new EngravingPayload[rows.Count];
                }
                tabs[i] = tab;
            }
            if (tab.displayedStrategy != row.strategyId) tab.Art();
            // Three different engravings may all be on the same slot.
            int offset = 0;
            for (int j = 0; j < rows.Count; j++)
                if (i != j && IsEngraving(rows[j]) && Slot(rows[j]) == slot)
                    offset += j < i ? 37 : -37;
            tab.dragging = false;
            tab.frame.gameObject.SetActive(true);
            tab.frame.rectTransform.localScale = scroll.transform.localScale;
            tab.frame.transform.position = At(grids[slot], offset);
            tab.Warning(row.strategyId == Carefree && !FitsCarefree(grids[slot].GetCard()));
            // Guard's starting slot works even when it cannot be picked again.
            bool active = row.strategyId == 13008 ||
                Allowed(row, slot, BattleManager.Instance.currentGameStatus.playerPrivateData.unlockGrids);
            tab.icon.color = active ? Color.white : Color.gray;
        }
        if (!hasTab && scroll != null && ((RectTransform)rows[0].transform.parent).anchoredPosition.y != FateRowY)
            Arrange(cards, battle.readyLayer.playerSelfInfoItem.transform, rows[0].transform.parent, false);
    }

    public static void ScrollChanged(CardScroll scroll)
    {
        var battle = ILRPanelBase.FindILRPanel<BattlePanel>();
        var season = Season(battle);
        if (season != null && battle.FindILRSubPanel<CardPanel>()?.cardScroll == scroll)
            Refresh(season);
    }

    void Begin(PointerEventData data)
    {
        if (data.button != PointerEventData.InputButton.Left || CardItem.draggingCard != null ||
            !CanChange() || !IsEngraving(item)) return;
        var cards = ILRPanelBase.FindILRPanel<BattlePanel>().FindILRSubPanel<CardPanel>();
        if (cards.isDealingCards || !cards.GetCanvasGroup().blocksRaycasts) return;
        dragging = true;
        if (warning != null && warning.gameObject.activeSelf)
        {
            ILRPanelBase.FindILRPanel<TooltipsPanel>()?.FindILRSubPanel<TalentDescriptionPanel>()?.Hide();
            Warning(false);
        }
        frame.transform.SetAsLastSibling();
    }

    int Point(PointerEventData data)
    {
        var root = (RectTransform)frame.transform.parent;
        var camera = data.pressEventCamera ?? UIManager.graphicRaycaster.eventCamera;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(root, data.position, camera, out var cursor))
            return -1;
        var pos = frame.transform.localPosition;
        pos.x = cursor.x;
        frame.transform.localPosition = pos;
        var grids = ILRPanelBase.FindILRPanel<BattlePanel>().FindILRSubPanel<CardPanel>().GetCardGrids();
        for (int i = 0; i < grids.Count; i++)
        {
            var grid = (RectTransform)grids[i].transform;
            float x = grid.InverseTransformPoint(frame.transform.position).x;
            if (x >= grid.rect.xMin && x <= grid.rect.xMax) return i;
        }
        return -1;
    }

    void Drag(PointerEventData data)
    {
        if (!dragging) return;
        int slot = Point(data);
        icon.color = Allowed(item, slot, BattleManager.Instance.currentGameStatus.playerPrivateData.unlockGrids)
            ? Color.white : Color.gray;
    }

    void End(PointerEventData data)
    {
        if (!dragging) return;
        dragging = false;
        int slot = Point(data);
        var season = Season(ILRPanelBase.FindILRPanel<BattlePanel>());
        if (season == null) return;
        // Snap back until the stock confirmation receives updated player data.
        Refresh(season);
        Assign(item, slot);
    }
}
