using System.Collections.Generic;
using System.Globalization;
using I2.Loc;
using Proto;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Row = CardSelectionCell.CellData;

internal static partial class YuHePayload
{
    // The picker already owns the visible rows. Extra fields travel with
    // each choice as the native grid scrolls and recycles the cells.
    internal sealed class Choice : Row
    {
        internal int slot;
        internal CardPosition zone;
        internal bool selected, dim, shiny;
    }

    static CardPanel owner;
    static CardItem warned;
    static int attempts;
    static Toggle sort;
    static Button featherButton, teaButton;
    static CardSelectionPanel pickerPanel;
    static Button cancelButton;
    static int outputId, confirmations;
    static int Output(CardSelectionPanel panel) => pickerPanel == panel ? outputId : 0;
    static Toggle SortToggle(HandCardLayout layout) => owner != null && owner.m_HandCardLayout == layout ? sort : null;
    static GameObject Aura(CardItem card)
    {
        var effect = card.m_UpgradableFX;
        if (effect == null) return null;
        var aura = effect.transform.parent.Find("UltimateAura");
        return aura == null ? null : aura.gameObject;
    }

    private const int Tea = 1, Feather = 381, Feather2 = 10381, Feather3 = 20381, Bodybuilding = 2000006;
    private const int CloudSwordCatPaw = 8, Catnip = 34, Catnip2 = 10034, CatTeaser = 35, BronzeCat = 37;

    // JiCard lists the ordinary card first and its Ultimate form second.
    // Protect the ingredient even before the conversion round.
    private static int[] UltimateSources()
    {
        var choices = BattleManager.Instance.currentGameStatus.playerPrivateData.xianMoData?.strategies;
        if (choices == null || !ProjectUtils.SeasonMecCanUse(SeasonMechanismType.XianMo)) return null;
        // Resolve each selected fate once for the whole hand and lineup.
        int[] sources = null;
        for (int i = 0; i < choices.Count; i++)
        {
            var choice = choices[i];
            if (choice == null || choice.selected == 0) continue;
            var fate = XianMoModule.GetStrategyConfig(choice.selected);
            if (fate == null || fate.category != FateStrategyCategory.JiCard) continue;
            if (sources == null) sources = new int[choices.Count];
            sources[i] = fate.otherParams[0];
        }
        return sources;
    }

    private static bool IsSource(int[] sources, int id)
    {
        if (sources == null || id == 0) return false;
        int baseId = CardFactory.GetBaseCardId(id);
        for (int i = 0; i < sources.Length; i++)
            if (sources[i] == baseId) return true;
        return false;
    }

    private static bool UltimateSource(int first, int second)
    {
        var sources = UltimateSources();
        return IsSource(sources, first) || IsSource(sources, second);
    }

    public static void SetAura(CardItem card, bool enabled)
    {
        var aura = Aura(card);
        if (aura == null)
        {
            if (!enabled) return;
            // Follow the card's moving face. Keep the native teal drag effect
            // independent so a duplicate can still light up as an upgrade.
            var original = card.m_UpgradableFX;
            aura = Object.Instantiate(original, original.transform.parent, false);
            aura.name = "UltimateAura";
            aura.transform.SetAsFirstSibling();
            var glow = aura.transform.Find("CardglowType02");
            var halo = glow.GetComponent<ParticleSystem>().main;
            halo.startColor = new Color(0.96f, 0.51f, 0.08f);
            var sparkMain = glow.Find("Sparks").GetComponent<ParticleSystem>().main;
            sparkMain.startColor = new Color(1f, 0.68f, 0.25f);
        }
        if (aura.activeSelf != enabled) aura.SetActive(enabled);
    }

    private static bool KeepCatnip(CardPanel cards, CardItem card)
    {
        int id = card.cardInfo.id;
        if (id != Catnip && id != Catnip2) return false;
        string firstName = null;
        bool paw = false, otherCat = false;
        for (int zone = 0; zone < 2; zone++)
        {
            var list = zone == 0 ? cards.GetHandCards() : cards.GetUsedCards();
            for (int i = 0; i < list.Count; i++)
            {
                var candidate = list[i];
                if (candidate == card) continue;
                var config = candidate.cardConfig;
                if (config.id == BronzeCat || config.id == CatTeaser) return true;
                // The authored name stays Chinese in every display language.
                if (!config.name.Contains("猫")) continue;
                if (id == Catnip)
                {
                    if (config.rarity != 0 || config.id == Catnip) continue;
                    if (firstName != null && firstName != config.name) return true;
                    firstName = config.name;
                }
                else
                {
                    if (config.id == CloudSwordCatPaw && !paw) paw = true;
                    else otherCat = true;
                    if (paw && otherCat) return true;
                }
            }
        }
        return false;
    }

