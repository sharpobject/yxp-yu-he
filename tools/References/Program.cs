using Mono.Cecil;
using Mono.Cecil.Cil;

// Open the client declarations to the C# compiler only. The loader resolves
// these same member references in the existing interpreted game assembly.
var resolver = new DefaultAssemblyResolver();
foreach (var dir in args.Skip(3)) resolver.AddSearchDirectory(dir);
using var module = ModuleDefinition.ReadModule(args[1], new ReaderParameters { AssemblyResolver = resolver });
if (args[0] == "reference")
{
    if (Path.GetFullPath(args[1]) == Path.GetFullPath(args[2])) throw new InvalidDataException("Separate reference output required.");
    if (module.Assembly.Name.Name != "DarkSun.HotUpdate" ||
        module.GetType("CardSelectionPanel").Fields.Any(f => f.Name.StartsWith("__YuHe_")))
        throw new InvalidDataException("Supply the original game reference.");
    foreach (var t in module.Types.Where(t =>
        t.Name is "CardSelectionPanel" or "TempHidePanelBase" or "CardSelectionCell" or
        "CardItem" or "CardItemBase" or "CardGrid" or "CardPanel" or "HandCardLayout" or
        "SelectedXianMoStrategyItem" or "XianMoStrategyIconItem" or "ReadyLayer" or
        "ReadyLayerSeasonDispatcher" or "SeasonMec_XianMo" or "YuanGuRongLuPanel"))
    {
        foreach (var f in t.Fields) f.IsPublic = true;
        foreach (var m in t.Methods.Where(m => !m.IsConstructor && !m.Name.StartsWith('<'))) m.IsPublic = true;
    }
    module.Write(args[2]);
    return;
}
if (args[0] != "audit") throw new ArgumentException();
var hooks = new List<string>();
var failures = new HashSet<string>();
foreach (var t in module.GetTypeReferences())
    if (t.Namespace.StartsWith("System.Reflection") || t.FullName is "System.Type" or "System.Activator" or "System.RuntimeTypeHandle")
        failures.Add(t.FullName);
foreach (var type in module.GetTypes())
foreach (var m in type.Methods)
{
    if (m.IsPInvokeImpl || m.IsInternalCall) failures.Add(m.FullName);
    if (!m.HasBody) continue;
    foreach (var op in m.Body.Instructions)
    {
        if (op.OpCode == OpCodes.Ldtoken && op.Operand is TypeReference) failures.Add(m.FullName);
        if (op.Operand is not MemberReference member) continue;
        if (member.DeclaringType?.FullName == "System.Object" && member.Name == "GetType") failures.Add(m.FullName);
        if (member.DeclaringType?.Scope?.Name == "DarkSun.HotUpdate" && member.Resolve() == null)
            failures.Add(member.FullName);
        if (member is not MethodReference call || call.Name is not ("Prefix" or "Postfix" or "TryPrefix" or "TryPostfix")) continue;
        var p = op.Previous;
        while (p != null && p.OpCode != OpCodes.Ldstr) p = p.Previous;
        if (p?.Previous?.OpCode != OpCodes.Ldstr) throw new InvalidDataException("Use literal hook names in " + m.FullName);
        string owner = (string)p.Previous.Operand, name = (string)p.Operand;
        int count = p.Next.OpCode.Code switch {
            Code.Ldc_I4_0 => 0, Code.Ldc_I4_1 => 1, Code.Ldc_I4_2 => 2,
            Code.Ldc_I4_3 => 3, Code.Ldc_I4_4 => 4, _ => throw new InvalidDataException(name)
        };
        var game = resolver.Resolve(module.AssemblyReferences.Single(a => a.Name == "DarkSun.HotUpdate")).MainModule;
        var target = game.GetType(owner)?.Methods.SingleOrDefault(x => x.Name == name && x.Parameters.Count == count);
        if (target == null) Console.WriteLine("Expected hook missing, candidates " + string.Join(", ", game.GetType(owner)?.Methods.Where(x => x.Name.Contains(name)).Select(x => x.FullName) ?? Array.Empty<string>()));
        if (target == null || !target.HasBody || target.HasGenericParameters || target.DeclaringType.IsValueType)
            failures.Add(owner + "." + name);
        hooks.Add(call.Name + " " + owner + "." + name + "/" + count);
    }
}
if (failures.Count != 0) throw new InvalidDataException(string.Join("\n", failures));
File.WriteAllLines(args[2], hooks);
Console.WriteLine("Validated " + hooks.Count + " hook sites against the unmodified reference. No runtime reflection.");
