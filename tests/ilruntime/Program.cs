using System.Runtime.Loader;
using ILRuntime.Adaptors;
using ILRuntime.CLR.Method;
using ILRuntime.CLR.TypeSystem;
using ILRuntime.Mono.Cecil;
using Domain = ILRuntime.Runtime.Enviorment.AppDomain;

if (args[0] == "reference")
{
    if (Path.GetFullPath(args[1]) == Path.GetFullPath(args[2]))
        throw new InvalidDataException("Separate compiler reference required.");
    using var resolver = new DefaultAssemblyResolver();
    foreach (var path in args.Skip(3)) resolver.AddSearchDirectory(path);
    using var input = ModuleDefinition.ReadModule(args[1], new ReaderParameters { AssemblyResolver = resolver });
    foreach (var t in input.GetTypes())
    {
        if (t.Name is not ("YuHePayload" or "Choice" or "HandCopyPayload" or
            "CardItem" or "PlayerSelfInfoItem" or "CardPanel" or "CardSelectionPanel" or
            "ILRSubPanelBase" or "BattleCardClassification")) continue;
        if (t.IsNested) t.IsNestedPublic = true;
        else t.IsPublic = true;
        foreach (var field in t.Fields) field.IsPublic = true;
        foreach (var method in t.Methods) method.IsPublic = true;
    }
    input.Write(args[2]);
    return;
}

if (args[0] != "test") throw new ArgumentException();
var game = args[1];
var managed = args[2];
var sdk = args[3];
var plugin = args[4];
var driver = args[5];
var expected = File.ReadAllLines(args[6]).Select(s => s.Split(' ')[1]).Order().ToArray();
var context = AssemblyLoadContext.Default;
context.Resolving += (loader, name) =>
{
    var path = Path.Combine(managed, name.Name + ".dll");
    return File.Exists(path) ? loader.LoadFromAssemblyPath(path) : null;
};
foreach (var path in Directory.EnumerateFiles(managed, "*.dll"))
{
    string name = Path.GetFileName(path);
    if (name.StartsWith("ILRuntime.") || name.StartsWith("System.") || name.StartsWith("Mono.") ||
        name.StartsWith("Yx.") || name is "mscorlib.dll" or "netstandard.dll" or "DarkSun.HotUpdate.dll") continue;
    try { context.LoadFromAssemblyPath(path); }
    catch (FileLoadException) { } // Already provided by .NET.
}
var domain = new Domain();
var files = new List<Stream>();
try
{
    Register(domain);
    foreach (var path in new[] { game, Path.Combine(sdk, "Yx.ModSdk.Core.dll"),
                                Path.Combine(sdk, "Yx.ModSdk.dll"), plugin, driver })
    {
        var file = File.OpenRead(path);
        files.Add(file);
        domain.LoadAssembly(file);
    }
    var report = (string)domain.Invoke("SdkDriver", "Start", null, domain, args[7], args[8], args[9]);
    var lines = report.Split('\n');
    var actual = lines.Skip(1).Order().ToArray();
    if (!expected.SequenceEqual(actual))
        throw new InvalidDataException("SDK registrations differ from build.py hook audit.\n" +
            "Expected " + string.Join(", ", expected) + "\nActual " + string.Join(", ", actual));
    Console.WriteLine($"PASS {lines[0]}");
    // The picker callbacks refer to Unity's scene and GameClientUtil.
    // Binding those methods would otherwise initialize a real game client.
    SuppressStaticConstructor(domain, true);
    var picker = domain.Invoke("SdkDriver", "TestPickerAndDisable", null, args[7]);
    Console.WriteLine($"PASS {picker}");
    Console.WriteLine($"PASS SDK load and disable, {actual.Length} registrations");
    using var module = ModuleDefinition.ReadModule(plugin);
    int count = 0;
    foreach (var type in module.GetTypes().Where(t => t.Name != "<Module>" && !t.HasGenericParameters))
    {
        var bound = domain.GetType(type.FullName) ?? domain.GetType(type.FullName.Replace("/", "+"));
        if (bound == null) throw new Exception("Missing class " + type.FullName);
        foreach (var method in bound.GetMethods().OfType<ILMethod>())
        {
            try { method.Prewarm(false); }
            catch (Exception ex) { throw new Exception("Prewarm " + method.Definition.FullName, ex); }
            count++;
        }
    }
    Console.WriteLine($"PASS {count} plugin methods bound");

    var sites = actual.Distinct().ToArray();
    int twice = 0;
    foreach (var key in sites)
    {
        var dot = key.LastIndexOf('.');
        var slash = key.LastIndexOf('/');
        var owner = (ILType)domain.GetType(key[..dot]);
        var method = (ILMethod)owner.GetMethod(key[(dot + 1)..slash], int.Parse(key[(slash + 1)..]), true);
        method.Prewarm(false);
        var instance = method.HasThis ? owner.Instantiate(false) : null;
        var parameters = method.Parameters?.Select(DefaultValue).ToArray() ?? Array.Empty<object>();
        domain.Invoke("SdkDriver", "Observe", null, key, DefaultValue(method.ReturnType));
        domain.Invoke(method, instance, parameters);
        if ((int)domain.Invoke("SdkDriver", "Verify", null) == 2) twice++;
    }
    Console.WriteLine($"PASS SDK skip dispatch at {sites.Length} game methods ({twice} invoked Post twice)");
}
finally
{
    domain.Dispose();
    foreach (var file in files) file.Dispose();
}

object DefaultValue(IType type)
{
    if (type.FullName == "System.Void" || !type.IsValueType) return null;
    if (type is ILType custom) return custom.IsEnum ? 0 : custom.Instantiate(false);
    if (type.FullName == "System.Boolean") return false;
    if (type.FullName == "System.Int32") return 0;
    if (type.FullName == "System.Single") return 0f;
    if (type.FullName.StartsWith("Cysharp.Threading.Tasks.UniTask`1[[System.Boolean,"))
        return domain.Invoke("SdkDriver", "FalseTask", null);
    throw new Exception("Need default for " + type.FullName);
}

// Keep the game adapter types in a separate method so the CLR can resolve
// Assembly-CSharp.dll after the private managed directory has been registered.
static void Register(Domain domain)
{
    domain.RegisterCrossBindingAdaptor(new IAsyncStateMachineClassInheritanceAdaptor());
    domain.RegisterCrossBindingAdaptor(new IMessageAdapter());
    domain.RegisterCrossBindingAdaptor(new ILRFancyDataBaseAdapter());
    domain.RegisterCrossBindingAdaptor(new IDetailedStoreListenerAdapter());
}

[System.Runtime.CompilerServices.UnsafeAccessor(System.Runtime.CompilerServices.UnsafeAccessorKind.Method,
    Name = "set_SuppressStaticConstructor")]
static extern void SuppressStaticConstructor(Domain domain, bool value);
