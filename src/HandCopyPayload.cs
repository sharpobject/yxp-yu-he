using System.Collections.Generic;
using System.Threading;
using Proto;
using UniRx;
using UnityEngine;
using UnityEngine.UI;

// These are preparation hints. The game still resolves the actual card in battle.
internal sealed class HandCopyPayload
{
    // Hand order always comes from the active CardPanel. Reuse the line
    // objects while the panel lives and release them when it is destroyed.
    static List<HandCopyPayload> lines;

    internal static void Close(CardPanel cards)
    {
        if (lines == null || (cards != null && lines.Count != 0 && lines[0].panel != cards)) return;
        for (int i = 0; i < lines.Count; ++i)
        {
            var line = lines[i];
            line.ClearArt();
            if (line.root != null)
            {
                line.root.gameObject.SetActive(false);
                Object.Destroy(line.root.gameObject);
            }
        }
        lines = null;
    }

    const int Spiritage = 262, Echo = 349;

    static bool GivesQi(CardConfig card)
    {
        if (card.hidden) return false;
        if (card.anima > 0) return true;
        // These regular cards grant Qi in their effects instead of the Qi field.
        switch (CardFactory.GetBaseCardId(card.id))
        {
            case 1000033: // Consonance Sword Formation
            case 1000043: // Flying Spirit Shade Sword
            case 1000063: // Cloud Sword - Spirit Coercion
            case 4000009: // Astral Move - Stand
            case 4000025: // Lake Hexagram
            case 4000062: // Star Trail Divination
            case 4000063: // Thunder and Lightning
            case 5000004: // Sky Spirit Tune
            case 6000003: // Grinding Ink
            case 8000007: // Spiritage Formation
            case 10000041: // Shura Roar
                return true;
            default:
                return false;
        }
    }

    static bool EchoCandidate(CardConfig card)
    {
        return card.cardType == CardType.Consume || card.cardType == CardType.Sustain;
    }

    // Read m_HandCards only when the cards change. Sorting moves their transforms
    // without changing which copy the server calls the rightmost one.
    public static void RefreshCopies(CardPanel cards, bool local)
    {
        if (lines != null && lines.Count != 0 && lines[0].panel != cards) Close(null);
        int count = 0;
        if (local && BattleManager.Instance.gameMode != GameMode.ReviewMode &&
            BattleManager.Instance.gameMode != GameMode.TA27Mode)
        {
            var deck = cards.GetUsedCards();
            var hand = cards.GetHandCards();
            for (int i = 0; i < deck.Count; ++i)
            {
                var source = deck[i];
                int id = CardFactory.GetBaseCardId(source.cardInfo.id);
                if (id != Spiritage && id != Echo) continue;
                int first = count;
                for (int j = hand.Count - 1; j >= 0; --j)
                {
                    var target = hand[j];
                    if (id == Spiritage ? !GivesQi(target.cardConfig) : !EchoCandidate(target.cardConfig)) continue;
                    if (lines == null) lines = new List<HandCopyPayload>();
                    if (count == lines.Count) lines.Add(new HandCopyPayload(cards));
                    lines[count++].Connect(source, target, id == Echo);
                    if (id == Spiritage) break;
                }
                // Echo gets a battle parameter. Keep its own illustration if
                // several hand positions are eligible, even for duplicates.
                if (count == first + 1) lines[first].Preview();
            }
        }
        if (lines == null) return;
        for (int i = count; i < lines.Count; ++i) lines[i].Hide();
    }

    readonly CardPanel panel;
    readonly RectTransform root;
    readonly Image glow, core, start, end;
    CardItem source, target;
    Image preview, left, right;
    Transform firstAnimation, secondAnimation;
    string compactArt;
    CancellationTokenSource compactLoad;
    bool single;

    static Image Ink(Transform parent, string name, Vector2 size)
    {
        var image = new GameObject(name).AddComponent<Image>();
        image.raycastTarget = false;
        image.rectTransform.SetParent(parent, false);
        image.rectTransform.sizeDelta = size;
        return image;
    }

    static Image Tip(Transform line, float x)
    {
        var tip = Ink(line, "Tip", new Vector2(11, 11));
        tip.rectTransform.anchorMin = tip.rectTransform.anchorMax = new Vector2(x, .5f);
        tip.rectTransform.anchoredPosition = Vector2.zero;
        tip.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
        Ink(tip.transform, "Center", new Vector2(5, 5));
        return tip;
    }

    HandCopyPayload(CardPanel cards)
    {
        panel = cards;
        root = new GameObject("HandCopy").AddComponent<RectTransform>();
        root.SetParent(cards.transform, false);
        glow = Ink(root, "Glow", Vector2.zero);
        var line = glow.rectTransform;
        var edge = Ink(line, "Edge", new Vector2(0, 4));
        edge.color = new Color(.04f, .06f, .12f, .65f);
        core = Ink(line, "Light", new Vector2(0, 2));
        edge.rectTransform.anchorMin = core.rectTransform.anchorMin = new Vector2(0, .5f);
        edge.rectTransform.anchorMax = core.rectTransform.anchorMax = new Vector2(1, .5f);
        start = Tip(line, 0);
        end = Tip(line, 1);
        // Use the same late-update overload that the Windows client binds.
        // The first line lives for the panel's lifetime, including when hidden.
        if (lines.Count == 0) Observable.EveryLateUpdate().Subscribe(DrawAll).AddTo(root);
    }

    static void DrawAll(long tick)
    {
        if (lines == null) return;
        for (int i = 0; i < lines.Count && lines[i].source != null; ++i) lines[i].Draw();
    }

