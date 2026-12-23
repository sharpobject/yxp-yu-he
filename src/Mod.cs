using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using Proto;
using UnityEngine;
using Yx.ModSdk;
using Yx.ModSdk.Hooks;
using Yx.Shared;

namespace YuHe
{
    public sealed class Mod : YxMod
    {
        public override void OnLoad(ModContext ctx)
        {
            YuHePayload.Install(ctx);
            MoveHooks.Install(ctx);
            EngravingPayload.Install(ctx);
        }

        public override void OnDisable()
        {
            MoveHooks.Uninstall();
            EngravingPayload.Uninstall();
            YuHePayload.Uninstall();
        }
    }
}

internal static partial class YuHePayload
{
    internal static void Install(ModContext ctx)
    {
        ctx.Hooks.Prefix("CardPanel", "RefreshHandCards", 1, HandReady);
        ctx.Hooks.Postfix("CardPanel", "Refresh", 1, CardsChanged);
        ctx.Hooks.Postfix("CardPanel", "RefreshCardDes", 0, CardsChanged);
        ctx.Hooks.Postfix("CardPanel", "RefreshHandCardsIndex", 0, CardsChanged);
        ctx.Hooks.Postfix("CardPanel", "UpgradeCards", 2, CardsUpgraded);
        ctx.Hooks.Postfix("ReadyLayer", "RefreshMainPlayerInfo", 1, AfterStorage);
        ctx.Hooks.Postfix("YiXianPai.BattleManagerComponents.CommonActionNotifyHandler", "UpgradeCards", 1, CardsUpgraded);
        ctx.Hooks.Postfix("YiXianPai.BattleManagerComponents.CommonActionNotifyHandler", "ChangeCards", 1, CardsUpgraded);
        ctx.Hooks.Prefix("CardPanel", "OnDestroy", 0, Leaving);
        ctx.Hooks.Postfix("ReadyLayer", "OnTimerEnd", 0, EndTurn);
        ctx.Hooks.Prefix("HandCardLayout", "CalculateLayout", 2, Arrange);
        ctx.Hooks.Prefix("CardPanel", "RefineCardAsync", 2, BeforeRefine);
        ctx.Hooks.Prefix("ReplaceArea", "ReplaceCard", 2, BeforeExchange);
        ctx.Hooks.Prefix("CardItem", "CheckRongHui", 2, BeforePair);
        ctx.Hooks.Postfix("CardItem", "CheckRongHui", 2, AfterPair);
        ctx.Hooks.Prefix("CardPanel", "MoveToGrid", 2, BeforeGrid);
        ctx.Hooks.Postfix("CardItem", "CheckUpgradableFX", 0, Highlight);
        ctx.Hooks.Prefix("CardItem", "OnDespawn", 0, ClearGlow);
        ctx.Hooks.Postfix("SelectedXianMoStrategyItem", "Refresh", 0, Frame);
        ctx.Hooks.Postfix("SelectedXianMoStrategyItem", "OnClick", 0, FateClick);
        ctx.Hooks.Prefix("CardSelectionPanel", "Refresh", 1, Choices);
        ctx.Hooks.Postfix("CardSelectionCell", "UpdateContent", 1, Decorate);
        ctx.Hooks.Prefix("CardSelectionPanel", "OnCellClicked", 1, Select);
        ctx.Hooks.Prefix("CardSelectionPanel", "OnConfirmButtonClick", 0, Submit);
        ctx.Hooks.Postfix("TempHidePanelBase", "OnHide", 0, Closed);
    }

    // The game has one local preparation panel, shared across rounds. Retain
    // its buttons only for that panel's lifetime, including on soft disable.
    static void Forget()
    {
        owner = null;
        warned = null;
        attempts = 0;
        sort = null;
        featherButton = teaButton = cancelButton = null;
        pickerPanel = null;
        outputId = confirmations = 0;
    }

    static bool Leaving(HookContext hook)
    {
        if (hook.Instance == owner) Forget();
        return true;
    }

