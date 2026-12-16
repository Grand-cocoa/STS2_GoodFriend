// 静态读取模组和游戏程序集，校验 Harmony 目标、参数绑定和关键调用的指令位置。
using Mono.Cecil;
using Mono.Cecil.Cil;

if (args.Length != 2)
{
    Console.Error.WriteLine("Expected paths to GoodFriend.dll and sts2.dll.");
    return 2;
}
using var resolver = new DefaultAssemblyResolver();
resolver.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(args[1]))!);
resolver.AddSearchDirectory(Path.GetDirectoryName(typeof(object).Assembly.Location)!);
var reader = new ReaderParameters { AssemblyResolver = resolver };
using var game = ModuleDefinition.ReadModule(args[1], reader);
using var mod = ModuleDefinition.ReadModule(args[0], reader);
var errors = new List<string>();
// 同名属性的返回类型也可能改变（例如 0.115 的事件列表）。只校验补丁签名会漏掉运行时的方法缺失。
foreach (var reference in mod.GetMemberReferences().Where(r => r.DeclaringType.Scope.Name == game.Assembly.Name.Name))
{
    if (reference.Resolve() == null) errors.Add($"游戏程序集缺少模组引用的成员：{reference.FullName}");
}
// 普通选队友沿用原版，只保留借款牌的额外目标限制，避免通用补丁再次覆盖判定结果。
const string BorrowTargetPatch = "GoodFriend.BorrowTarget";
var targetValidationPatches = new List<string>();
int count = 0;

foreach (var patch in mod.Types)
{
    var annotations = patch.CustomAttributes.Where(a => a.AttributeType.FullName == "HarmonyLib.HarmonyPatch").ToArray();
    if (annotations.Length == 0) continue;
    var arguments = annotations.SelectMany(a => a.ConstructorArguments).ToArray();
    var owner = arguments.FirstOrDefault(a => a.Type.FullName == "System.Type").Value as TypeReference;
    var targetName = arguments.FirstOrDefault(a => a.Type.FullName == "System.String").Value as string;
    var signature = arguments.FirstOrDefault(a => a.Type.FullName == "System.Type[]").Value as CustomAttributeArgument[];
    if (owner == null || targetName == null)
    {
        // 图标路径只修补两个独立入口，IconPath 已由原版委托给 PackedIconPath。
        if (patch.Name != "FriendPowerIcons")
        {
            errors.Add($"Missing or unverified target in {patch.Name}");
            continue;
        }
        var getterNames = patch.Methods.Single(m => m.Name == "TargetMethods").Body.Instructions
            .Where(i => i.OpCode == OpCodes.Ldstr).Select(i => "get_" + i.Operand).ToArray();
        string[] expectedGetters = ["get_PackedIconPath", "get_ResolvedBigIconPath"];
        if (!getterNames.OrderBy(name => name, StringComparer.Ordinal).SequenceEqual(expectedGetters))
            errors.Add("功效图标应只修补 PackedIconPath 和 ResolvedBigIconPath 两个入口。");
        var power = game.GetType("MegaCrit.Sts2.Core.Models.PowerModel");
        foreach (var name in getterNames) Check(patch, power.Methods.SingleOrDefault(m => m.Name == name));
        continue;
    }

    var kind = arguments.SingleOrDefault(a => a.Type.FullName == "HarmonyLib.MethodType");
    var kindName = kind.Type?.Resolve().Fields.Single(f => f.HasConstant && Equals(f.Constant, kind.Value)).Name;
    if (kindName == "Getter") targetName = "get_" + targetName;
    var candidates = game.GetType(owner.FullName).Methods.Where(m => m.Name == targetName);
    if (signature != null)
    {
        var types = signature.Select(a => ((TypeReference)a.Value).FullName);
        candidates = candidates.Where(m => m.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(types));
    }
    var target = candidates.SingleOrDefault();
    if (kindName == "Async" && target != null)
    {
        var attribute = target.CustomAttributes.Single(a => a.AttributeType.Name == "AsyncStateMachineAttribute");
        var state = ((TypeReference)attribute.ConstructorArguments[0].Value).Resolve();
        // 两参数的 Kill 重载只负责转发，负责胜负结算的重载会保留战局状态。
        if (patch.Name == "InsuranceWipeCheck"
            && !state.Fields.Any(f => f.FieldType.FullName == "MegaCrit.Sts2.Core.Runs.IRunState"))
            errors.Add($"{target.FullName} does not own the run's death resolution");
        target = state.Methods.SingleOrDefault(m => m.Name == "MoveNext");
    }
    Check(patch, target);
}