    private static string WarningText(int attempt, bool craft, int cardId, LanguageType language)
    {
        bool en = language == LanguageType.English, tw = language == LanguageType.繁體中文;
        string message;
        if (cardId == Feather2)
            message = en ? "Merge two level 2 Spirit Feathers into one level 3? Press OK again." :
                tw ? "將兩張2級靈羽合成一張3級靈羽？再按一次確定。" : "将两张2级灵羽合成一张3级灵羽？再按一次确定。";
        else if (cardId == Feather3 && attempt == 1)
            message = en ? "Upgrading a level 1 card will spend a level 3 Spirit Feather." :
                tw ? "升級1級卡牌將消耗一張3級靈羽。" : "升级1级卡牌将消耗一张3级灵羽。";
        else if (cardId == Feather3)
            message = en ? "This upgrade will use a level 3 Spirit Feather." :
                tw ? "本次升級將消耗一張3級靈羽。" : "本次升级将消耗一张3级灵羽。";
        else if (cardId == Catnip && attempt < 0)
            message = en ? "Trade my Catnip? You'll hear from my lawyer. (Exchange 1/2)" :
                tw ? "想換掉貓薄荷？貓主子已經請了律師。（換牌 1/2）" : "想换掉猫薄荷？猫主子已经请了律师。（换牌 1/2）";
        else if (cardId == Catnip && attempt == 1)
            message = en ? "Who gets the Catnip? The cats demand a recount. (Refine 1/3)" :
                tw ? "貓薄荷給誰？貓主子要求重新投票！（煉化 1/3）" : "猫薄荷给谁？猫主子要求重新投票！（炼化 1/3）";
        else if (cardId == Catnip)
            message = en ? "One more refine and the fur will fly! (Refine 2/3)" :
                tw ? "再煉化一次，貓主子就要炸毛了！（煉化 2/3）" : "再炼化一次，猫主子就要炸毛了！（炼化 2/3）";
        else if (cardId != 0)
        {
            string name = TranslateUtil.GetCardNameTranslate(cardId);
            if (attempt < 0)
                message = en ? "Trade away an ingredient for " + name + "? (Exchange 1/2)" :
                    tw ? "要換掉煉製" + name + "的材料嗎？（換牌 1/2）" : "要换掉炼制" + name + "的材料吗？（换牌 1/2）";
            else if (attempt == 1)
                message = en ? "Wait! I'm an ingredient for " + name + "! (Refine 1/3)" :
                    tw ? "等等！我是煉製" + name + "的材料！（煉化 1/3）" : "等等！我是炼制" + name + "的材料！（炼化 1/3）";
            else
                message = en ? "One more refine and " + name + " is off the menu! (Refine 2/3)" :
                    tw ? "再煉化一次，" + name + "就少一味藥了！（煉化 2/3）" : "再炼化一次，" + name + "就少一味药了！（炼化 2/3）";
        }
        else if (attempt < 0)
            message = en ? "Trading a future Ultimate for a mystery card? (Exchange 1/2)" :
                tw ? "拿未來的極牌抽盲盒？（換牌 1/2）" : "拿未来的极牌抽盲盒？（换牌 1/2）";
        else if (craft && attempt == 1)
            message = en ? "My Ultimate destiny is... a pill? (OK 1/3)" :
                tw ? "說好要變極牌，怎麼進了丹爐？（確定 1/3）" : "说好要变极牌，怎么进了丹炉？（确定 1/3）";
        else if (craft)
            message = en ? "One more OK and I'm a vitamin. (OK 2/3)" :
                tw ? "再按一次確定，我就出爐了！（確定 2/3）" : "再按一次确定，我就出炉了！（确定 2/3）";
        else if (attempt == 1)
            message = en ? "Wait! I just ordered my Ultimate cape! (Refine 1/3)" :
                tw ? "等等！我連變極牌的披風都訂好了！（煉化 1/3）" : "等等！我连变极牌的披风都订好了！（炼化 1/3）";
        else
            message = en ? "Refine once more and I'll cancel the cape. (Refine 2/3)" :
                tw ? "再煉化一次，我就去退披風了。（煉化 2/3）" : "再炼化一次，我就去退披风了。（炼化 2/3）";
        return message;
    }

    private static void Warn(int attempt, bool craft, int cardId)
    {
        HintMessagePanel.Show(WarningText(attempt, craft, cardId, InternalSettingsManager.settings.language), HintLevel.Error);
    }

    public static bool Protect(CardItem card, bool refine)
    {
        var manager = BattleManager.Instance;
        var status = manager.currentGameStatus;
        if (status == null || status.playerPrivateData == null || manager.isSpectating ||
            manager.isRealtimeSpectating || !status.SelfIsPlayer() ||
            status.playerPrivateData.uid != GameClientUtil.uid) return false;
        var self = ILRPanelBase.FindILRPanel<BattlePanel>().readyLayer.playerSelfInfoItem;
        var cards = self.cardPanel;
        if (cards != owner) return false;
        // Positive counts are refine attempts. Only one exchange can be pending.
        int previous = warned == card ? attempts : 0;
        bool catnip = CardFactory.GetBaseCardId(card.cardInfo.id) == Catnip;
        bool protectedAlready = catnip ? !refine || KeepCatnip(cards, card) : UltimateSource(card.cardInfo.id, 0);
        int elixir = protectedAlready ? 0 : IngredientFor(self, card.cardConfig);
        if ((!protectedAlready && elixir == 0) || (refine ? previous == 2 : previous == -1))
        {
            warned = null;
            return false;
        }
        int attempt = refine ? (previous == 1 ? 2 : 1) : -1;
        warned = card;
        attempts = attempt;
        Warn(attempt, false, catnip ? Catnip : elixir);
        return true;
    }

    private static bool HigherFeather(int id) => id == Feather2 || id == Feather3;

