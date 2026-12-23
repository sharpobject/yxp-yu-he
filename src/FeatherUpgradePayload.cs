using System;
using System.Collections.Generic;
using Proto;

internal sealed class FeatherUpgradePayload : MoveSequence
{
    static CardItem At(CardPanel panel, CardPosition zone, int slot)
    {
        if (zone == CardPosition.Hand)
        {
            var hand = panel.GetHandCards();
            return slot >= 0 && slot < hand.Count ? hand[slot] : null;
        }
        var deck = panel.GetUsedCards();
        for (int i = 0; i < deck.Count; i++)
            if (deck[i].cardInfo.index == slot) return deck[i];
        return null;
    }

    public static bool Matches(CardPanel panel, CardPosition zone, int slot, int id)
    {
        if (zone != CardPosition.Hand && zone != CardPosition.Used)
            return FeatherStoragePayload.Stored(ILRPanelBase.FindILRPanel<BattlePanel>(), zone, slot) == id;
        var card = At(panel, zone, slot);
        return card != null && card.cardInfo.position == zone && card.cardInfo.index == slot && card.cardInfo.id == id;
    }

    public static void Upgrade(CardPanel panel, CardPosition targetZone, int targetSlot, int targetId,
        CardPosition costZone, int costSlot, int costId)
    {
        var upgrade = new FeatherUpgradePayload(panel, targetZone, targetSlot, targetId,
            costZone, costSlot, costId);
        upgrade.Start(upgrade.TakeCost);
    }

    readonly CardPosition targetZone, costZone;
    readonly int targetSlot, targetId, costSlot, costId;
    readonly int count, cost, target;

    FeatherUpgradePayload(CardPanel panel, CardPosition targetZone, int targetSlot, int targetId,
        CardPosition costZone, int costSlot, int costId) : base(panel)
    {
        this.targetZone = targetZone;
        this.targetSlot = targetSlot;
        this.targetId = targetId;
        this.costZone = costZone;
        this.costSlot = costSlot;
        this.costId = costId;
        // Each withdrawal appends. Taking the cost first guarantees it lies
        // before any target we need to restore after the upgrade.
        count = panel.GetHandCards().Count;
        cost = costZone == CardPosition.Hand ? costSlot : count++;
        target = targetZone == CardPosition.Hand ? targetSlot : count++;
    }

    void Transfer(CardPosition zone, int slot, int handIndex, bool put, Action next)
    {
        if (zone == CardPosition.Used)
        {
            Send(new MoveCardReq {
                srcPos = put ? CardPosition.Hand : zone, srcIndex = put ? handIndex : slot,
                dstPos = put ? zone : CardPosition.Hand, dstIndex = put ? slot : -1
            }, next);
            return;
        }
        var args = put ? new List<int> { 0, handIndex, (int)zone, slot } : new List<int> { (int)zone, slot, 0 };
        if (zone == CardPosition.Relic1 || zone == CardPosition.Relic5)
        {
            var relic = new RelicOperationReq { operation = RelicOperation.RelicOperationXiuWeiCunQu,
                operationParams = args };
            var reply = client.SendRoomMessageForILRAsync<RelicOperationResp>(relic, false).GetAwaiter();
            Action resume = Guard(() =>
            {
                var result = reply.GetResult();
                ContinueIf(result != null && result.operation == relic.operation, next);
            });
            if (reply.IsCompleted) resume();
            else reply.OnCompleted(resume);
        }
        else
        {
            var card = new CardOperationReq { operation = CardOperation.CardOperationXiuWeiCunQu,
                useCase = zone, operationParams = args };
            var reply = client.SendRoomMessageForILRAsync<CardOperationResp>(card, false).GetAwaiter();
            Action resume = Guard(() =>
            {
                var result = reply.GetResult();
                ContinueIf(result != null && result.operation == card.operation, next);
            });
            if (reply.IsCompleted) resume();
            else reply.OnCompleted(resume);
        }
    }

    void TakeCost()
    {
        if ((costZone == targetZone && costSlot == targetSlot) ||
            !Matches(panel, costZone, costSlot, costId) || !Matches(panel, targetZone, targetSlot, targetId))
        {
            Finish(false);
            return;
        }
        if (costZone == CardPosition.Hand) TakeTarget();
        else Transfer(costZone, costSlot, cost, false, TakeTarget);
    }

    void TakeTarget()
    {
        if (targetZone == CardPosition.Hand) CheckHand();
        else if (!Matches(panel, targetZone, targetSlot, targetId)) Finish(false);
        else if (targetZone == CardPosition.Used &&
            CardFactory.FindCardConfig(targetId).subcategory == Subcategory.ZhuanHuan)
        {
            // A withdrawal flips a Switch card. Two withdrawals separated by
            // putting it back give the player the face they picked.
            Transfer(targetZone, targetSlot, target, false, PutBack);
        }
        else Withdraw();
    }

    void PutBack() => Transfer(targetZone, targetSlot, target, true, Withdraw);
    void Withdraw() => Transfer(targetZone, targetSlot, target, false, CheckHand);
    void CheckHand() => ReadHand(false);

    // A MoveCardReq acknowledges delivery only. Confirm the actual hand before
    // spending and before restoring a card, without applying intermediate
    // snapshots to the player's display.
    void ReadHand(bool after)
    {
        var request = new SimpleClientPact { type = SimpleClientPactType.GameStatusReq };
        var reply = client.SendRoomMessageForILRAsync<GameStatus>(request, false).GetAwaiter();
        Action resume = Guard(() =>
        {
            var game = reply.GetResult();
            ContinueIf(game != null && game.round == round && game.playerPrivateData != null &&
                game.playerPrivateData.uid == GameClientUtil.uid, () =>
            {
                var hand = game.playerPrivateData.handCards;
                if (after)
                {
                    if (hand.Count != target || hand[target - 1] != targetId + 10000)
                    {
                        Finish(false);
                        return;
                    }
                    Transfer(targetZone, targetSlot, target - 1, true, Complete);
                }
                else
                {
                    if (hand.Count != count || hand[cost] != costId || hand[target] != targetId)
                    {
                        Finish(false);
                        return;
                    }
                    Send(new MoveCardReq { srcPos = CardPosition.Hand, srcIndex = cost,
                        dstPos = CardPosition.Hand, dstIndex = target }, Upgraded);
                }
            });
        });
        if (reply.IsCompleted) resume();
        else reply.OnCompleted(resume);
    }

    void Upgraded()
    {
        if (targetZone == CardPosition.Hand) Complete();
        else ReadHand(true);
    }

    void Complete() => Finish(true);

    protected override void Success() => manager.GameStatusReq();
}
