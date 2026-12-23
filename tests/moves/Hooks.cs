// Simulate the SDK surface needed by the two card movement fixtures.
namespace Proto {}
namespace Yx.ModSdk.Hooks {}
namespace UnityEngine.EventSystems {
    class PointerEventData {
        public enum InputButton { Left, Right }
        public InputButton button;
        public bool dragging;
    }
}
enum CardUseType { 修炼阶段 }
static class YuHePayload {
    public static CardPanel refreshed;
    public static void RefreshMaterials(CardPanel p) => refreshed = p;
}
namespace Yx.Shared {
    class HookContext {
        public object Instance;
        public object[] Args;
        public bool skipped;
        public void Skip(object result) => skipped = true;
    }
}
namespace Yx.ModSdk {
    using Yx.Shared;

    class ModContext {
        public ModContext Hooks => this;
        public Dictionary<string, Func<HookContext, bool>> pre = new();
        public Dictionary<string, Action<HookContext>> post = new();
        public void Prefix(string owner, string name, int n, Func<HookContext, bool> cb) => pre.Add(name, cb);
        public void Postfix(string owner, string name, int n, Action<HookContext> cb) => post.Add(name, cb);
    }
}
