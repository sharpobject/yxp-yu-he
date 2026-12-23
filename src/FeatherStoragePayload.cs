using System.Collections.Generic;
using Proto;

internal static class FeatherStoragePayload
{
    static GameStatus LocalGame()
    {
        var manager = BattleManager.Instance;
        if (manager == null || manager.currentScene != SceneType.修炼阶段 ||
            manager.isSpectating || manager.isRealtimeSpectating) return null;
        var game = manager.currentGameStatus;
        if (game == null || game.playerPrivateData == null || !game.SelfIsPlayer() ||
            game.playerPrivateData.uid != GameClientUtil.uid || manager.gameMode == GameMode.ReviewMode ||
            manager.gameMode == GameMode.TA27Mode) return null;
        return game;
    }

    public static int Stored(BattlePanel battle, CardPosition zone, int slot)
    {
        var game = LocalGame();
        return game == null || battle == null || slot < 0 ? -1 : Read(battle, game, zone, slot);
    }

    public static bool HasFeather(BattlePanel battle)
    {
        var game = LocalGame();
        if (game == null || battle == null) return false;
        return Read(battle, game, CardPosition.Relic1, -1) > 0 ||
               Read(battle, game, CardPosition.Relic5, -1) > 0 ||
               Read(battle, game, CardPosition.Talent199, -1) > 0 ||
               Read(battle, game, CardPosition.DreamXiuWeiCunQu, -1) > 0 ||
               Read(battle, game, CardPosition.YuanGuRongLu, -1) > 0;
    }

    // A negative slot asks for the first usable Feather in this store. Resolve
    // the panel only once even when checking several slots for the icon.
    static int Read(BattlePanel battle, GameStatus game, CardPosition zone, int slot)
    {
        var data = game.playerPrivateData;
        List<int> saved;
        List<Relic1CardGrid> furnace = null;
        List<Relic5CardGrid> library = null;
        CardGridCunQuContainer container = null;
        switch (zone)
        {
            case CardPosition.Relic1:
            case CardPosition.Relic5:
            {
                var relic = data.relicData;
                bool first = zone == CardPosition.Relic1;
                if (relic == null || relic.relicType != (first ? RelicType.RelicTypeTaiXuRongLu :
                        RelicType.RelicTypeWanJuanShuGe)) return -1;
                saved = first ? relic.relic1CardIds : relic.relic5CardIds;
                var panel = battle.FindILRSubPanel<ImmortalRelicPanel>();
                if (panel != null)
                {
                    if (first) furnace = panel.FindRelicFunction<Relic1Function>()?.cardGrids;
                    else library = panel.FindRelicFunction<Relic5Function>()?.cardGrids;
                }
                break;
            }
            case CardPosition.Talent199:
            {
                if (!data.talentDatas.TryGetValue(199, out var talent) ||
                    !game.GetMainPlayerData().talents.Contains(199)) return -1;
                saved = talent.commonParams;
                // Talent199Panel.OnHide writes the current slots back to commonParams.
                var panel = battle.FindILRSubPanel<Talent199Panel>();
                if (panel != null && !panel.hiding) container = panel.cardGridContainer;
                break;
            }
            case CardPosition.DreamXiuWeiCunQu:
                if (data.dreamData == null || !ProjectUtils.SeasonMecCanUse(SeasonMechanismType.Dream))
                    return -1;
                saved = data.dreamData.cardIds;
                container = battle.FindILRSubPanel<DreamPanel>()?.cardGridContainer;
                break;
            case CardPosition.YuanGuRongLu:
            {
                if (game.gameMode != GameMode.YuanGuMode) return -1;
                var world = game.yuanGuData;
                if (world == null || world.HasEnemy() || world.HasEvent()) return -1;
                var node = world.GetCurrentNode();
                if (node == null || node.type != YuanGuNodeType.YuanGuNode_RongLu ||
                    !node.HasEvent() || node.eventId != YuanGuManager.GetNodeTypeVirtualEvent(node.type)) return -1;
                saved = node.eventData.rongLuData.cardIds;
                var panel = battle.FindILRSubPanel<YuanGuRongLuPanel>();
                if (panel != null && panel.panel.isShow) container = panel.m_CardGridContainer;
                break;
            }
            default:
                return -1;
        }

        // Dream and relic moves update the CardPos children, even when the
        // saved IDs still describe the previous layout. Never refill a live
        // empty slot from the saved list. Unopened stores have no grid objects.
        var grids = container?.cardGrids;
        int count = grids != null ? grids.Count : furnace != null ? furnace.Count :
                    library != null ? library.Count : 0;
        bool live = count != 0;
        if (!live && saved != null) count = saved.Count;
        for (int i = slot < 0 ? 0 : slot; i < count; i++)
        {
            int id;
            if (!live) id = saved[i];
            else
            {
                var card = grids != null ? grids[i].GetCard() :
                    furnace != null ? furnace[i].GetCard() : library[i].GetCard();
                id = card == null ? 0 : card.cardInfo.id;
            }
            if (slot >= 0 || id == 10381 || id == 20381) return id;
        }
        return -1;
    }
}
