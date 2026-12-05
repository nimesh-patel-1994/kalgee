using System.Text.Json.Serialization;

using FluentValidation;

using Kalgee.Domain.Masters;

namespace Kalgee.Application.Masters;

public static class UnitProblemCodes
{
    public const string UnitCodeTaken = "unit-code-taken";
    public const string UnitInUse = "unit-in-use";
    public const string ConversionExists = "conversion-exists";
    public const string InvalidConversion = "invalid-conversion";
    public const string NoConversion = "no-conversion";
}

public record UnitWriteRequest
{
    public required string Code { get; init; }

    public required string Name { get; init; }

    public required int Decimals { get; init; }
}

public sealed record UnitUpdateRequest : UnitWriteRequest
{
    public required long Version { get; init; }
}

/// <summary>The conversion of a unit to its base unit, as listed with the unit.</summary>
public sealed record UnitBaseConversionDto(Guid Id, Guid ToUnitId, string ToUnitCode, decimal Factor);

/// <summary>Contract schema <c>Unit</c>.</summary>
public sealed record UnitDto(Guid Id, string Code, string Name, int Decimals, long Version)
{
    public UnitBaseConversionDto? Conversion { get; init; }
}

public sealed record UnitConversionWriteRequest
{
    public required Guid FromUnitId { get; init; }

    public required Guid ToUnitId { get; init; }

    public required decimal Factor { get; init; }
}

/// <summary>Contract schema <c>UnitConversion</c>.</summary>
public sealed record UnitConversionDto(Guid Id, Guid FromUnitId, string FromUnitCode, Guid ToUnitId, string ToUnitCode, decimal Factor);

public enum UnitConversionPath
{
    [JsonStringEnumMemberName("same")]
    Same,

    [JsonStringEnumMemberName("direct")]
    Direct,

    [JsonStringEnumMemberName("inverse")]
    Inverse,

    [JsonStringEnumMemberName("via-base")]
    ViaBase,
}

/// <summary>Contract schema <c>UnitConversionResult</c>.</summary>
public sealed record UnitConversionResultDto(
    decimal Quantity, string FromUnitCode, string ToUnitCode, decimal Result, bool Rounded, UnitConversionPath Path);

public sealed class UnitWriteRequestValidator : AbstractValidator<UnitWriteRequest>
{
    public UnitWriteRequestValidator()
    {
        RuleFor(r => r.Code).NotEmpty().Matches(@"^[A-Za-z0-9._-]{1,10}\z").WithMessage("Enter a code of up to 10 letters, digits, dots, dashes or underscores.");
        RuleFor(r => r.Name).NotEmpty().MaximumLength(Unit.MaxNameLength);
        RuleFor(r => r.Decimals).InclusiveBetween(0, Unit.MaxDecimals);
    }
}

public sealed class UnitUpdateRequestValidator : AbstractValidator<UnitUpdateRequest>
{
    public UnitUpdateRequestValidator()
    {
        Include(new UnitWriteRequestValidator());
        RuleFor(r => r.Version).GreaterThanOrEqualTo(0);
    }
}

public sealed class UnitConversionWriteRequestValidator : AbstractValidator<UnitConversionWriteRequest>
{
    public UnitConversionWriteRequestValidator()
    {
        RuleFor(r => r.FromUnitId).NotEmpty();
        RuleFor(r => r.ToUnitId).NotEmpty();
        RuleFor(r => r.Factor).GreaterThan(0).LessThanOrEqualTo(UnitConversion.MaxFactor)
            .Must(f => decimal.Round(f, UnitConversion.FactorDecimals) == f)
            .WithMessage("The factor has at most 6 decimals.");
    }
}