    private static void SortCaption(Toggle toggle)
    {
        var label = toggle.transform.Find("Label");
        Caption(label, InternalSettingsManager.settings.language == LanguageType.English ? "Sort hand" : "手牌排序");
    }

    public static void RefreshSortToggle(CardPanel cards, HandCardLayout layout)
    {
        var manager = BattleManager.Instance;
        var status = manager.currentGameStatus;
        bool local = status != null && !manager.isSpectating && !manager.isRealtimeSpectating &&
            status.playerPrivateData != null && status.playerPrivateData.uid == GameClientUtil.uid &&
            status.SelfIsPlayer();
        var toggle = SortToggle(layout);
        if (!local)
        {
            if (toggle != null && toggle.gameObject.activeSelf) toggle.gameObject.SetActive(false);
            return;
        }

        // Let drops reach the pile when exchange is enabled. Riddle hides
        // that pile, so put Sort hand alongside it at the same screen position.
        var pile = (RectTransform)cards.replaceArea.transform;
        bool onPile = pile.gameObject.activeSelf;
        var parent = onPile ? pile : pile.parent;
        if (toggle != null)
        {
            if (!toggle.gameObject.activeSelf) toggle.gameObject.SetActive(true);
            if (toggle.transform.parent == parent) return;
            toggle.transform.SetParent(parent, false);
        }
        else
        {
            var battle = ILRPanelBase.FindILRPanel<BattlePanel>();
            var template = battle.transform.Find("ReportPanel/Window/Content/Toggles/ReportReasonToggle");
            toggle = Object.Instantiate(template.GetComponent<Toggle>(), parent, false);
            toggle.name = "SortHand";
            toggle.SetIsOnWithoutNotify(false);
            var root = (RectTransform)toggle.transform;
            root.pivot = new Vector2(0, .5f);
            root.sizeDelta = new Vector2(100, 32);
            var box = (RectTransform)root.Find("Background");
            box.anchorMin = box.anchorMax = box.pivot = new Vector2(.5f, .5f);
            box.anchoredPosition = new Vector2(-36, 0);
            box.localScale = Vector3.one * .56f;
            var label = root.Find("Label").GetComponent<TextMeshProUGUI>();
            var rect = label.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = new Vector2(15, 0);
            rect.sizeDelta = new Vector2(70, 32);
            label.alignment = TextAlignmentOptions.Center;
            label.enableAutoSizing = true;
            label.fontSizeMin = 12;
            label.fontSizeMax = 17;
            label.color = Color.white;
            // TMP creates its canvas renderer in Awake. A hidden ready
            // layer can delay that until after the hand is dealt.
            if (label.isActiveAndEnabled)
            {
                label.outlineColor = Color.black;
                label.outlineWidth = .23f;
            }
            label.raycastTarget = true;
            SortCaption(toggle);
            toggle.onValueChanged.AddListener(new UnityAction<bool>(SortChanged));
            sort = toggle;
        }
        var control = (RectTransform)toggle.transform;
        control.anchorMin = control.anchorMax = onPile ? Vector2.zero : pile.anchorMin;
        control.anchoredPosition = (onPile ? Vector2.zero : pile.offsetMin) + new Vector2(0, 315);
    }

    private static void SortChanged(bool sorted)
    {
        var cards = ILRPanelBase.FindILRPanel<BattlePanel>().FindILRSubPanel<CardPanel>();
        if (!sorted)
        {
            // Restore overlap before InitLocation remembers the sibling for a
            // hover or failed drag. Skip cards still in the deal animation.
            var hand = cards.GetHandCards();
            var parent = cards.GetHanCardContainer();
            int sibling = 0;
            for (int i = 0; i < hand.Count; i++)
                if (hand[i].transform.parent == parent) hand[i].transform.SetSiblingIndex(sibling++);
        }
        cards.SortHandCards();
    }

    private static int HandOrder(CardConfig card, List<CardConfig> catalogue)
    {
        bool variation = card.career == Career.LingZhiShi && card.subcategory == Subcategory.Growth && card.hidden;
        int group = !card.hidden && card.sect != Sect.InvalidSect ? 2 :
            (variation || (!card.hidden && card.career != Career.InvalidCareer) ? 1 : 0);
        // Card IDs do not encode catalogue order. Use the base row in the
        // same list the catalogue enumerates, retaining the variation's phase.
        int id = CardFactory.GetBaseCardId(variation ? card.linkageId : card.id);
        int row = catalogue.IndexOf(CardFactory.FindCardConfig(id));
        return (group - (int)card.level * 3) * (catalogue.Count + 1) + row;
    }

    public static bool OrderHand(HandCardLayout layout, List<Transform> views)
    {
        var toggle = SortToggle(layout);
        if (toggle == null || !toggle.gameObject.activeSelf || !toggle.isOn) return false;
        var catalogue = ConfigManager.GetCardConfigs(getOriginal: true);
        var keys = new long[views.Count];
        // The game has already copied the attached children for this layout.
        // Sort just that snapshot. The true hand slot breaks exact ties.
        for (int i = 0; i < views.Count; i++)
        {
            var view = views[i];
            var card = view.GetComponent<ILRComponentBridge>().GetILRObject<CardItem>();
            long key = ((long)HandOrder(card.cardConfig, catalogue) << 32) + card.cardInfo.index;
            int j = i;
            while (j > 0 && keys[j - 1] > key)
            {
                keys[j] = keys[j - 1];
                views[j] = views[j - 1];
                j--;
            }
            views[j] = view;
            keys[j] = key;
        }
        for (int i = 0; i < views.Count; i++) views[i].SetSiblingIndex(i);
        return true;
    }