    internal static void Uninstall()
    {
        var cards = owner;
        if (cards == null) { Forget(); return; }
        try
        {
            if (pickerPanel != null && pickerPanel.transform != null && cancelButton != null)
            {
                if (outputId != 0) pickerPanel.Hide();
                Finish(pickerPanel);
                Prepare(pickerPanel);
                Object.Destroy(cancelButton.gameObject);
            }
            if (sort != null)
            {
                if (sort.isOn) sort.isOn = false;
                Object.Destroy(sort.gameObject);
            }
            if (featherButton != null) Object.Destroy(featherButton.gameObject);
            if (teaButton != null) Object.Destroy(teaButton.gameObject);
            var hand = cards.GetHandCards();
            var deck = cards.GetUsedCards();
            for (int i = 0; i < hand.Count; i++) SetAura(hand[i], false);
            for (int i = 0; i < deck.Count; i++) SetAura(deck[i], false);
        }
        finally { Forget(); }
    }

    static bool HandReady(HookContext h)
    {
        var cards = (CardPanel)h.Instance;
        if (owner != cards)
        {
            Forget();
            owner = cards;
        }
        if (cards.m_HandCardLayout != null && cards.replaceArea != null)
            RefreshSortToggle(cards, cards.m_HandCardLayout);
        return true;
    }

    static void CardsChanged(HookContext h) => RefreshMaterials((CardPanel)h.Instance);
    static void AfterStorage(HookContext h) => RefreshMaterials(owner);
    static void CardsUpgraded(HookContext h)
    {
        if (owner == null) return;
        ReorderIfSorted(owner);
        RefreshMaterials(owner);
    }
    static void EndTurn(HookContext h) { if (owner != null) TimeUp(); }
    static bool Arrange(HookContext h)
    {
        var layout = (HandCardLayout)h.Instance;
        if (sort == null || !sort.isOn || !sort.gameObject.activeSelf || layout != owner.m_HandCardLayout) return true;
        var parent = layout.transform;
        int count = (int)h.Args[0];
        if (count <= 0 || parent.childCount == 0) return true;
        var views = new List<Transform>(parent.childCount);
        for (int i = 0; i < parent.childCount; i++) views.Add(parent.GetChild(i));
        if (!OrderHand(layout, views)) return true;
        layout.m_ContainerWidth = layout.m_RectTransform.rect.width;
        for (int i = 0; i < views.Count; i++)
        {
            var card = views[i].GetComponent<ILRComponentBridge>().GetILRObject<CardItem>();
            card.InitParent(parent, layout.defaultRootParent);
            card.InitLocation(layout.CalculatePosition(i, count), layout.CalculateRotaton(i, count), (bool)h.Args[1]);
            if (card.cardInfo.position == CardPosition.Used) card.cardInfo.position = CardPosition.Hand;
        }
        h.Skip(null);
        return false;
    }

    static bool BeforeRefine(HookContext h)
    {
        var panel = (CardPanel)h.Instance;
        var card = (CardItem)h.Args[0];
        if (h.Args[1] != null || panel != owner || card == null ||
            BattleManager.Instance.currentGameStatus == null || BattleManager.Instance.currentGameStatus.ForbidRefineCard() ||
            !panel.refineArea.transform.gameObject.activeSelf || !Protect(card, true)) return true;
        h.Skip(UniTask.FromResult(false));
        card.ResetLocation();
        return false;
    }

    static bool BeforeExchange(HookContext h)
    {
        var area = (ReplaceArea)h.Instance;
        var card = (CardItem)h.Args[0];
        if (owner == null || owner.replaceArea != area || h.Args[1] != null ||
            area.replaceChance == -1 || card == null || card.cardInfo.position != CardPosition.Hand ||
            !Protect(card, false)) return true;
        h.Skip(null);
        card.ResetLocation();
        return false;
    }

