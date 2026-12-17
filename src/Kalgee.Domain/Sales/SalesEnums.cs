using System.Text.Json.Serialization;

namespace Kalgee.Domain.Sales;

/// <summary>What kind of bill it is (OQ-80).</summary>
public enum BillType
{
    [JsonStringEnumMemberName("cash")]
    Cash,

    [JsonStringEnumMemberName("credit")]
    Credit,

    [JsonStringEnumMemberName("wholesale")]
    Wholesale,

    [JsonStringEnumMemberName("retail")]
    Retail,

    [JsonStringEnumMemberName("exhibition-sale")]
    ExhibitionSale,

    [JsonStringEnumMemberName("online-order")]
    OnlineOrder,
}

/// <summary>Sale to a registered business or to a consumer (REQ-042).</summary>
public enum InvoiceType
{
    [JsonStringEnumMemberName("b2b")]
    B2b,

    [JsonStringEnumMemberName("b2c")]
    B2c,
}

public enum SalesInvoiceStatus
{
    [JsonStringEnumMemberName("issued")]
    Issued,

    [JsonStringEnumMemberName("cancelled")]
    Cancelled,
}

/// <summary>Where the invoice was made: the web, or the offline sync of a phone (WB-2.2.3).</summary>
public enum SalesSource
{
    [JsonStringEnumMemberName("web")]
    Web,

    [JsonStringEnumMemberName("sync")]
    Sync,
}

/// <summary>Which rule gave the place of supply (OQ-74).</summary>
public enum PlaceOfSupplySource
{
    [JsonStringEnumMemberName("chosen")]
    Chosen,

    [JsonStringEnumMemberName("ship-to")]
    ShipTo,

    [JsonStringEnumMemberName("gstin")]
    Gstin,

    [JsonStringEnumMemberName("billing")]
    Billing,

    [JsonStringEnumMemberName("company")]
    Company,
}

public enum CustomerType
{
    [JsonStringEnumMemberName("retail")]
    Retail,

    [JsonStringEnumMemberName("wholesale")]
    Wholesale,
}
