using System;
using System.Collections.Generic;
using Yx.ModSdk;
using Yx.ModSdk.Hooks;
using Yx.ModSdk.Hosting;
using Yx.Shared;

// Interpreted alongside the plugin so delegate types, game objects and SDK
// contexts all follow the same paths as in the actual mod loader.
public static class SdkDriver
{
    static double Now() => 0d;

    static void Require(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }

    public static string Start(ILRuntime.Runtime.Enviorment.AppDomain domain, string id, string version, string entry)
    {
        IlRuntimeAccess.Domain = domain;
        SdkRuntime.Initialize(Now);
        SdkRuntime.HookInstaller = HookInstaller.Apply;
        SdkRuntime.GameVersion = "1.8.4";
        var runtime = SdkRuntime.Host.Register(id, version, entry, new Dictionary<string, object>());
        SdkRuntime.Host.LoadAll(SdkRuntime.CreateInstance);
        Require(runtime.State == "running", "SDK load failed: " + runtime.LastError + "\n" + SdkRuntime.Log.Drain());
        var sites = new List<string>();
        foreach (var site in SdkRuntime.Hooks.Sites)
        {
            Require(site.Applied && site.ApplyError == null && site.HandlerCount > 0,
                "Failed site " + site.Key + ": " + site.ApplyError);
            for (int i = 0; i < site.HandlerCount; i++) sites.Add(site.Key);
        }
        Require(sites.Count > 0, "No hooks");
        return Rules.Run() + "\n" + string.Join("\n", sites.ToArray());
    }

    public static string TestPickerAndDisable(string id)
    {
        string checks = Rules.TestPicker();
        Require(SdkRuntime.Host.SoftDisable(id, "offline test complete"), "Failed SDK disable");
        foreach (var site in SdkRuntime.Hooks.Sites)
            Require(site.HandlerCount == 0, "Remaining handlers at " + site.Key);
        Require(SdkRuntime.Queue.TimerCount == 0 && SdkRuntime.Queue.FrameCount == 0, "Leftover SDK callbacks");
        return checks;
    }

    // The SDK's skip path must pass a valid return value back to each caller.
    public static object FalseTask() => Cysharp.Threading.Tasks.UniTask.FromResult(false);

    static int prefixes, postfixes, count;
    static object value;
    static string observed;

    static bool Pre(HookContext context)
    {
        prefixes++;
        Require((context.Args == null ? 0 : context.Args.Length) == count, "Prefix argument count");
        context.Skip(value);
        return false;
    }

    static void Post(HookContext context)
    {
        Require((context.Args == null ? 0 : context.Args.Length) == count, "Postfix argument count");
        postfixes++;
    }

    public static void Observe(string key, object result)
    {
        foreach (var site in SdkRuntime.Hooks.Sites)
        {
            if (site.Key != key) continue;
            Require(site.HandlerCount == 0, "Original handlers survived disable");
            SdkRuntime.Hooks.AddPrefix(site, "yx.loader", Pre);
            SdkRuntime.Hooks.AddPostfix(site, "yx.loader", Post);
            count = site.ParamCount;
            value = result;
            prefixes = postfixes = 0;
            observed = key;
            return;
        }
        throw new Exception("Missing site " + key);
    }

    public static int Verify()
    {
        // The pinned SDK invokes Post twice on a skipped game method.
        Require(prefixes == 1 && postfixes >= 1, "Dispatch mismatch " + observed + " pre=" +
            prefixes.ToString() + " post=" + postfixes.ToString() + " " + SdkRuntime.Log.Drain());
        SdkRuntime.Hooks.RemoveOwner("yx.loader");
        return postfixes;
    }
}
