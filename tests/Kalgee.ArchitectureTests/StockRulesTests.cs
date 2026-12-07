using Kalgee.Domain.Stock;

using Mono.Cecil;
using Mono.Cecil.Cil;

namespace Kalgee.ArchitectureTests;

/// <summary>
/// BE-T-159 (SD-106): stock quantities are written only by <see cref="StockPosting"/>, so every change has its ledger row. The setters
/// of the quantities are not public, and no method of any layer outside <see cref="StockPosting"/> calls them.
/// </summary>
[Trait("Batch", "WB-1.4.2")]
[Trait("Scenario", "BE-T-159")]
public class StockRulesTests
{
    private static readonly string[] QuantitySetters = ["set_OnHandQty", "set_QtyOnHand", "set_QtyReceived"];

    private static readonly System.Reflection.Assembly[] Layers =
    [
        typeof(Kalgee.Domain.Common.Entity).Assembly,
        typeof(Kalgee.Application.Common.IClock).Assembly,
        typeof(Kalgee.Infrastructure.SystemClock).Assembly,
        typeof(Kalgee.Api.Endpoints.V1RouteGroup).Assembly,
    ];

    [Fact]
    public void QuantitySetters_AreNotPublic()
    {
        var setters = new[] { typeof(StockItem).GetProperty(nameof(StockItem.OnHandQty))!, typeof(StockHolding).GetProperty(nameof(StockHolding.QtyOnHand))!, typeof(InventoryLot).GetProperty(nameof(InventoryLot.QtyReceived))! }
            .Select(p => p.SetMethod!);

        Assert.All(setters, s => Assert.True(s.IsAssembly, $"{s.DeclaringType!.Name}.{s.Name} must be internal."));
    }

    [Fact]
    public void QuantitySetters_AreCalledOnlyByStockPosting()
    {
        var callers = Layers.SelectMany(a => CallersOfQuantitySetters(a.Location)).Distinct().ToList();

        Assert.Equal([typeof(StockPosting).FullName!], callers);
    }

    [Fact]
    public void TheFinder_SeesACallOutsideStockPosting()
    {
        // The rule is only as good as its finder: a synthetic type whose IL sets a quantity is found.
        using var module = ModuleDefinition.CreateModule("Synthetic", ModuleKind.Dll);
        var type = new TypeDefinition("Fake", "Writer", TypeAttributes.Public | TypeAttributes.Class, module.TypeSystem.Object);
        var method = new MethodDefinition("Write", MethodAttributes.Public | MethodAttributes.Static, module.TypeSystem.Void);
        var il = method.Body.GetILProcessor();
        il.Emit(OpCodes.Ldnull);
        il.Emit(OpCodes.Ldc_I4_0);
        il.Emit(OpCodes.Newobj, module.ImportReference(typeof(decimal).GetConstructor([typeof(int)])));
        il.Emit(OpCodes.Callvirt, module.ImportReference(typeof(StockItem).GetProperty(nameof(StockItem.OnHandQty))!.GetSetMethod(nonPublic: true)));
        il.Emit(OpCodes.Ret);
        type.Methods.Add(method);
        module.Types.Add(type);

        Assert.Equal(["Fake.Writer"], CallersOf(module));
    }

    private static IEnumerable<string> CallersOfQuantitySetters(string path)
    {
        using var module = ModuleDefinition.ReadModule(path);
        return CallersOf(module).ToList();
    }

    private static IEnumerable<string> CallersOf(ModuleDefinition module) =>
        from type in module.GetTypes()
        from method in type.Methods
        where method.HasBody
        from instruction in method.Body.Instructions
        where instruction.Operand is MethodReference called
            && QuantitySetters.Contains(called.Name)
            && called.DeclaringType.Namespace == typeof(StockItem).Namespace
        select OuterType(type).FullName;

    /// <summary>Lambdas and iterators live in nested compiler types; they count as their outer type.</summary>
    private static TypeDefinition OuterType(TypeDefinition type) => type.DeclaringType is null ? type : OuterType(type.DeclaringType);
}