    void Connect(CardItem from, CardItem to, bool echo)
    {
        source = from;
        target = to;
        single = false;
        Color tint = echo ? new Color(1, .73f, .23f) : new Color(.12f, .92f, 1);
        start.color = end.color = tint;
        core.color = Color.Lerp(tint, Color.white, .48f);
        tint.a = .24f;
        glow.color = tint;
        root.gameObject.SetActive(true);
    }

    // CardItem puts one cosmetic prefab in each active animation slot.
    // On split cards each half has its own slot under its Image.
    static Transform Animation(Transform slot)
    {
        return slot.gameObject.activeSelf && slot.childCount != 0 ? slot.GetChild(0) : null;
    }

    void ClearArt()
    {
        if (compactLoad != null)
        {
            compactLoad.Cancel();
            compactLoad.Dispose();
            compactLoad = null;
        }
        if (preview == null) return;
        preview.gameObject.SetActive(false);
        Object.Destroy(preview.gameObject);
        preview = left = right = null;
        firstAnimation = secondAnimation = null;
        compactArt = null;
    }

    void Preview()
    {
        single = true;
        var mask = source.m_IconImage.transform.parent;
        var split = target.m_MixedCardFaceRoot.activeSelf;
        var first = Animation(split ? target.m_LeftCardFace.transform : target.m_BackAnimRoot);
        var second = Animation(split ? target.m_RightCardFace.transform : target.m_FrontAnimRoot);
        // The retail Transcendent faces ship with a separate illustration
        // framed for a regular card. Their hidden Icon can hold an old sprite.
        string compact = !split && !target.m_IconImage.gameObject.activeSelf && CardSkinModule.IsAdvancedSkin(target.skinId)
            ? AssetNameUtil.GetCardSpriteName(target.cardInfo.id, target.skinId) : null;
        if (preview != null && ((left != null) != split || compactArt != compact ||
            !ReferenceEquals(firstAnimation, first) || !ReferenceEquals(secondAnimation, second)))
            ClearArt();

        if (preview == null)
        {
            preview = Ink(mask, "CopyArt", Vector2.zero);
            var rect = preview.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.anchoredPosition = Vector2.zero;
            firstAnimation = first;
            secondAnimation = second;
            compactArt = compact;
            if (split)
            {
                // Preserve both angled masks, their independent effects and
                // the divider. Only the illustration goes into the copier.
                preview.enabled = false;
                var pair = Object.Instantiate(target.m_MixedCardFaceRoot, rect, false).transform;
                left = pair.GetChild(0).GetChild(0).GetComponent<Image>();
                right = pair.GetChild(1).GetChild(0).GetComponent<Image>();
            }
            else if (compact != null)
            {
                compactLoad = new CancellationTokenSource();
                preview.LoadSprite(compact, AssetNameUtil.DEFAULT_CARD_SPRITE_NAME, false, compactLoad.Token);
            }
            else
            {
                // Both animation prefabs are centered on the illustration.
                // Keep them inside its mask so the rules are always readable.
                if (first != null) Object.Instantiate(first, rect, false);
                if (second != null) Object.Instantiate(second, rect, false);
            }
            if (split || first != null || second != null)
                foreach (var graphic in rect.GetComponentsInChildren<Graphic>(true))
                    graphic.raycastTarget = false;
        }
        else if (preview.transform.parent != mask) preview.rectTransform.SetParent(mask, false);
        // Match the target's orientation, including Dream cards. The copier
        // can itself be mirrored, so use the mask as the common parent.
        preview.rectTransform.localRotation = split || compact != null ?
            Quaternion.identity : target.m_IconImage.rectTransform.localRotation;
    }

    void Hide()
    {
        if (source == null) return;
        ClearArt();
        root.gameObject.SetActive(false);
        source = target = null;
    }

    static void UpdateHalf(Image copy, Image original)
    {
        // LoadSprite disables the Image while the addressable is pending.
        // A cloned Image has no load of its own to turn it back on.
        if (original.enabled) copy.sprite = original.sprite;
        if (copy.enabled != original.enabled) copy.enabled = original.enabled;
    }

    void Draw()
    {
        if (source == null || target == null || source.cardInfo == null || target.cardInfo == null) return;
        var scroll = panel.cardScroll;
        var manager = BattleManager.Instance;
        bool show = manager != null && manager.currentScene == SceneType.修炼阶段 &&
            !manager.isSpectating && !manager.isRealtimeSpectating &&
            scroll != null && scroll.isOpen && scroll.cardScrollVisibleLogic &&
            source.cardInfo.position == CardPosition.Used && target.cardInfo.position == CardPosition.Hand &&
            source.movableRT.gameObject.activeInHierarchy && target.movableRT.gameObject.activeInHierarchy;
        if (!single) ClearArt();
        else if (preview != null)
        {
            // Native sprites load asynchronously. Read each visible half
            // independently and leave its own Spine child in charge when animated.
            if (left != null)
            {
                UpdateHalf(left, target.m_LeftCardFace);
                UpdateHalf(right, target.m_RightCardFace);
            }
            else if (compactArt == null) preview.sprite = target.m_IconImage.sprite;
            bool paint = show && (left != null || preview.sprite != null);
            if (preview.gameObject.activeSelf != paint) preview.gameObject.SetActive(paint);
        }
        show &= CardItem.draggingCard == null;
        if (glow.gameObject.activeSelf != show) glow.gameObject.SetActive(show);
        if (!show) return;
        var a = root.InverseTransformPoint(source.movableRT.TransformPoint(new Vector3(0, -133, 0)));
        var b = root.InverseTransformPoint(target.movableRT.TransformPoint(new Vector3(-55, 133, 0)));
        var d = b - a;
        var line = glow.rectTransform;
        line.localPosition = (a + b) * .5f;
        line.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
        line.sizeDelta = new Vector2(d.magnitude, 8);
    }
}
