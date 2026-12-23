# Offline ILRuntime tests

From the project root, use Python 3.9 or newer, the .NET 9 SDK and the same private references as the build. Use the original Steam build 27467814 hot-update assembly with its matching managed assemblies, including ILRuntime. Keep them outside the repository.

```sh
python3 build.py --sdk /path/to/yixianpai-mod-sdk --refs /path/to/refs
python3 tests/ilruntime/run.py --sdk /path/to/yixianpai-mod-sdk --refs /path/to/refs
```

The runner checks the game assembly hash and prints the tested plugin hash. It compiles a fixture in a temporary directory. The compiler sees extra public declarations so the tests can call the plugin's private helpers. The interpreter loads the original game, the SDK and the built plugin.

- Compare hook targets and registration counts with the build audit. Load and disable the plugin through the SDK and check for leftover handlers, timers and queued frame callbacks.
- Run the picker's row builder and the game's recipe calculation on synthetic hands. A test hook supplies the owned fate. Cases include a 30-card hand, all three recipes, stale rows, ordinary duplicates, and ingredient and output exclusions.
- Check material priority, sparse deck slots, upgrade eligibility, Catnip warnings, Ultimate source matching, copy predicates and hand sort keys.
- Bind plugin methods in ILRuntime. After disabling the plugin, run each hooked game method with a test prefix that skips its body and a test postfix that counts dispatches. The pinned SDK can dispatch a postfix twice on this path. The runner reports that count.

The runner does not launch Unity, connect to a server, or play a match. These checks do not verify rendering, pointer input, or server acceptance. Only the final binding and dispatch checks suppress scene-dependent static initializers.
