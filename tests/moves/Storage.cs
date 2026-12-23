// Standalone simulation only. No game installation or connection required.
using static CardPosition;
namespace Proto {}
enum CardPosition { Hand, Used, Relic1, Relic2, Relic3, Relic5, Talent199, YuanGuRongLu, YuanGuXingTu, DreamXiuWeiCunQu }
enum SceneType { 修炼阶段, 斗法阶段 }
enum GameMode { Normal, ReviewMode, TA27Mode, YuanGuMode }
enum RelicType { RelicTypeInvalid, RelicTypeTaiXuRongLu = 1, RelicTypeWanJuanShuGe = 5 }
enum SeasonMechanismType { Dream }
enum YuanGuNodeType { YuanGuNode_None, YuanGuNode_RongLu }
static class GameClientUtil { public const string uid = "self"; }
static class ProjectUtils {
    public static bool dream;
    public static bool SeasonMecCanUse(SeasonMechanismType mode) => dream && mode == SeasonMechanismType.Dream;
}
class RelicData {
    public RelicType relicType;
    public List<int> relic1CardIds = new(), relic5CardIds = new();
}
class BattleTalentData { public List<int> commonParams = new(); }
class DreamData { public List<int> cardIds = new(); }
class BattlePlayerPrivateData {
    public string uid = GameClientUtil.uid;
    public RelicData relicData = new();
    public Dictionary<int, BattleTalentData> talentDatas = new();
    public DreamData dreamData = new();
}
class BattlePlayerData { public List<int> talents = new(); }
static class YuanGuManager {
    public static string GetNodeTypeVirtualEvent(YuanGuNodeType type) => type.ToString();
}
class YuanGuRongLuData { public List<int> cardIds = new(); }
class YuanGuNodeEventData { public YuanGuRongLuData rongLuData = new(); }
class YuanGuMapNode {
    public YuanGuNodeType type = YuanGuNodeType.YuanGuNode_RongLu;
    public string eventId = YuanGuManager.GetNodeTypeVirtualEvent(YuanGuNodeType.YuanGuNode_RongLu);
    public YuanGuNodeEventData eventData = new();
    public bool eventEnd;
    public bool HasEvent() => !string.IsNullOrEmpty(eventId) && !eventEnd;
}
class RuntimeYuanGuData {
    public bool enemy, busy;
    public bool HasEnemy() => enemy;
    public bool HasEvent() => busy;
    public YuanGuMapNode node = new();
    public YuanGuMapNode GetCurrentNode() => node;
}
class GameStatus {
    public BattlePlayerPrivateData playerPrivateData = new();
    public BattlePlayerData player = new();
    public RuntimeYuanGuData yuanGuData = new();
    public GameMode gameMode;
    public bool playing = true;
    public bool SelfIsPlayer() => playing;
    public BattlePlayerData GetMainPlayerData() => player;
}
class BattleManager {
    public static BattleManager Instance;
    public GameStatus currentGameStatus = new();
    public GameMode gameMode => currentGameStatus.gameMode;
    public SceneType currentScene = SceneType.修炼阶段;
    public bool isSpectating, isRealtimeSpectating;
}
class CardInfo { public int id; }
class CardItem { public CardInfo cardInfo = new(); }
class Grid {
    public int id;
    public CardItem GetCard() => id == 0 ? null : new CardItem { cardInfo = { id = id } };
}
class Relic1CardGrid : Grid {}
class Relic5CardGrid : Grid {}
class CardGridCunQuItem : Grid {}
class Relic1Function { public List<Relic1CardGrid> cardGrids = new(); }
class Relic5Function { public List<Relic5CardGrid> cardGrids = new(); }
class CardGridCunQuContainer { public List<CardGridCunQuItem> cardGrids = new(); }
class ImmortalRelicPanel {
    public object function;
    public T FindRelicFunction<T>() where T : class => function as T;
}
class Talent199Panel { public bool hiding; public CardGridCunQuContainer cardGridContainer = new(); }
class DreamPanel { public CardGridCunQuContainer cardGridContainer = new(); }
class YuanGuRongLuPanel {
    public bool hiding;
    public class Panel { public bool isShow = true; }
    public Panel panel = new();
    public CardGridCunQuContainer m_CardGridContainer = new();
}
class BattlePanel {
    public object opened;
    public T FindILRSubPanel<T>() where T : class => opened as T;
}

class Cases {
    static int checks;
    static void Check(BattlePanel battle, CardPosition zone, string message, params int[] slots) {
        for (int i = -1; i <= slots.Length; ++i) {
            int expected = i < 0 || i == slots.Length ? -1 : slots[i];
            int actual = FeatherStoragePayload.Stored(battle, zone, i);
            if (actual != expected) throw new Exception($"{zone} {message} slot {i}: {actual} vs {expected}");
        }
        if (FeatherStoragePayload.HasFeather(battle) != slots.Any(id => id is 10381 or 20381))
            throw new Exception($"{zone} {message}: wrong button visibility");
        checks++;
    }

