using System;
using System.Collections.Generic;
using Proto;
using Yx.ModSdk.Hosting;
using Yx.ModSdk.Hooks;
using Yx.Shared;
using Row = CardSelectionCell.CellData;
using Choice = YuHePayload.Choice;

public static partial class Rules
{
    static int checks;

    static void Check(bool value, string message)
    {
        if (!value) throw new Exception(message);
        checks++;
    }

    // Only the selected fate comes from the fixture. GetMiJuePillCardId
    // still runs the retail pairing rules on each synthetic hand.
    static int strategy;
    static bool Owns(HookContext ctx)
    {
        ctx.Skip((int)ctx.Args[0] == strategy);
        return false;
    }

    static CardItem Card(int id, int slot, Level level = Level.ZhuJi)
    {
        var cfg = new CardConfig { id = id, rarity = CardFactory.GetCardRarity(id), level = level, desc = "", name = "猫" + id.ToString() };
        ConfigManager.cardConfigDict[id] = cfg;
        var c = new CardItem();
        c.cardConfig = cfg;
        c.cardInfo.id = id;
        c.cardInfo.index = slot;
        c.cardInfo.position = CardPosition.Hand;
        c.skinId = 37 + slot;
        return c;
    }

    static void CheckRecipe(PlayerSelfInfoItem self, List<Row> rows, int fate, int output, Level phase)
    {
        strategy = fate;
        var hand = self.cardPanel.GetHandCards();
        hand.Clear();
        Check(YuHePayload.RecipeOutput(fate) == output, "expected recipe output");
        hand.Add(Card(1000011, 0, phase));
        Check(YuHePayload.IngredientFor(self, hand[0].cardConfig) == output, "protect without partner");
        YuHePayload.BuildRows(self, output, rows);
        Check(rows.Count == 0, "no partner yet");
        hand.Add(Card(1000011, 1, phase));
        YuHePayload.BuildRows(self, output, rows);
        Check(rows.Count == 0, "ordinary duplicate upgrade");
        hand[1] = Card(1000012, 1, phase);
        Check(YuHePayload.Result(self, output, hand[0], hand[1]) == output, "recipe result");
        hand.Add(Card(output, 2, phase));
        hand.Add(Card(1000013, 3, phase));
        hand[3].cardConfig.hidden = true;
        hand.Add(Card(1000014, 4, phase));
        hand[4].cardConfig.subcategory = Subcategory.Growth;
        hand.Add(Card(1000015, 5, phase == Level.ZhuJi ? Level.HuaShen : Level.ZhuJi));
        hand.Add(Card(1010016, 6, phase));
        hand.Add(Card(1020017, 7, phase));
        for (int j = 2; j <= 7; j++)
        {
            Check(YuHePayload.Result(self, output, hand[0], hand[j]) == 0, "blocked pair " + j.ToString());
            Check(YuHePayload.IngredientFor(self, hand[j].cardConfig) == (j == 6 ? output : 0), "ingredient rule " + j.ToString());
        }
        YuHePayload.BuildRows(self, output, rows);
        Check(rows.Count == 2 && ((Choice)rows[0]).slot == 0 && ((Choice)rows[1]).slot == 1, "mixed hand filter");
        var first = (Choice)rows[0];
        hand[0].cardInfo.id++;
        Check(YuHePayload.InHand(hand, first) == null, "changed ID");
        hand[0].cardInfo.id--;
        hand[0].cardInfo.position = CardPosition.Used;
        Check(YuHePayload.InHand(hand, first) == null, "changed zone");
        hand[0].cardInfo.position = CardPosition.Hand;
        hand[0].cardInfo.index++;
        Check(YuHePayload.InHand(hand, first) == null, "changed slot");
        hand.Add(Card(1010018, 8, phase));
        Check(YuHePayload.Result(self, output, hand[6], hand[8]) == output + 10000, "level 2 pair");
    }