    public static void ReorderIfSorted(CardPanel cards)
    {
        var layout = cards.m_HandCardLayout;
        if (layout == null) return;
        var toggle = SortToggle(layout);
        if (toggle != null && toggle.gameObject.activeSelf && toggle.isOn && !cards.isDealingCards &&
            CardItem.draggingCard == null) cards.SortHandCards();
    }

    public static bool ProtectedPair(CardItem a, CardItem b)
    {
        int first = a.cardInfo.id, second = b.cardInfo.id;
        return first == Tea || second == Tea || HigherFeather(first) || HigherFeather(second);
    }

    public static bool GridDrop(CardPanel panel, CardItem moved, CardGrid grid)
    {
        // On the board, only Tea and exact duplicates can spend these cards.
        // A genuine insertion shifts the other cards without upgrading them.
        int id = moved.cardInfo.id;
        if (id == Tea || (id == Feather2 && grid.GetCard()?.cardInfo.id == Feather2))
        {
            if (panel.TryInsertCard(moved)) return false;
            panel.StopInsertPerview();
            moved.ResetLocation();
            return false;
        }
        return true;
    }

    private static Button CreateButton(int material)
    {
        var layer = ILRPanelBase.FindILRPanel<BattlePanel>().readyLayer;
        var template = layer.transform.Find("Fixed/OpponentInfoPanel/Window/HideableUI/" +
            "XianMoStrategyItemContainer/SelectedXianMoStrategyItem");
        var icon = template.Find("XianMoStrategyIconItem");
        var bg = Object.Instantiate(icon.Find("ActiveBG").GetComponent<Image>(),
            layer.playerSelfInfoItem.transform, false);
        bg.name = material == Feather ? "SpiritFeatherUpgrade" : "SpringCourseTeaUpgrade";
        // The three existing slots are centered at 585, 705 and 825. Leave 465 clear.
        bg.rectTransform.anchoredPosition = new Vector2(material == Feather ? 225f : 345f, EngravingPayload.MaterialY(layer));
        bg.raycastTarget = true;
        var mask = (RectTransform)Object.Instantiate(icon.Find("CardMask"), bg.transform, false);
        mask.sizeDelta = new Vector2(-48f, -48f); // same 68-unit opening as the 80-unit icon
        mask.Find("MixedCardFaceRoot").gameObject.SetActive(false);
        var art = mask.Find("CardIcon").GetComponent<Image>();
        art.gameObject.SetActive(true);
        art.rectTransform.localScale = Vector3.one;
        mask.gameObject.SetActive(true);
        art.LoadSprite(AssetNameUtil.GetCardSpriteName(material), AssetNameUtil.DEFAULT_CARD_SPRITE_NAME, false, default);
        Object.Instantiate(icon.Find("Outline"), bg.transform, false);
        var label = Object.Instantiate(template.Find("NameLabel").GetComponent<TextMeshProUGUI>(), bg.transform, false);
        label.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 116f);
        label.fontSizeMin = 11f;
        label.text = TranslateUtil.GetCardNameTranslate(material);
        var button = bg.gameObject.AddComponent<Button>();
        button.targetGraphic = bg;
        button.onClick.AddListener(material == Feather ? new UnityAction(OpenFeather) : new UnityAction(OpenTea));
        return button;
    }

    public static void RefreshMaterials(CardPanel cards)
    {
        if (cards == null || cards != owner) return;
        // A hand change can reuse a card object for a different card.
        warned = null;
        var manager = BattleManager.Instance;
        var status = manager.currentGameStatus;
        bool feather = false, tea = false;
        bool local = status != null && !manager.isSpectating && !manager.isRealtimeSpectating &&
            status.playerPrivateData != null && status.SelfIsPlayer() && status.playerPrivateData.uid == GameClientUtil.uid;
        var sources = local ? UltimateSources() : null;
        var hand = cards.GetHandCards();
        for (int i = 0; i < hand.Count; i++)
        {
            var card = hand[i];
            int id = card.cardInfo.id;
            SetAura(card, IsSource(sources, id));
            feather |= local && HigherFeather(id);
            tea |= local && id == Tea;
        }
        var used = cards.GetUsedCards();
        for (int i = 0; i < used.Count; i++)
        {
            SetAura(used[i], IsSource(sources, used[i].cardInfo.id));
            feather |= local && HigherFeather(used[i].cardInfo.id);
        }
        HandCopyPayload.RefreshCopies(cards, local);
        if (local && !feather) feather = FeatherStoragePayload.HasFeather(ILRPanelBase.FindILRPanel<BattlePanel>());
        var f = featherButton;
        var t = teaButton;
        if (feather && f == null) featherButton = f = CreateButton(Feather);
        if (tea && t == null) teaButton = t = CreateButton(Tea);
        if (f != null && f.gameObject.activeSelf != feather) f.gameObject.SetActive(feather);
        if (t != null && t.gameObject.activeSelf != tea) t.gameObject.SetActive(tea);
    }

    private static bool Ready(PlayerSelfInfoItem self)
    {
        var manager = BattleManager.Instance;
        if (manager == null || manager.currentScene != SceneType.修炼阶段 || manager.isSpectating ||
            manager.isRealtimeSpectating || manager.selfHasShowSettled || GameClientUtil.isReconnectingToRoom ||
            CardItem.draggingCard != null || self == null) return false;
        var status = manager.currentGameStatus;
        return status != null && status.playerPrivateData != null && status.SelfIsPlayer() && status.SelfAlive() &&
            status.playerPrivateData.uid == GameClientUtil.uid && !self.cardPanel.isDealingCards &&
            self.cardPanel.GetCanvasGroup().blocksRaycasts;
    }

    private static bool PendingChoice()
    {
        var choice = BattleManager.Instance.currentGameStatus?.playerPrivateData?.cardSelectionData;
        return choice != null && choice.selected == 0 && choice.group != null && choice.group.cardIds.Count != 0;
    }

    private static int RecipeOutput(int strategy)
    {
        switch (strategy)
        {
            case 36001: return Bodybuilding; // Body Tempering
            case 36002: return 2000015; // Enlightenment
            case 36003: return 2000014; // Mystic Body Tempering
            default: return 0;
        }
    }

    private static bool IsRecipeOutput(CardConfig card, int output) =>
        CardFactory.GetBaseCardId(card.id) == output;

    // A future partner may still be drawn. Check only this card against
    // the owned recipe, in the same order as GetMiJuePillCardId.
    private static int IngredientFor(PlayerSelfInfoItem self, CardConfig card)
    {
        if ((card.rarity != 0 && card.rarity != 1) || card.hidden || card.subcategory == Subcategory.Growth)
            return 0;
        int output;
        if (card.level == Level.ZhuJi && self.HasXianMoStrategy(36001)) output = RecipeOutput(36001);
        else if (card.level == Level.HuaShen && self.HasXianMoStrategy(36002)) output = RecipeOutput(36002);
        else if (card.level == Level.HuaShen && self.HasXianMoStrategy(36003)) output = RecipeOutput(36003);
        else return 0;
        return IsRecipeOutput(card, output) ? 0 : output;
    }

    // The player can click these otherwise passive fates. Keep the native
    // strategy category, tooltip and localized name intact.
    public static void RecipeFrame(XianMoStrategyIconItem icon, int strategy)
    {
        if (RecipeOutput(strategy) == 0 || icon == null) return;
        var manager = BattleManager.Instance;
        var status = manager.currentGameStatus;
        if (status == null || status.playerPrivateData == null || manager.isSpectating ||
            manager.isRealtimeSpectating || !status.SelfIsPlayer() ||
            status.playerPrivateData.uid != GameClientUtil.uid) return;
        icon.m_PassiveBG.SetActive(false);
        icon.m_ActiveBG.SetActive(true);
    }

    public static void Open(SelectedXianMoStrategyItem item)
    {
        int output = RecipeOutput(item.strategyId);
        if (output != 0) OpenPicker(output, item.strategyId);
    }

    private static void OpenFeather() => OpenPicker(Feather, 0);
    private static void OpenTea() => OpenPicker(Tea, 0);
    private static bool IsUpgrade(int output) => output == Feather || output == Tea;

    private static void OpenPicker(int output, int strategy)
    {
        var battle = ILRPanelBase.FindILRPanel<BattlePanel>();
        var self = battle.readyLayer.playerSelfInfoItem;
        if (!Ready(self) || (strategy != 0 && !self.HasXianMoStrategy(strategy)) || PendingChoice()) return;
        var picker = battle.FindILRSubPanelRuntime<CardSelectionPanel>();
        if (picker == null || !picker.hiding) return;
        if (pickerPanel != picker) cancelButton = null;
        ILRPanelBase.FindILRPanel<TooltipsPanel>()?.FindILRSubPanel<TalentDescriptionPanel>()?.Hide();
        warned = null;
        pickerPanel = picker;
        outputId = output;
        picker.Show();
    }

    // The deck list may be sparse. Save the card's actual slot, never the
    // list offset or its position after visually sorting the hand.
    private static int CardAt(BattlePanel battle, CardPanel cards, CardPosition zone, int i,
        out int slot, out int skin)
    {
        slot = i;
        skin = 0;
        if (zone != CardPosition.Hand && zone != CardPosition.Used) return FeatherStoragePayload.Stored(battle, zone, i);
        var list = zone == CardPosition.Hand ? cards.GetHandCards() : cards.GetUsedCards();
        if (i >= list.Count) return -1;
        var card = list[i];
        slot = card.cardInfo.index;
        skin = card.skinId;
        return card.cardInfo.id;
    }

    private static int FindMaterial(BattlePanel battle, CardPanel cards, int output, out CardPosition zone, out int slot, int targetId = 0)
    {
        zone = CardPosition.Hand;
        slot = -1;
        if (output == Tea)
        {
            var hand = cards.GetHandCards();
            for (int i = 0; i < hand.Count; i++)
            {
                if (hand[i].cardInfo.id != Tea) continue;
                slot = i;
                return Tea;
            }
            return 0;
        }
        for (var z = CardPosition.Hand; z <= CardPosition.DreamXiuWeiCunQu; z++)
        {
            for (int i = 0; ; i++)
            {
                int id = CardAt(battle, cards, z, i, out int index, out _);
                if (id < 0) break;
                if (id == Feather2 || (slot < 0 && id == Feather3 && targetId != Feather2))
                {
                    zone = z;
                    slot = index;
                    if (id == Feather2) return id;
                }
            }
            // Prefer the lower level within each group, but never search the
            // deck or a store once a higher-priority group has supplied one.
            if (slot >= 0 && (z == CardPosition.Hand || z == CardPosition.Used)) return Feather3;
        }
        return slot < 0 ? 0 : Feather3;
    }

    private static bool UpgradeTarget(int id, int cost)
    {
        if (id <= 0 || id == Tea) return false;
        var config = CardFactory.FindCardConfig(id);
        if (config == null || config.noUpgrade) return false;
        if (cost == Tea) return config.rarity == 0;
        if (id == Feather || id == Feather3) return false;
        if (id == Feather2) return cost == Feather2;
        return config.rarity == 0 && (config.desc.Contains("灵气") || config.desc.Contains("身法"));
    }

    private static void BuildUpgradeRows(CardPanel cards, int output, List<Row> rows)
    {
        var battle = cards.m_BattlePanel;
        int cost = FindMaterial(battle, cards, output, out var costZone, out int costSlot);
        if (cost == 0) return;
        bool reservedFeather = false;
        int pairTargets = 0;
        var sources = UltimateSources();
        var last = output == Tea ? CardPosition.Used : CardPosition.DreamXiuWeiCunQu;
        for (var zone = CardPosition.Hand; zone <= last; zone++)
        {
            for (int i = 0; ; i++)
            {
                int id = CardAt(battle, cards, zone, i, out int slot, out int skin);
                if (id < 0) break;
                if (output == Feather && id == Feather2)
                {
                    // Reserve the first level 2 for pairs, even if a level 3
                    // in a higher-priority zone pays for ordinary upgrades.
                    if (!reservedFeather) { reservedFeather = true; continue; }
                    if (!UpgradeTarget(id, Feather2)) continue;
                    pairTargets++;
                }
                else if ((zone == costZone && slot == costSlot) || !UpgradeTarget(id, cost)) continue;
                if (zone != CardPosition.Hand && zone != CardPosition.Used)
                    skin = CardSkinModule.GetEquipedCardSkin(id);
                var row = new Choice { id = id, skinId = skin };
                row.zone = zone;
                row.slot = slot;
                row.shiny = IsSource(sources, id);
                rows.Add(row);
            }
        }
        if (cost == Feather3 && (pairTargets == 0 || rows.Count > pairTargets))
            Warn(attempt: pairTargets == 0 ? 0 : 1, craft: false, cardId: Feather3);
    }

    // A pooled Insight cell can next display a hand card or a different picker.
    public static void ShowLocation(CardItem card, Choice row)
    {
        var bandRoot = card.movableRT.Find("UpgradeSlot");
        var label = bandRoot == null ? null : bandRoot.GetComponentInChildren<TextMeshProUGUI>(true);
        var zone = row == null ? CardPosition.Hand : row.zone;
        if (zone == CardPosition.Hand)
        {
            if (label != null) label.rectTransform.parent.gameObject.SetActive(false);
            return;
        }
        if (label == null)
        {
            var battle = ILRPanelBase.FindILRPanel<BattlePanel>();
            var template = battle.transform.Find("ReportPanel/Window/Content/Toggles/ReportReasonToggle/Label");
            // Clear the last line even on seven-line descriptions.
            var band = new GameObject("UpgradeSlot").AddComponent<Image>();
            // Below the face there is no card graphic to hit. Unity routes
            // clicks on this child to the same CardItem as clicks on the art.
            band.raycastTarget = true;
            band.color = new Color(.055f, .06f, .075f, .78f);
            var tag = band.rectTransform;
            tag.SetParent(card.movableRT, false);
            tag.anchorMin = tag.anchorMax = new Vector2(.5f, 0);
            tag.anchoredPosition = new Vector2(0, -4);
            tag.sizeDelta = new Vector2(82, 24);
            label = Object.Instantiate(template.GetComponent<TextMeshProUGUI>(), tag, false);
            label.name = "FeatherLocation";
            label.GetComponent<Localize>().enabled = false;
            label.raycastTarget = false;
            var rect = label.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(82, 28);
            label.enableAutoSizing = true;
            label.fontSizeMin = 16;
            label.fontSizeMax = 22;
            label.alignment = TextAlignmentOptions.Center;
            label.color = Color.white;
        }
        bool en = InternalSettingsManager.settings.language == LanguageType.English;
        bool tw = InternalSettingsManager.settings.language == LanguageType.繁體中文;
        string name = zone == CardPosition.Used ? (en ? "Deck" : tw ? "牌組" : "牌组") :
            zone == CardPosition.DreamXiuWeiCunQu ? (en ? "Dream" : tw ? "夢境" : "梦境") :
            zone == CardPosition.Relic5 ? (en ? "Library" : tw ? "書閣" : "书阁") :
            zone == CardPosition.Talent199 ? (en ? "Storage" : tw ? "存儲" : "存储") :
            (en ? "Furnace" : tw ? "熔爐" : "熔炉");
        label.text = name + " " + (row.slot + 1).ToString(CultureInfo.InvariantCulture);
        label.rectTransform.parent.gameObject.SetActive(true);
    }

    // The move identifies only the two inputs. Reject either copy of the
    // recipe's result, then use the game's result for the selected pair.
    private static int Result(PlayerSelfInfoItem self, int output, CardItem a, CardItem b)
    {
        if (IsRecipeOutput(a.cardConfig, output) || IsRecipeOutput(b.cardConfig, output)) return 0;
        int id = CardItem.GetMiJuePillCardId(self, a.cardConfig, b.cardConfig);
        return CardFactory.GetBaseCardId(id) == output ? id : 0;
    }

    private static void BuildRows(PlayerSelfInfoItem self, int output, List<Row> rows)
    {
        rows.Clear();
        if (IsUpgrade(output)) { BuildUpgradeRows(self.cardPanel, output, rows); return; }
        var hand = self.cardPanel.GetHandCards();
        for (int i = 0; i < hand.Count; i++)
        {
            var card = hand[i];
            for (int j = 0; j < hand.Count; j++)
            {
                if (i == j || Result(self, output, card, hand[j]) == 0) continue;
                var row = new Choice { id = card.cardInfo.id, skinId = card.skinId };
                row.slot = i;
                var aura = Aura(card);
                row.shiny = aura != null && aura.activeSelf;
                rows.Add(row);
                break;
            }
        }
    }

    // Native Insight owns its own pool. Only the current display list is used
    // here, so its single-choice cells never acquire recipe slots or checks.
    public static bool Prepare(CardSelectionPanel panel)
    {
        if (pickerPanel != panel) return false;
        var cancel = cancelButton;
        if (Output(panel) == 0 || PendingChoice())
        {
            Finish(panel);
            // Only the native picker needs the original controls back.
            // Its first refresh runs before the incoming panel is drawn.
            if (cancel != null && cancel.gameObject.activeSelf)
            {
                cancel.gameObject.SetActive(false);
                panel.m_HideButton.gameObject.SetActive(true);
                panel.m_View.gameObject.SetActive(true);
                panel.m_ConfirmButton.interactable = true;
                Title(panel, null);
                Caption(panel.m_ConfirmButton.transform.GetChild(0), null);
            }
            return false;
        }
        var rows = panel.m_ShowingCellDatas;
        BuildRows(panel.playerSelfItem, Output(panel), rows);
        var confirm = panel.m_ConfirmButton;
        if (cancel == null)
        {
            cancel = Object.Instantiate(confirm, confirm.transform.parent, false);
            cancel.name = "YuHeCancel";
            cancel.onClick.RemoveAllListeners();
            cancel.onClick.AddListener(new UnityAction(panel.Hide));
            cancelButton = cancel;
        }
        cancel.gameObject.SetActive(true);
        panel.m_HideButton.gameObject.SetActive(false);
        panel.m_View.gameObject.SetActive(rows.Count != 0);
        confirm.interactable = false;
        Captions(panel);
        return true;
    }

    private static void Caption(Transform target, string text)
    {
        var localize = target.GetComponent<Localize>();
        localize.enabled = text == null;
        if (text == null) localize.OnLocalize(true);
        else target.GetComponent<TextMeshProUGUI>().text = text;
    }

    private static void Title(CardSelectionPanel panel, string text)
    {
        // The Insight title is 600 units wide. Recipes hide its adjacent Hide
        // button, leaving space for the full localized elixir name.
        var label = (RectTransform)panel.transform.Find("Window/Title/Title01");
        label.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, text == null ? 600f : 1500f);
        Caption(label, text);
    }

    private static void Captions(CardSelectionPanel panel)
    {
        bool en = InternalSettingsManager.settings.language == LanguageType.English;
        bool tw = InternalSettingsManager.settings.language == LanguageType.繁體中文;
        int output = Output(panel);
        bool upgrade = IsUpgrade(output);
        string title;
        if (panel.m_ShowingCellDatas.Count == 0)
        {
            if (upgrade) title = en ? "No upgrade targets" : tw ? "無可升級的卡牌" : "无可升级的卡牌";
            else title = en ? "No matching pair" : tw ? "無可合成的手牌" : "无可合成的手牌";
        }
        else
        {
            string name = TranslateUtil.GetCardNameTranslate(output);
            if (upgrade) title = en ? "Upgrade with " + name : "使用" + name + (tw ? "升級" : "升级");
            else title = (en ? "Craft " : tw ? "煉製" : "炼制") + name;
        }
        Title(panel, title);
        Caption(panel.m_ConfirmButton.transform.GetChild(0), en ? "OK" : tw ? "確定" : "确定");
        Caption(cancelButton.transform.GetChild(0), en ? "Cancel" : "取消");
    }

    public static void Finish(CardSelectionPanel panel)
    {
        // OnHide runs at the start of the fade. Leave the visible controls
        // and captions alone until Prepare knows which picker opens next.
        if (Output(panel) == 0) return;
        confirmations = 0;
        outputId = 0;
    }

    public static void TimeUp()
    {
        var battle = ILRPanelBase.FindILRPanel<BattlePanel>();
        if (battle == null) return;
        warned = null;
        var picker = battle.FindILRSubPanel<CardSelectionPanel>();
        if (picker != null && Output(picker) != 0 && !picker.hiding) picker.Hide();
    }

    private static CardItem InHand(List<CardItem> hand, Choice row)
    {
        int index = row.slot;
        if (index < 0 || index >= hand.Count) return null;
        var card = hand[index];
        var info = card.cardInfo;
        return info.position == CardPosition.Hand && info.index == index && info.id == row.id ? card : null;
    }

    private static void RefreshSelection(CardSelectionPanel panel, bool canConfirm)
    {
        panel.m_ConfirmButton.interactable = canConfirm;
        panel.m_View.RefreshItems();
    }

    private static void CloseConfirmed(CardSelectionPanel panel)
    {
        panel.m_ConfirmButton.interactable = false;
        panel.Hide();
    }

    public static void Click(CardSelectionPanel panel, int index)
    {
        var rows = panel.m_ShowingCellDatas;
        if (panel.hiding || index < 0 || index >= rows.Count || ((Choice)rows[index]).dim) return;
        var self = panel.playerSelfItem;
        if (!Ready(self)) { panel.Hide(); return; }
        var row = (Choice)rows[index];
        confirmations = 0;
        row.selected = !row.selected;
        if (IsUpgrade(Output(panel)))
        {
            for (int i = 0; i < rows.Count; i++)
                if (i != index) ((Choice)rows[i]).selected = false;
            RefreshSelection(panel, row.selected);
            return;
        }
        var hand = self.cardPanel.GetHandCards();
        CardItem first = null;
        int count = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            if (!((Choice)rows[i]).selected) continue;
            var card = InHand(hand, (Choice)rows[i]);
            if (card == null || (first != null && Result(self, Output(panel), first, card) == 0))
            {
                panel.Hide();
                return;
            }
            first = card;
            count++;
        }
        for (int i = 0; i < rows.Count; i++)
        {
            var other = (Choice)rows[i];
            var card = InHand(hand, other);
            other.dim = !other.selected && (card == null || count == 2 ||
                (count == 1 && Result(self, Output(panel), first, card) == 0));
        }
        RefreshSelection(panel, count == 2);
    }

    private static void ConfirmUpgrade(CardSelectionPanel panel, PlayerSelfInfoItem self)
    {
        var rows = panel.m_ShowingCellDatas;
        Choice target = null;
        for (int i = 0; i < rows.Count; i++)
        {
            if (!((Choice)rows[i]).selected) continue;
            if (target != null) { panel.Hide(); return; }
            target = (Choice)rows[i];
        }
        if (target == null) return;
        var zone = target.zone;
        int slot = target.slot;
        int id = target.id;
        var cards = self.cardPanel;
        int cost = FindMaterial(cards.m_BattlePanel, cards, Output(panel), out var costZone, out int costSlot, id);
        if (cost == 0 || (zone == costZone && slot == costSlot) || !UpgradeTarget(id, cost) ||
            !FeatherUpgradePayload.Matches(cards, zone, slot, id) || !FeatherUpgradePayload.Matches(cards, costZone, costSlot, cost))
        {
            panel.Hide();
            return;
        }
        if (id == Feather2 && cost == Feather2 && confirmations == 0)
        {
            confirmations = 1;
            Warn(attempt: 1, craft: false, cardId: Feather2);
            return;
        }
        CloseConfirmed(panel);
        if (zone == CardPosition.Hand && costZone == CardPosition.Hand)
        {
            var hand = cards.GetHandCards();
            if (cost == Tea && hand[costSlot].CheckRongHui(self, hand[slot])) return;
            cards.TryUpgradeHandCard(hand[slot], hand[costSlot]);
        }
        else if (cost == Tea)
        {
            // The game can apply Tea directly to the occupied grid. No card
            // leaves the deck, so even a Switch card keeps its current face.
            var grids = cards.GetCardGrids();
            if (zone != CardPosition.Used || slot < 0 || slot >= grids.Count) return;
            var grid = grids[slot];
            if (!grid.unlocked || grid.index != slot) return;
            var card = grid.GetCard();
            if (card == null || card.cardInfo.id != id || card.cardInfo.index != slot ||
                card.cardInfo.position != CardPosition.Used) return;
            if (cards.IsInsertMode()) cards.StopInsertPerview();
            cards.MoveToGrid(cards.GetHandCards()[costSlot], grid);
        }
        else FeatherUpgradePayload.Upgrade(cards, zone, slot, id, costZone, costSlot, cost);
    }

    public static void Confirm(CardSelectionPanel panel)
    {
        if (panel.hiding) return;
        var self = panel.playerSelfItem;
        if (!Ready(self) || PendingChoice()) { panel.Hide(); return; }
        if (IsUpgrade(Output(panel))) { ConfirmUpgrade(panel, self); return; }
        var hand = self.cardPanel.GetHandCards();
        var rows = panel.m_ShowingCellDatas;
        CardItem a = null, b = null;
        for (int i = 0; i < rows.Count; i++)
        {
            if (!((Choice)rows[i]).selected) continue;
            var card = InHand(hand, (Choice)rows[i]);
            if (card == null || b != null) { panel.Hide(); return; }
            if (a == null) a = card;
            else b = card;
        }
        if (b == null) return;
        int output = Output(panel);
        int result = Result(self, output, a, b);
        if (result != 0 && output == Bodybuilding && UltimateSource(a.cardInfo.id, b.cardInfo.id))
        {
            int attempt = confirmations + 1;
            if (attempt < 3)
            {
                confirmations = attempt;
                Warn(attempt, true, 0);
                return;
            }
        }
        CloseConfirmed(panel);
        if (result != 0) self.cardPanel.TryFuseHandCard(a, b, result);
    }
}
