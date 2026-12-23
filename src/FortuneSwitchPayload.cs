using System;
using Proto;
using UnityEngine.EventSystems;

internal sealed class FortuneSwitchPayload : MoveSequence
{
    internal static bool IsSwitch(CardItem card)
    {
        if (card.cardInfo == null || card.cardInfo.position != CardPosition.Used ||
            card.cardConfig == null || card.cardConfig.career != Career.MingLiShi ||
            card.cardConfig.subcategory != Subcategory.ZhuanHuan) return false;

        var manager = BattleManager.Instance;
        var game = manager?.currentGameStatus;
        return game != null && !GameClientUtil.isReconnectingToRoom && manager.currentScene == SceneType.修炼阶段 &&
            manager.gameMode != GameMode.TA27Mode && manager.gameMode != GameMode.ReviewMode &&
            !manager.isSpectating && !manager.isRealtimeSpectating && !manager.selfHasShowSettled &&
            game.SelfIsPlayer() && game.SelfAlive() && game.playerPrivateData != null &&
            game.playerPrivateData.uid == GameClientUtil.uid;
    }

    public static bool Click(CardItem card, PointerEventData pointer, BattlePanel battle)
    {
        if (pointer.button != PointerEventData.InputButton.Left || pointer.dragging || !IsSwitch(card))
            return false;
        var detail = ILRPanelBase.FindILRPanel<TooltipsPanel>()?.FindILRSubPanel<CardDetailPanel>();
        if (detail != null && detail.panel.isShow) return false;
        var cards = battle?.FindILRSubPanel<CardPanel>();
        if (cards == null || !cards.GetUsedCards().Contains(card)) return false;
        var flip = new FortuneSwitchPayload(cards, card, false);
        flip.Start(flip.Take);
        return true;
    }

    public static void Remove(CardPanel cards, CardItem card)
    {
        if (GameClientUtil.isReconnectingToRoom || !cards.GetUsedCards().Contains(card))
        {
            card.ResetLocation();
            return;
        }
        var removal = new FortuneSwitchPayload(cards, card, true);
        removal.Start(removal.Take);
    }

    readonly CardItem card;
    readonly bool remove;
    readonly int slot, id, handIndex;
    readonly MoveCardReq take;

    FortuneSwitchPayload(CardPanel panel, CardItem card, bool remove) : base(panel)
    {
        this.card = card;
        this.remove = remove;
        slot = card.cardInfo.index;
        id = card.cardInfo.id;
        handIndex = panel.GetHandCards().Count;
        take = new MoveCardReq { srcPos = CardPosition.Used, srcIndex = slot,
            dstPos = CardPosition.Hand, dstIndex = -1 };
    }

    void Take()
    {
        if (remove) panel.LocalMoveToHand(card);
        else
        {
            card.interactable = false;
            card.ShowKeywordsDesc(false);
            card.ResetMoveableRect();
        }
        Send(take, Replace);
    }

    bool SamePosition()
    {
        var hand = panel.GetHandCards();
        return card.cardInfo != null && card.cardInfo.id == id &&
            (remove ? hand.Count == handIndex + 1 && hand[handIndex] == card &&
                      card.cardInfo.position == CardPosition.Hand && card.cardInfo.index == handIndex :
                      hand.Count == handIndex && panel.GetUsedCards().Contains(card) &&
                      card.cardInfo.position == CardPosition.Used && card.cardInfo.index == slot);
    }

    void Replace()
    {
        if (!SamePosition()) { Finish(false); return; }
        Send(new MoveCardReq { srcPos = CardPosition.Hand, srcIndex = handIndex,
            dstPos = CardPosition.Used, dstIndex = slot }, Replaced);
    }

    void Replaced()
    {
        if (!SamePosition()) { Finish(false); return; }
        if (remove)
        {
            // The second withdrawal restores the original face on the server.
            Send(take, () => Finish(SamePosition()));
        }
        else Flip(true, ChangeFace);
    }

    void Flip(bool down, Action next)
    {
        var animation = card.FlipCardFace(down, true, 0.15f, true).GetAwaiter();
        Action resume = Guard(() =>
        {
            animation.GetResult();
            ContinueIf(true, next);
        });
        if (animation.IsCompleted) resume();
        else animation.OnCompleted(resume);
    }

    void ChangeFace()
    {
        if (!SamePosition()) { Finish(false); return; }
        card.cardInfo.id = card.cardConfig.linkageId;
        card.InitData(card.cardInfo, card.skinId, status);
        Flip(false, () => Finish(true));
    }

    protected override void Release()
    {
        if (!remove && card.cardInfo != null && card.cardInfo.position == CardPosition.Used &&
            card.cardInfo.index == slot) card.interactable = true;
    }

    protected override void Success()
    {
        if (!remove) panel.RefreshCardDes();
        panel.cardScroll?.cardScrollBehaviour?.OnCardGridChanged(slot);
        EngravingPayload.Moved(panel);
    }
}