    static void CheckMaterials(CardPanel cards)
    {
        var hand = cards.GetHandCards();
        var used = cards.GetUsedCards();
        hand.Clear();
        used.Clear();
        var tea = Card(1, 0);
        var ordinary = Card(1000001, 1);
        var feather1 = Card(381, 2);
        var feather3 = Card(20381, 3);
        var feather2 = Card(10381, 4);
        hand.Add(tea);
        hand.Add(ordinary);
        hand.Add(feather1);
        hand.Add(feather3);
        hand.Add(feather2);
        var deck = Card(10381, 7);
        deck.cardInfo.position = CardPosition.Used;
        used.Add(deck);
        Check(YuHePayload.ProtectedPair(ordinary, tea) && YuHePayload.ProtectedPair(tea, ordinary), "tea drag block");
        Check(YuHePayload.ProtectedPair(ordinary, feather2) && YuHePayload.ProtectedPair(feather3, ordinary), "feather drag block");
        Check(YuHePayload.ProtectedPair(feather2, deck), "two upgraded feathers");
        Check(!YuHePayload.ProtectedPair(feather1, ordinary), "basic feather");
        Check(YuHePayload.FindMaterial(null, cards, 1, out var zone, out int slot) == 1 && slot == 0 && zone == CardPosition.Hand, "tea hand");
        Check(YuHePayload.FindMaterial(null, cards, 381, out zone, out slot) == 10381 && slot == 4 && zone == CardPosition.Hand, "hand lv2");
        Check(YuHePayload.FindMaterial(null, cards, 381, out zone, out slot, 10381) == 10381 &&
              zone == CardPosition.Hand && slot == 4, "Feather pair uses the first level 2");
        hand.RemoveAt(4);
        var second = Card(10381, 2);
        second.cardInfo.position = CardPosition.Used;
        used.Add(second);
        Check(YuHePayload.FindMaterial(null, cards, 381, out zone, out slot) == 20381 && slot == 3 && zone == CardPosition.Hand, "hand before deck");
        Check(YuHePayload.FindMaterial(null, cards, 381, out zone, out slot, 10381) == 10381 &&
              slot == 7 && zone == CardPosition.Used, "pair skips the level 3 in hand");
        Check(YuHePayload.FindMaterial(null, cards, 381, out zone, out slot, ordinary.cardInfo.id) == 20381 &&
              slot == 3 && zone == CardPosition.Hand, "ordinary upgrade retains the hand level 3");
        used.RemoveAt(1);
        hand.RemoveAt(3);
        Check(YuHePayload.FindMaterial(null, cards, 381, out zone, out slot) == 10381 && slot == 7 && zone == CardPosition.Used, "deck sparse slot");
        Check(!YuHePayload.UpgradeTarget(1, 1) && YuHePayload.UpgradeTarget(ordinary.cardInfo.id, 1), "tea allows ordinary upgrade");
        Check(!YuHePayload.UpgradeTarget(381, 10381) && !YuHePayload.UpgradeTarget(20381, 10381), "feather targets");
        Check(YuHePayload.UpgradeTarget(10381, 10381) && !YuHePayload.UpgradeTarget(10381, 20381), "second feather");
        Check(!YuHePayload.UpgradeTarget(ordinary.cardInfo.id, 20381), "feather needs matching text");
        ordinary.cardConfig.desc = "灵气";
        Check(YuHePayload.UpgradeTarget(ordinary.cardInfo.id, 20381), "qi");
        ordinary.cardConfig.desc = "身法";
        Check(YuHePayload.UpgradeTarget(ordinary.cardInfo.id, 10381), "agility");
        ordinary.cardConfig.noUpgrade = true;
        Check(!YuHePayload.UpgradeTarget(ordinary.cardInfo.id, 1) && !YuHePayload.UpgradeTarget(ordinary.cardInfo.id, 10381), "cannot upgrade");
    }

    static void CheckGu(PlayerSelfInfoItem self)
    {
        // The game now checks for a mixed-phase Gu upgrade before elixirs.
        // The mod's earlier drop hook must leave both drag directions alone.
        strategy = 36001;
        var higher = Card(1000011, 0, Level.ZhuJi);
        var lower = Card(1020012, 1, Level.LianQi);
        higher.cardConfig.name = "甲蛊";
        lower.cardConfig.name = "乙蛊";
        Check(BattleCardClassification.IsGu(higher.cardConfig) && BattleCardClassification.IsGu(lower.cardConfig)
            && lower.cardConfig.rarity == 2 && !higher.cardConfig.noUpgrade, "Gu upgrade inputs");
        Check(!YuHePayload.ProtectedPair(higher, lower) && !YuHePayload.ProtectedPair(lower, higher), "Gu drag");
        Check(CardItem.GetMiJuePillCardId(self, higher.cardConfig, lower.cardConfig) == 0
           && CardItem.GetMiJuePillCardId(self, lower.cardConfig, higher.cardConfig) == 0, "Gu is not a recipe");
        Check(CardItem.GetMiJuePillCardId(self, higher.cardConfig, higher.cardConfig) == 0, "duplicate Gu upgrade");
    }

    static void CheckCatnip(CardPanel cards)
    {
        var hand = cards.GetHandCards();
        var used = cards.GetUsedCards();
        hand.Clear();
        used.Clear();
        var one = Card(34, 0);
        var two = Card(10034, 0);
        hand.Add(one);
        hand.Add(Card(34, 1));
        var chaos = Card(9, 0);
        chaos.cardInfo.position = CardPosition.Used;
        used.Add(chaos);
        Check(!YuHePayload.KeepCatnip(cards, one), "two catnip and chaos");
        hand[1] = Card(9, 1);
        Check(!YuHePayload.KeepCatnip(cards, one), "same cat names");
        hand[1] = Card(26, 1);
        Check(YuHePayload.KeepCatnip(cards, one), "different names");
        hand[1].cardConfig.name = "Sword";
        Check(!YuHePayload.KeepCatnip(cards, one), "non cat");
        hand[1] = Card(10026, 1);
        Check(!YuHePayload.KeepCatnip(cards, one), "upgraded cat");
        hand[0] = two;
        Check(!YuHePayload.KeepCatnip(cards, two), "lv2 without paw");
        hand[1] = Card(8, 1);
        Check(YuHePayload.KeepCatnip(cards, two), "lv2 paw with another cat");
        used.Clear();
        Check(!YuHePayload.KeepCatnip(cards, two), "lv2 paw alone");
        hand[1] = Card(35, 1);
        Check(YuHePayload.KeepCatnip(cards, two), "teaser");
        hand[0] = one;
        hand[1] = Card(37, 1);
        Check(YuHePayload.KeepCatnip(cards, one), "bronze");
    }

