using Kalgee.Domain.CompanySetup;

namespace Kalgee.Application.CompanySetup;

/// <summary>The format check of the keys of one feature. It runs locally: no provider is called (SEC-BE-017).</summary>
public interface IFeatureKeyValidator
{
    FeatureCode Feature { get; }

    /// <summary>What is wrong with the value, without repeating it, or null when it can be saved.</summary>
    string? Check(FeatureSecretName name, string value);
}

/// <summary>8 to 500 characters without spaces.</summary>
public class FeatureKeyValidator : IFeatureKeyValidator
{
    public FeatureKeyValidator(FeatureCode feature)
    {
        Feature = feature;
    }

    public FeatureCode Feature { get; }

    public virtual string? Check(FeatureSecretName name, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.Length is < 8 or > 500 || value.Any(char.IsWhiteSpace) ? "Enter 8 to 500 characters without spaces." : null;
    }
}

/// <summary>The store's Razorpay keys: the key id also says whether it is a test or a live key.</summary>
public sealed class StoreRazorpayKeyValidator : FeatureKeyValidator
{
    public StoreRazorpayKeyValidator()
        : base(FeatureCode.StoreRazorpay)
    {
    }

    public override string? Check(FeatureSecretName name, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return name == FeatureSecretName.KeyId
            && !value.StartsWith("rzp_test_", StringComparison.Ordinal)
            && !value.StartsWith("rzp_live_", StringComparison.Ordinal)
                ? "The key id starts with rzp_test_ or rzp_live_."
                : base.Check(name, value);
    }
}