    // The native drop loop resolves the hovered hand card before it checks
    // special combinations. Handle that exact pair. A second raycast could
    // block a valid duplicate just because Tea overlaps it in a crowded hand.
    static bool BeforePair(HookContext h)
    {
        var card = (CardItem)h.Instance;
        if (!MoveHooks.PointerOwns(card) || !ProtectedPair(card, (CardItem)h.Args[1])) return true;
        h.Skip(true);
        card.ResetLocation();
        return false;
    }

    static void AfterPair(HookContext h)
    {
        // Preserve the higher-priority native fusions. A handled pair stops
        // the native loop before any recipe or mixed-level payment is sent.
        var card = (CardItem)h.Instance;
        if ((bool)h.Result || !MoveHooks.PointerOwns(card)) return;
        var target = (CardItem)h.Args[1];
        if (CardItem.GetMiJuePillCardId((PlayerSelfInfoItem)h.Args[0], card.cardConfig, target.cardConfig) == 0) return;
        h.Result = true;
        card.ResetLocation();
    }

    static bool BeforeGrid(HookContext h)
    {
        var card = (CardItem)h.Args[0];
        // A picker confirmation also calls MoveToGrid, with no pointer drag.
        if (card == null || CardItem.draggingCard != card ||
            GridDrop((CardPanel)h.Instance, card, (CardGrid)h.Args[1])) return true;
        h.Skip(null);
        return false;
    }

    static void Highlight(HookContext h)
    {
        var card = (CardItem)h.Instance;
        if (card.m_UpgradableFX != null && card.m_UpgradableFX.activeSelf && card.cardInfo.id == Feather2)
            card.m_UpgradableFX.SetActive(false);
    }
    static bool ClearGlow(HookContext h)
    {
        var card = (CardItem)h.Instance;
        if (card == warned) warned = null;
        SetAura(card, false);
        return true;
    }

    static void Frame(HookContext h)
    {
        var item = (SelectedXianMoStrategyItem)h.Instance;
        if (!item.m_IsOpponent) RecipeFrame(item.m_IconItem, item.strategyId);
    }
    static void FateClick(HookContext h)
    {
        var item = (SelectedXianMoStrategyItem)h.Instance;
        if (!item.m_IsOpponent && owner != null) Open(item);
    }

    static bool Choices(HookContext h)
    {
        var panel = (CardSelectionPanel)h.Instance;
        if (!Prepare(panel)) return true;
        h.Skip(null);
        var rows = panel.m_ShowingCellDatas;
        if (rows.Count == 0) return false;
        var grid = panel.m_View;
        var data = rows.ToArray();
        if (panel.m_FirstRefresh && rows.Count < panel.START_AXIS_CELL_COUNT) grid.UpdateContents(data);
        grid.StartAxisCellCount = System.Math.Min(rows.Count, panel.START_AXIS_CELL_COUNT);
        grid.UpdateContents(data);
        grid.JumpTo(0);
        grid.UpdateSelection(-1);
        panel.m_FirstRefresh = false;
        return false;
    }

    static void Decorate(HookContext h)
    {
        var cell = (CardSelectionCell)h.Instance;
        var choice = h.Args[0] as Choice;
        var card = cell.m_CardItem;
        if (choice != null)
        {
            cell.m_Selected.SetActive(choice.selected);
            card.SetGray(choice.dim);
        }
        ShowLocation(card, choice);
        SetAura(card, choice != null && choice.shiny);
    }

    static bool Select(HookContext h)
    {
        var panel = (CardSelectionPanel)h.Instance;
        if (Output(panel) == 0) return true;
        h.Skip(null);
        Click(panel, (int)h.Args[0]);
        return false;
    }
    static bool Submit(HookContext h)
    {
        var panel = (CardSelectionPanel)h.Instance;
        if (!panel.hiding && Output(panel) == 0) return true;
        h.Skip(null);
        if (!panel.hiding) Confirm(panel);
        return false;
    }
    static void Closed(HookContext h)
    {
        if (pickerPanel != null && pickerPanel == h.Instance) Finish(pickerPanel);
    }
}