void Check(TypeDefinition patch, MethodDefinition? target)
{
    if (target == null)
    {
        errors.Add($"Undefined Harmony target for {patch.Name}");
        return;
    }
    count++;
    if (target.DeclaringType.FullName == "MegaCrit.Sts2.Core.Models.CardModel" && target.Name == "IsValidTarget")
    {
        targetValidationPatches.Add(patch.FullName);
        if (patch.FullName == BorrowTargetPatch)
        {
            // 只核对类型判断的范围，不约束编译器生成的分支、局部变量或指令顺序。
            var typeChecks = patch.Methods.Single(m => m.Name == "Postfix").Body.Instructions
                .Where(i => i.OpCode == OpCodes.Isinst).Select(i => ((TypeReference)i.Operand).FullName).ToArray();
            if (!typeChecks.Contains("GoodFriend.GfBorrow")
                || typeChecks.Any(type => type is "GoodFriend.FriendCard" or "GoodFriend.TeammateCard"))
                errors.Add("借款目标补丁应只判断 GfBorrow，不能恢复 FriendCard 或 TeammateCard 的通用选人限制。");
        }
    }
    if (patch.Name == "KeyboardBeforeHandCleanup")
    {
        // 球槽被动应先于读取手牌和虚无消耗。升级游戏时检查这个玩家回合末的实际插入点。
        var instructions = target.Body.Instructions;
        int[] Calls(string type, string name) => instructions
            .Where(i => i.Operand is MethodReference m && m.DeclaringType.Name == type && m.Name == name)
            .Select(i => i.Offset).ToArray();
        var orbs = Calls("OrbQueue", "BeforeTurnEnd");
        var piles = Calls("PileTypeExtensions", "GetPile");
        var exhaust = Calls("CardCmd", "Exhaust");
        if (orbs.Length != 1 || piles.Length == 0 || exhaust.Length == 0 || orbs[0] >= piles[0] || piles[0] >= exhaust[0])
            errors.Add($"{target.FullName} 的球槽、手牌及虚无消耗顺序与代行结算不符。");
    }
    if (patch.Name == "FriendEventPool")
    {
        int sharedPools = target.Body.Instructions.Count(i => i.Operand is MethodReference method
            && method.DeclaringType.Name == "ModelDb" && method.Name == "get_AllSharedEvents");
        if (sharedPools != 1 || target.Parameters[2].Name != "isMultiplayer")
            errors.Add("生成房间时的共享事件池或联机参数发生变化。");
    }
    if (patch.Name == "ReceiptRemoval")
    {
        // 删牌确认沿用原版的可取消标记，发券和核销只重绘货架。两处非公开成员均由反射读取。
        if (!target.DeclaringType.Fields.Any(f => f.Name == "_isCancelable" && !f.IsStatic
            && f.FieldType.MetadataType == MetadataType.Boolean))
            errors.Add("找不到原版删牌服务的可取消标记。");
        var slot = game.GetType("MegaCrit.Sts2.Core.Nodes.Screens.Shops.NMerchantSlot");
        if (!slot.Methods.Any(m => m.Name == "UpdateVisual" && m.IsVirtual && !m.HasParameters
            && m.ReturnType.MetadataType == MetadataType.Void))
            errors.Add("找不到原版商店货架的价格刷新方法。");
    }
    if (patch.Name is "KeyboardInspectPreview" or "KeyboardGridPreview")
    {
        // 每个预览入口只关联当前复制品的一次显示克隆。
        int clones = target.Body.Instructions.Count(i => i.Operand is MethodReference method
            && method.DeclaringType.FullName == "MegaCrit.Sts2.Core.Models.AbstractModel"
            && method.Name == "MutableClone" && method.Parameters.Count == 0);
        if (clones != 1) errors.Add($"{target.FullName} 应有一处预览克隆调用，实际有 {clones} 处。");
    }
    if (patch.Name == "KeepPotUntilTurnEnd")
    {
        // 保险补丁拦截外层入口，留锅补丁只替换异步状态机中的批量清牌调用。
        var replacement = patch.Methods.Single(m => m.Name == "RemoveWithoutPot");
        var clearingCalls = target.Body.Instructions.Count(i => i.OpCode == OpCodes.Call
            && i.Operand is MethodReference method
            && method.DeclaringType.FullName == "MegaCrit.Sts2.Core.Commands.CardPileCmd"
            && method.Name == "RemoveFromCombat"
            && method.ReturnType.FullName == replacement.ReturnType.FullName
            && method.Parameters.Select(p => p.ParameterType.FullName)
                .SequenceEqual(replacement.Parameters.Select(p => p.ParameterType.FullName)));
        if (clearingCalls != 1) errors.Add($"{target.FullName} 应有一处签名匹配的批量清牌调用，实际有 {clearingCalls} 处。");
    }
    var sharedState = patch.Methods.FirstOrDefault(m => m.Name == "Prefix")?.Parameters
        .FirstOrDefault(p => p.Name == "__state")?.ParameterType as ByReferenceType;
    foreach (var hook in patch.Methods.Where(m => m.Name is "Prefix" or "Postfix"))
    foreach (var argument in hook.Parameters)
    {
        var expectedType = argument.Name switch
        {
            "__instance" => target.IsStatic ? null : target.DeclaringType,
            "__result" => target.ReturnType,
            "__state" => sharedState?.ElementType,
            _ => target.Parameters.SingleOrDefault(p => p.Name == argument.Name)?.ParameterType,
        };
        var declaredType = argument.ParameterType is ByReferenceType reference ? reference.ElementType : argument.ParameterType;
        if (expectedType?.FullName != declaredType.FullName)
            errors.Add($"{patch.Name}.{hook.Name} cannot bind {argument.Name} on {target.FullName}");
    }
}

