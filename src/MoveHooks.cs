using System;
using Proto;
using UnityEngine.EventSystems;
using Yx.ModSdk;
using Yx.ModSdk.Hooks;
using Yx.Shared;

internal static class MoveHooks
{
    // Only intercept the MoveToHand made by the user's click or drop. Swaps,
    // automatic deck changes and replay messages retain their native routing.
    static CardItem pointerCard;
    static CardPanel switchRemoval;
    internal static bool Enabled { get; private set; }

    internal static void Install(ModContext ctx)
    {
        ctx.Hooks.Prefix("CardItem", "OnPointerClick", 1, BeginPointer);
        ctx.Hooks.Postfix("CardItem", "OnPointerClick", 1, EndClick);
        ctx.Hooks.Prefix("CardItem", "OnEndDrag", 1, BeginPointer);
        ctx.Hooks.Postfix("CardItem", "OnEndDrag", 1, EndPointer);
        ctx.Hooks.Prefix("CardPanel", "MoveToHand", 1, BeforeMoveToHand);
        ctx.Hooks.Prefix("YuanGuRongLuPanel", "RongLuCombine", 4, BeforeCombine);
        Enabled = true;
    }

    internal static void Uninstall()
    {
        Enabled = false;
        pointerCard = null;
        switchRemoval = null;
    }

    static bool BeginPointer(HookContext h)
    {
        var card = (CardItem)h.Instance;
        pointerCard = card.useType == CardUseType.修炼阶段 ? card : null;
        return true;
    }

    static void EndPointer(HookContext h)
    {
        pointerCard = null;
        switchRemoval = null;
    }

    static void EndClick(HookContext h)
    {
        var card = pointerCard;
        EndPointer(h);
        if (card == null || card != h.Instance || card.useType != CardUseType.修炼阶段 ||
            CardItem.draggingCard != null || !card.interactable) return;
        var pointer = (PointerEventData)h.Args[0];
        if (pointer.button == PointerEventData.InputButton.Left && !pointer.dragging)
            FortuneSwitchPayload.Click(card, pointer, ILRPanelBase.FindILRPanel<BattlePanel>());
    }

    internal static bool PointerOwns(CardItem card) => card == pointerCard;
    internal static bool SwitchRemoval(CardPanel panel) => switchRemoval == panel;

    static bool BeforeMoveToHand(HookContext h)
    {
        var card = (CardItem)h.Args[0];
        if (card == null || card != pointerCard || card.cardInfo.position != CardPosition.Used)
            return true;
        var panel = (CardPanel)h.Instance;
        if (!GameClientUtil.isReconnectingToRoom && !FortuneSwitchPayload.IsSwitch(card))
            return true;
        // SDK postfix handlers run even when the method is skipped. Hold the
        // Carefree check until all three moves have finished successfully.
        switchRemoval = panel;
        h.Skip(null);
        FortuneSwitchPayload.Remove(panel, card);
        return false;
    }

    static bool BeforeCombine(HookContext h)
    {
        // The furnace rewrites its grids only in the success callback, after
        // the hand refresh. An async method postfix here would run too early.
        var original = (Action)h.Args[3];
        h.Args[3] = new Action(() =>
        {
            if (original != null) original();
            if (!Enabled) return;
            var battle = ILRPanelBase.FindILRPanel<BattlePanel>();
            var panel = battle?.FindILRSubPanel<CardPanel>();
            if (panel != null) YuHePayload.RefreshMaterials(panel);
        });
        return true;
    }
}

// One instance per confirmed action. The game owns the UniTasks. Resume on
// their normal completion rather than polling or assuming a network delay.
internal abstract class MoveSequence
{
    protected readonly CardPanel panel;
    protected readonly BattleManager manager;
    protected readonly GameStatus status;
    protected readonly GameClient client;
    protected readonly int round;
    bool blocked;

    protected MoveSequence(CardPanel cards)
    {
        panel = cards;
        manager = BattleManager.Instance;
        status = manager.currentGameStatus;
        round = status.round;
        client = GameClientUtil.client;
    }

    bool Current()
    {
        return manager == BattleManager.Instance && manager.currentGameStatus == status && status.round == round &&
            manager.currentScene == SceneType.修炼阶段 && !manager.selfHasShowSettled &&
            !manager.isSpectating && !manager.isRealtimeSpectating && !GameClientUtil.isReconnectingToRoom &&
            client == GameClientUtil.client && status.SelfIsPlayer() && status.SelfAlive() &&
            status.playerPrivateData != null && status.playerPrivateData.uid == GameClientUtil.uid;
    }

    protected void Start(Action first)
    {
        if (!MoveHooks.Enabled || !Current()) return;
        BlockPanel.ActiveDelayFadeIn();
        blocked = true;
        Guard(first)();
    }

    protected Action Guard(Action callback)
    {
        return () =>
        {
            try { callback(); }
            catch
            {
                Finish(false);
                throw;
            }
        };
    }

    protected void ContinueIf(bool accepted, Action next)
    {
        if (accepted && MoveHooks.Enabled && Current()) next();
        else Finish(false);
    }

    protected void Send(MoveCardReq request, Action sent)
    {
        var reply = client.SendRoomMessageAsync(request).GetAwaiter();
        Action resume = Guard(() => ContinueIf(reply.GetResult().isSucceed, sent));
        if (reply.IsCompleted) resume();
        else reply.OnCompleted(resume);
    }

    protected virtual void Release() {}
    protected virtual void Success() {}

    protected void Finish(bool success)
    {
        if (!blocked) return;
        blocked = false;
        try { Release(); }
        finally { BlockPanel.Deactive(); }
        if (!Current()) return;
        if (success) Success();
        else panel.ReloadCardOrder();
    }
}