    static void CheckCopyAndSort()
    {
        var sources = new int[] { 0, 1000033 };
        Check(YuHePayload.IsSource(sources, 1020033) && !YuHePayload.IsSource(sources, 1000032) && !YuHePayload.IsSource(sources, 0), "ultimate");
        var cfg = Card(1010033, 0).cardConfig;
        Check(HandCopyPayload.GivesQi(cfg), "qi in effect");
        cfg.hidden = true;
        Check(!HandCopyPayload.GivesQi(cfg), "hidden source");
        cfg = Card(1000032, 0).cardConfig;
        Check(!HandCopyPayload.GivesQi(cfg), "unrelated card");
        cfg.anima = 1;
        Check(HandCopyPayload.GivesQi(cfg), "qi field");
        cfg.cardType = CardType.Consume;
        Check(HandCopyPayload.EchoCandidate(cfg), "consume");
        cfg.cardType = CardType.Sustain;
        Check(HandCopyPayload.EchoCandidate(cfg), "sustain");
        var other = Card(1000010, 0).cardConfig;
        var side = Card(1000011, 1).cardConfig;
        var sect = Card(1000012, 2).cardConfig;
        var earlier = Card(1000013, 3).cardConfig;
        var high = Card(1000014, 4, Level.HuaShen).cardConfig;
        var variation = Card(1000015, 5).cardConfig;
        earlier.sect = sect.sect = high.sect = (Sect)1;
        side.career = variation.career = Career.LingZhiShi;
        variation.subcategory = Subcategory.Growth;
        variation.linkageId = side.id;
        variation.hidden = true;
        var cat = new List<CardConfig> { earlier, sect, side, other, high };
        int a = YuHePayload.HandOrder(other, cat), b = YuHePayload.HandOrder(side, cat), c = YuHePayload.HandOrder(earlier, cat);
        Check(YuHePayload.HandOrder(high, cat) < a, "higher phase first");
        Check(a < b && b < c, "group order");
        Check(c < YuHePayload.HandOrder(sect, cat), "catalogue order");
        Check(b == YuHePayload.HandOrder(variation, cat), "PM variation");
    }

    public static string Run()
    {
        var rows = new List<Row>();
        var choice = new Choice { id = 1000011, skinId = 313, slot = 27, zone = CardPosition.Used, selected = true, dim = false, shiny = true };
        rows.Add(choice);
        Check(rows[0].id == 1000011 && rows[0].skinId == 313, "base row fields");
        var arr = rows.ToArray();
        Check(ReferenceEquals(arr[0], choice), "array identity");
        var copy = (Choice)arr[0];
        Check(copy.slot == 27 && copy.zone == CardPosition.Used && copy.selected && !copy.dim && copy.shiny, "derived fields");
        copy.dim = true;
        Check(((Choice)rows[0]).dim, "write-through");
        rows.Add(new Row());
        Check((rows[1] as Choice) == null, "ordinary row");

        var site = SdkRuntime.Hooks.GetOrAddSite("PlayerSelfInfoItem", "HasXianMoStrategy", 1);
        HookInstaller.Apply(site);
        var stub = SdkRuntime.Hooks.AddPrefix(site, "yx.loader", Owns);
        var cards = new CardPanel();
        var self = new PlayerSelfInfoItem();
        self.m_CardPanel = cards;
        var hand = cards.GetHandCards();
        strategy = 36001;
        for (int i = 0; i < 30; i++) hand.Add(Card(1000011 + (i % 4), i));
        YuHePayload.BuildRows(self, 2000006, rows);
        Check(rows.Count == 30, "thirty choices");
        for (int i = 0; i < 30; i++)
        {
            var row = (Choice)rows[i];
            Check(row.id == hand[i].cardInfo.id && row.skinId == 37 + i && row.slot == i && !row.dim && !row.selected && !row.shiny, "row identity");
            Check(YuHePayload.InHand(hand, row) == hand[i], "live hand");
        }
        CheckRecipe(self, rows, 36001, 2000006, Level.ZhuJi);
        CheckRecipe(self, rows, 36002, 2000015, Level.HuaShen);
        CheckRecipe(self, rows, 36003, 2000014, Level.HuaShen);
        CheckMaterials(cards);
        CheckGu(self);
        CheckCatnip(cards);
        CheckCopyAndSort();
        stub.Cancel();
        return checks.ToString() + " picker and card rule checks";
    }
}