    static void Exercise(CardPosition zone) {
        var manager = BattleManager.Instance = new();
        var game = manager.currentGameStatus;
        var data = game.playerPrivateData;
        var battle = new BattlePanel();
        ProjectUtils.dream = false;
        var world = game.yuanGuData;
        var talent = new Talent199Panel();
        var furnace = new YuanGuRongLuPanel();
        int[] saved = zone == Talent199 ? new[] { 0, 381, 10381 } : new[] { 0, 10381 };
        object opened;
        Grid[] live;
        switch (zone) {
        case Relic1:
            data.relicData.relic1CardIds.AddRange(saved);
            Check(battle, zone, "inactive relic");
            data.relicData.relicType = RelicType.RelicTypeTaiXuRongLu;
            var first = new Relic1Function { cardGrids = { new(), new() } };
            opened = new ImmortalRelicPanel { function = first };
            live = first.cardGrids.ToArray();
            break;
        case Relic5:
            data.relicData.relic5CardIds.AddRange(saved);
            Check(battle, zone, "inactive relic");
            data.relicData.relicType = RelicType.RelicTypeWanJuanShuGe;
            var fifth = new Relic5Function { cardGrids = { new(), new() } };
            opened = new ImmortalRelicPanel { function = fifth };
            live = fifth.cardGrids.ToArray();
            break;
        case Talent199:
            data.talentDatas[199] = new() { commonParams = saved.ToList() };
            Check(battle, zone, "unowned talent");
            game.player.talents.Add(199);
            opened = talent;
            talent.cardGridContainer.cardGrids.AddRange(new CardGridCunQuItem[] { new(), new(), new() });
            live = talent.cardGridContainer.cardGrids.ToArray();
            break;
        case DreamXiuWeiCunQu:
            data.dreamData.cardIds.AddRange(saved);
            Check(battle, zone, "inactive Dream");
            ProjectUtils.dream = true;
            var dream = new DreamPanel();
            opened = dream;
            dream.cardGridContainer.cardGrids.AddRange(new CardGridCunQuItem[] { new(), new() });
            live = dream.cardGridContainer.cardGrids.ToArray();
            break;
        case YuanGuRongLu:
            world.node.eventData.rongLuData.cardIds.AddRange(saved);
            Check(battle, zone, "outside Yuan Gu");
            game.gameMode = GameMode.YuanGuMode;
            world.enemy = true;
            Check(battle, zone, "enemy");
            world.enemy = false;
            world.busy = true;
            Check(battle, zone, "other event");
            world.busy = false;
            world.node.eventEnd = true;
            Check(battle, zone, "completed node");
            world.node.eventEnd = false;
            world.node.eventId = "other";
            Check(battle, zone, "wrong event");
            world.node.eventId = YuanGuManager.GetNodeTypeVirtualEvent(world.node.type);
            opened = furnace;
            furnace.m_CardGridContainer.cardGrids.AddRange(new CardGridCunQuItem[] { new(), new() });
            live = furnace.m_CardGridContainer.cardGrids.ToArray();
            break;
        default: throw new Exception("Unexpected store");
        }
        Check(battle, zone, "before first open", saved);
        battle.opened = opened;
        Check(battle, zone, "withdrawn despite saved Feather", new int[live.Length]);
        live[0].id = 381;
        live[^1].id = 1000001;
        Check(battle, zone, "rank one alone", live.Select(g => g.id).ToArray());
        live[0].id = 20381;
        live[^1].id = 0;
        int[] current = live.Select(g => g.id).ToArray();
        Check(battle, zone, "deposited rank three", current);
        if (zone == Talent199) {
            talent.hiding = true;
            Check(battle, zone, "talent closed", saved);
            talent.hiding = false;
        }
        if (zone == YuanGuRongLu) {
            furnace.hiding = true;
            Check(battle, zone, "furnace window collapsed", current);
            furnace.panel.isShow = false;
            Check(battle, zone, "stale furnace panel", saved);
            furnace.panel.isShow = true;
        }
        manager.isSpectating = true;
        Check(battle, zone, "spectating");
        manager.isSpectating = false;
        manager.isRealtimeSpectating = true;
        Check(battle, zone, "realtime spectating");
        manager.isRealtimeSpectating = false;
        data.uid = "other";
        Check(battle, zone, "foreign private data");
        data.uid = GameClientUtil.uid;
        game.playing = false;
        Check(battle, zone, "non-player");
        game.playing = true;
        manager.currentScene = SceneType.斗法阶段;
        Check(battle, zone, "in combat");
        manager.currentScene = SceneType.修炼阶段;
        Check(battle, zone, "local preparation", current);
    }

    public static void Main() {
        foreach (var zone in new[] { Relic1, Relic5, Talent199, DreamXiuWeiCunQu, YuanGuRongLu })
            Exercise(zone);
        var manager = BattleManager.Instance = new();
        var game = manager.currentGameStatus;
        var battle = new BattlePanel();
        foreach (var zone in new[] { Hand, Used, Relic2, Relic3, YuanGuXingTu })
            Check(battle, zone, "not a reversible auxiliary store");
        ProjectUtils.dream = true;
        game.playerPrivateData.dreamData.cardIds.Add(10381);
        foreach (var mode in new[] { GameMode.ReviewMode, GameMode.TA27Mode }) {
            game.gameMode = mode;
            Check(battle, DreamXiuWeiCunQu, mode.ToString());
        }
        game.gameMode = GameMode.Normal;
        Check(battle, DreamXiuWeiCunQu, "local player", 10381);
        Check(null, DreamXiuWeiCunQu, "missing panel");
        manager.currentGameStatus = null;
        Check(battle, DreamXiuWeiCunQu, "missing game");
        Console.WriteLine($"Spirit Feather storage: {checks} slot and button checks across five stores");
    }
}
