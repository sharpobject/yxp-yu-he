# 俞鹤，求你别搞我了！

**Yu He, Please Stop Trolling Me** is a preparation mod for Yi Xian Pai. Click Yu He’s fate to craft an elixir. Dragging two different cards across each other can no longer turn them into a pill by accident. Dragging matching copies together still upgrades them normally.

## Install

Download [the release ZIP](https://github.com/sharpobject/yxp-yu-he/releases/latest), import the ZIP in [Airexplosion’s mod manager](https://github.com/Airexplosion/yixianpai-mods), enable the mod, and start the game. Use one copy of these features at a time. If your client already includes the integrated Yu He mod, leave this plugin disabled.

There are no hotkeys. The in-game controls use the game’s language. The plugin supports English, Simplified Chinese and Traditional Chinese.

## During preparation

- **Yu He.** Click the diamond for your recipe. The picker shows hand cards with at least one eligible partner. Select two, then confirm. The recipe’s own output is excluded. Scroll to see larger hands. Cancel leaves the cards alone.
- **Spirit Feather and Spring Course Tea.** Click the material’s diamond and pick only the target. The material is selected for you. Tea in hand can upgrade a hand or deck card. Spirit Feather also supports eligible cards in storage. It searches the hand first, then the deck, then storage. A warning flags spending a level 3 Feather. To merge two level 2 Spirit Feathers into a level 3, select the second Feather. The first **OK** shows a red warning. Press **OK** again to merge, or **Cancel** to keep both. Choosing a different target resets the warning. A level 3 Feather can never pay for this merge. Dragging Tea or a level 2 or 3 Feather onto another card cannot spend it.
- **Spending warnings.** Future Ultimate ingredients glow. Trying to refine or exchange one, an eligible level 1 or 2 recipe ingredient, or protected Catnip shows a warning. The third consecutive refine or second consecutive exchange goes through. Crafting with a future Ultimate ingredient in the Foundation recipe takes three confirmations. Catnip exchange always warns. Refining it warns when the relevant cat combinations are present.
- **Sort hand.** Use the checkbox by the exchange pile. Lower phases go to the right. Within a phase the groups are other cards, side jobs and regular sect cards, each in catalogue order. Only the visible fan moves. Rules that use hand order still see the original positions.
- **Fortune Teller.** Left-click a Switch card in the deck to flip it. Returning one to hand preserves its face.
- **Engravings.** Drag the tab under a deck slot to another legal slot. Carefree follows the only eligible card after a deck move. An invalid placement shows a warning. Hover to see eligible slots.
- **Copy previews.** M – Spiritage Sword points to the rightmost qualifying Qi card in the real hand. Dream – Echo Formation points to every eligible target. A single target lends its art to the copying card, which keeps its name and rules. These lines predict eligibility. The server decides the combat result, and a few Qi effects can differ from the printed rule.

## Requests and limitations

This plugin uses the existing game connection. It has no external services, telemetry or native libraries. Confirming a recipe or upgrade uses normal game card actions. Moving a Switch card can send two or three moves. Feather upgrades can withdraw and return cards, request the current hand to check positions, and refresh the board. Carefree can issue an engraving assignment after a deck move. A series of moves is not atomic. If a connection drops, check the refreshed board before trying again. Sorting and drawing previews are local. Combat rules are unchanged.

Version 0.1.1 targets Yi Xian Pai 1.8.4 (Steam build 27809384) and Mod Manager 1.1.1. A level 3 Feather in hand no longer hides a pair of level 2 Feathers in the deck or storage. In a mixed picker the opening warning explains which targets spend the level 3. When only the pair is available, the warning appears on the first **OK**.

The SDK checks, interpreter tests and simulated move tests are offline. A full live match using the Windows manager has not been tested. Updates to card or panel layouts can require a plugin update.

## Build

Use Python 3.9 or newer, .NET 9 and [Airexplosion’s SDK](https://github.com/Airexplosion/yixianpai-mod-sdk) at commit `b49e391effeba3ed96bd73cd0e1b536bb7fc7f4e`. Provide private, unmodified references from a matching game installation. The directory must contain `DarkSun.HotUpdate.dll`, with the full managed reference set (including `mscorlib.dll`, `Assembly-CSharp.dll` and ILRuntime) beside it or under `managed/`. See the [SDK reference setup](https://github.com/Airexplosion/yixianpai-mod-sdk/blob/main/docs/getting-started.md).

```sh
python3 tests/moves/run.py
python3 build.py --sdk /path/to/yixianpai-mod-sdk --refs /path/to/refs --pack
python3 tests/ilruntime/run.py --sdk /path/to/yixianpai-mod-sdk --refs /path/to/refs
```

The build prepares a compile-only reference under `.build/` so C# can call the existing game members directly. It draws the tab and warning artwork from `tools/DrawTabs`, builds `plugins/YuHe.dll`, checks the compiled member references and hook targets, runs the SDK checker and verifies the two ZIP entries. Only the plugin and manifest go into the release. Keep game files and SDK binaries out of the repository.

The [interpreter tests](tests/ilruntime/README.md) can also exercise the same plugin with the two SDK assemblies bundled in the manager.

The original mod code and tab artwork are released under [WTFPL v2](LICENSE). The game and SDK belong to their respective authors.