// 弱点锁定依赖原版在受伤回调后重新计算格挡。检查实际扣血前的顺序，避免只检查攻击牌入口。
var weakSpot = mod.GetType("GoodFriend.GfWeakSpotPower");
if (!weakSpot.Methods.Any(m => m.Name == "BeforeDamageReceived" && m.IsVirtual && !m.IsNewSlot))
    errors.Add("弱点锁定应使用原版受伤前回调。");
var creatureCmd = game.GetType("MegaCrit.Sts2.Core.Commands.CreatureCmd");
var damageCalls = creatureCmd.NestedTypes.Where(t => t.Name.StartsWith("<Damage>", StringComparison.Ordinal))
    .SelectMany(t => t.Methods.Where(m => m.Name == "MoveNext"))
    .Select(m => m.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().ToList());
if (!damageCalls.Any(calls =>
{
    int before = calls.FindIndex(m => m.DeclaringType.Name == "Hook" && m.Name == "BeforeDamageReceived");
    int resolve = calls.FindLastIndex(m => m.DeclaringType.Name == "CreatureCmd" && m.Name == "GetDamageResults");
    int apply = calls.FindIndex(m => m.DeclaringType.Name == "CreatureCmd" && m.Name == "ApplyDamageResults");
    return before >= 0 && before < resolve && resolve < apply;
}))
    errors.Add("原版伤害流程应在受伤前回调之后重新计算格挡，再应用伤害。");

if (targetValidationPatches.Count != 1 || targetValidationPatches[0] != BorrowTargetPatch)
    errors.Add($"CardModel.IsValidTarget 应仅由 {BorrowTargetPatch} 修补，实际发现 {targetValidationPatches.Count} 个：{string.Join("、", targetValidationPatches)}。");
foreach (var error in errors) Console.Error.WriteLine(error);
if (count == 0 || errors.Count != 0) return 1;
Console.WriteLine($"Verified {count} Harmony targets and their injected parameters against {game.Name} metadata.");
return 0;
