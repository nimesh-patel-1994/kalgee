using static Kalgee.Domain.Access.PermissionAction;

namespace Kalgee.Domain.Access;

/// <summary>Reference row of the <c>modules</c> table (TS-003 step 1).</summary>
public sealed class AppModule
{
    public required string Code { get; init; }

    public required string Name { get; init; }

    public required int SortOrder { get; init; }

    /// <summary>Action names the module supports, for example <c>view</c>.</summary>
#pragma warning disable CA1819 // mapped to text[]
    public required string[] AllowedActions { get; init; }
#pragma warning restore CA1819
}

/// <summary>The PH-1 modules that can be granted; the migration seeds them. Later phases add rows by data migration.</summary>
public static class ModuleCatalogue
{
    public const string Staff = "staff";
    public const string Roles = "roles";
    public const string Audit = "audit";
    public const string Units = "units";
    public const string Categories = "categories";
    public const string Brands = "brands";
    public const string Suppliers = "suppliers";
    public const string Tax = "tax";
    public const string Products = "products";
    public const string Stock = "stock";
    public const string RawMaterials = "raw_materials";
    public const string PackingItems = "packing_items";
    public const string Labels = "labels";
    public const string Alerts = "alerts";
    public const string PurchaseOrders = "purchase_orders";
    public const string GoodsReceipts = "goods_receipts";
    public const string PurchaseBills = "purchase_bills";
    public const string PurchaseReturns = "purchase_returns";
    public const string SupplierPayments = "supplier_payments";
    public const string Customers = "customers";
    public const string SalesInvoices = "sales_invoices";
    public const string CustomerReceipts = "customer_receipts";
    public const string SalesReturns = "sales_returns";
    public const string DeliveryChallans = "delivery_challans";

    /// <summary>
    /// Enabled whatever the plan says (TS-009 step 2); <c>dashboard</c> and <c>settings</c> are too, but have no permissions.
    /// </summary>
    // shortcut(BE-024): no eCommerce module exists yet; when the first is added (PH-4), enable it only for a subscription with eCommerce on.
    public static IReadOnlyList<string> AlwaysOn { get; } = [Staff, Roles, Audit];

    public static IReadOnlyList<AppModule> All { get; } =
    [
        Module(1, Staff, "Staff", View, Create, Edit),
        Module(2, Roles, "Roles", View, Create, Edit, Delete),
        Module(3, Audit, "Audit trail", View, Export),
        Module(4, "categories", "Categories", View, Create, Edit, Delete, Export),
        Module(5, "brands", "Brands", View, Create, Edit, Delete, Export),
        Module(6, "units", "Units", View, Create, Edit, Delete, Export),
        Module(7, "suppliers", "Suppliers", View, Create, Edit, Delete, Export),
        Module(8, "tax", "Tax", View, Create, Edit, Delete),
        Module(9, "products", "Products", View, Create, Edit, Delete, Export),
        Module(10, Stock, "Stock", View, Create, Edit, Export),
        Module(11, RawMaterials, "Raw materials", View, Create, Edit, Delete, Export),
        Module(12, PackingItems, "Packing items", View, Create, Edit, Delete, Export),
        Module(13, Labels, "Labels", View, Create, Edit, Delete, Export),
        Module(14, Alerts, "Alerts", View, Edit),
        Module(15, PurchaseOrders, "Purchase orders", View, Create, Edit),
        Module(16, GoodsReceipts, "Goods receipts", View, Create),
        Module(17, PurchaseBills, "Purchase bills", View, Create),
        Module(18, PurchaseReturns, "Purchase returns", View, Create),
        Module(19, SupplierPayments, "Supplier payments", View, Create),
        Module(20, Customers, "Customers", View, Create, Edit),
        Module(21, SalesInvoices, "Sales invoices", View, Create, Edit),
        Module(22, CustomerReceipts, "Customer receipts", View, Create),
        Module(23, SalesReturns, "Sales returns", View, Create),
        Module(24, DeliveryChallans, "Delivery challans", View, Create, Edit),
    ];

    /// <summary>Every action of every module.</summary>
    public static PermissionSet Everything { get; } = new(All.SelectMany(m => m.AllowedActions.Select(a => new Grant(m.Code, Enum.Parse<PermissionAction>(a, ignoreCase: true)))));

    private static AppModule Module(int sortOrder, string code, string name, params PermissionAction[] actions) =>
        new() { Code = code, Name = name, SortOrder = sortOrder, AllowedActions = [.. actions.Select(Grant.ActionName)] };
}
