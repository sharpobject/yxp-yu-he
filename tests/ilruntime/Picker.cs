using System;
using Proto;
using Yx.ModSdk.Hosting;
using Yx.ModSdk.Hooks;
using Yx.Shared;
using Choice = YuHePayload.Choice;

public static partial class Rules
{
    // Exercise the installed cell and OK hooks. Supply the local player
    // and intercept rendering and outbound calls in this offline domain.
    static PlayerSelfInfoItem player;
    static bool enabled;
    static int warnings, warnedId, attempt, calls;
    static object[] handUpgrade, deckUpgrade;
    static bool fellThrough;

    static bool UnexpectedNativeCall(HookContext h)
    {
        fellThrough = true;
        h.Skip(null);
        return false;
    }

    static void Stub(string owner, string method, int count, Func<HookContext, bool> handler)
    {
        var site = SdkRuntime.Hooks.GetOrAddSite(owner, method, count);
        HookInstaller.Apply(site);
        SdkRuntime.Hooks.AddPrefix(site, "yx.loader", handler);
    }

    static bool Close(HookContext h)
    {
        var panel = (CardSelectionPanel)(h.Instance ?? h.Args[0]);
        panel.hiding = true;
        YuHePayload.Finish(panel);
        h.Skip(null);
        return false;
    }

    static CardSelectionPanel OpenFeathers()
    {
        var panel = new CardSelectionPanel { hiding = false };
        YuHePayload.pickerPanel = panel;
        YuHePayload.outputId = 381;
        enabled = false;
        warnings = warnedId = attempt = calls = 0;
        handUpgrade = deckUpgrade = null;
        YuHePayload.BuildRows(player, 381, panel.m_ShowingCellDatas);
        return panel;
    }

    public static string TestPicker()
    {
        int before = checks;
        Check(YuHePayload.WarningText(1, false, 10381, LanguageType.English).Contains("Press OK again"), "pair warning in English");
        Check(YuHePayload.WarningText(1, false, 10381, LanguageType.简体中文).Contains("再按一次确定"), "pair warning in Simplified Chinese");
        Check(YuHePayload.WarningText(1, false, 10381, LanguageType.繁體中文).Contains("再按一次確定"), "pair warning in Traditional Chinese");
        Check(YuHePayload.WarningText(1, false, 20381, LanguageType.English).Contains("level 1 card"), "level 3 warning in mixed menu");

        player = new PlayerSelfInfoItem { m_CardPanel = new CardPanel() };
        Stub("CardSelectionPanel", "OnCellClicked", 1, UnexpectedNativeCall);
        Stub("CardSelectionPanel", "OnConfirmButtonClick", 0, UnexpectedNativeCall);
        Stub("TempHidePanelBase", "get_playerSelfItem", 0, h => { h.Skip(player); return false; });
        Stub("YuHePayload", "Ready", 1, h => { h.Skip(true); return false; });
        Stub("YuHePayload", "PendingChoice", 0, h => { h.Skip(false); return false; });
        Stub("YuHePayload", "UltimateSources", 0, h => { h.Skip(null); return false; });
        Stub("FeatherStoragePayload", "Stored", 3, h => { h.Skip(-1); return false; });
        Stub("YuHePayload", "RefreshSelection", 2, h => { enabled = (bool)h.Args[1]; h.Skip(null); return false; });
        Stub("YuHePayload", "CloseConfirmed", 1, Close);
        Stub("ILRSubPanelBase", "Hide", 0, Close);
        Stub("YuHePayload", "Warn", 3, h => {
            warnings++;
            attempt = (int)h.Args[0];
            warnedId = (int)h.Args[2];
            h.Skip(null);
            return false;
        });
        Stub("CardPanel", "TryUpgradeHandCard", 2, h => { calls++; handUpgrade = h.Args; h.Skip(null); return false; });
        Stub("FeatherUpgradePayload", "Upgrade", 7, h => { calls++; deckUpgrade = h.Args; h.Skip(null); return false; });

        var hand = player.cardPanel.GetHandCards();
        var used = player.cardPanel.GetUsedCards();
        hand.Add(Card(20381, 0));
        hand.Add(Card(381, 1));
        var cost = Card(10381, 7);
        var target = Card(10381, 2);
        cost.cardInfo.position = target.cardInfo.position = CardPosition.Used;
        used.Add(cost);
        used.Add(target);
        var panel = OpenFeathers();
        var rows = panel.m_ShowingCellDatas;
        Check(rows.Count == 1 && rows[0].id == 10381 && ((Choice)rows[0]).zone == CardPosition.Used
            && ((Choice)rows[0]).slot == 2 && warnings == 0, "pair-only picker reserves the first deck Feather");
        panel.OnCellClicked(0);
        if (fellThrough) throw new Exception("Cell hook fell through: " + SdkRuntime.Log.Drain());
        Check(enabled && ((Choice)rows[0]).selected, "OK enabled on selecting the second Feather");
        panel.OnConfirmButtonClick();
        if (fellThrough) throw new Exception("OK hook fell through: " + SdkRuntime.Log.Drain());
        Check(!panel.hiding && enabled && warnings == 1 && warnedId == 10381 && calls == 0, "first OK warns only");
        panel.OnConfirmButtonClick();
        Check(panel.hiding && calls == 1 && warnings == 1 && deckUpgrade != null && handUpgrade == null,
              "second OK starts one deck upgrade");
        Check((CardPosition)deckUpgrade[1] == CardPosition.Used && (int)deckUpgrade[2] == 2 && (int)deckUpgrade[3] == 10381
           && (CardPosition)deckUpgrade[4] == CardPosition.Used && (int)deckUpgrade[5] == 7 && (int)deckUpgrade[6] == 10381,
              "restore slot 2, spend slot 7, keep the level 3");

        panel = OpenFeathers();
        panel.OnCellClicked(0);
        panel.OnConfirmButtonClick();
        panel.Hide();
        Check(panel.hiding && calls == 0 && warnings == 1 && YuHePayload.confirmations == 0, "cancel after warning");
        panel = OpenFeathers();
        panel.OnCellClicked(0);
        panel.OnConfirmButtonClick();
        used.RemoveAt(0);
        panel.OnConfirmButtonClick();
        Check(panel.hiding && calls == 0 && warnings == 1, "missing payment cannot consume the target or level 3");
        panel = OpenFeathers();
        Check(panel.m_ShowingCellDatas.Count == 0, "a level 3 cannot pay for a single level 2");
        panel.Hide();
        used.Insert(0, cost);
        panel = OpenFeathers();
        panel.OnCellClicked(0);
        panel.OnConfirmButtonClick();
        target.cardInfo.index = 4;
        panel.OnConfirmButtonClick();
        Check(panel.hiding && calls == 0 && warnings == 1, "target moved before second OK");

        hand.Add(Card(1000001, 2));
        hand[2].cardConfig.desc = "灵气";
        panel = OpenFeathers();
        Check(panel.m_ShowingCellDatas.Count == 2 && warnedId == 20381 && attempt == 1, "mixed menu level 3 warning");
        panel.OnCellClicked(1);
        panel.OnConfirmButtonClick();
        panel.OnCellClicked(0);
        panel.OnCellClicked(1);
        panel.OnConfirmButtonClick();
        Check(!panel.hiding && warnings == 3 && warnedId == 10381 && calls == 0, "changing target resets confirmation");
        panel.OnCellClicked(0);
        panel.OnConfirmButtonClick();
        Check(panel.hiding && calls == 1 && handUpgrade[0] == hand[2] && handUpgrade[1] == hand[0], "ordinary upgrade keeps hand priority");

        used.Clear();
        panel = OpenFeathers();
        Check(panel.m_ShowingCellDatas.Count == 1 && warnedId == 20381 && attempt == 0, "level 3 only");
        panel.Hide();
        hand.Clear();
        hand.Add(Card(10381, 0));
        hand.Add(Card(10381, 1));
        panel = OpenFeathers();
        Check(panel.m_ShowingCellDatas.Count == 1 && ((Choice)panel.m_ShowingCellDatas[0]).slot == 1, "hand pair");
        panel.OnCellClicked(0);
        panel.OnConfirmButtonClick();
        Check(calls == 0 && warnings == 1 && !panel.hiding, "hand pair warning");
        panel.OnConfirmButtonClick();
        Check(panel.hiding && calls == 1 && handUpgrade[0] == hand[1] && handUpgrade[1] == hand[0], "hand pair payment");
        used.Add(target);
        panel = OpenFeathers();
        Check(panel.m_ShowingCellDatas.Count == 2, "three level 2s leave two distinct targets");
        panel.OnCellClicked(1);
        panel.OnConfirmButtonClick();
        panel.OnCellClicked(1);
        Check(!enabled && YuHePayload.confirmations == 0, "unchecking resets the warning and disables OK");
        panel.OnCellClicked(1);
        panel.OnConfirmButtonClick();
        Check(!panel.hiding && warnings == 2 && calls == 0, "selecting again needs fresh confirmation");
        panel.OnConfirmButtonClick();
        Check(panel.hiding && calls == 1 && (CardPosition)deckUpgrade[1] == CardPosition.Used && (int)deckUpgrade[2] == 4
            && (CardPosition)deckUpgrade[4] == CardPosition.Hand && (int)deckUpgrade[5] == 0, "hand pays for selected deck Feather");
        Check(!fellThrough, "game selection suppressed for the entire picker");
        SdkRuntime.Hooks.RemoveOwner("yx.loader");
        player = null;
        return (checks - before).ToString() + " Feather picker checks";
    }
}
