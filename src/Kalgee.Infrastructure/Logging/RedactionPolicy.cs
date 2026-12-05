using System.Collections;
using System.Reflection;
using System.Text.RegularExpressions;

using Serilog.Core;
using Serilog.Events;

namespace Kalgee.Infrastructure.Logging;

/// <summary>
/// Serilog destructuring policy: when an object is logged with <c>{@Obj}</c>, properties named like password, token,
/// secret, key, otp, authorization, cookie or account number are replaced by <c>***</c> (SD-110, SEC-006).
/// </summary>
public sealed partial class RedactionPolicy : IDestructuringPolicy
{
    public const string Mask = "***";

    public bool TryDestructure(object value, ILogEventPropertyValueFactory propertyValueFactory, out LogEventPropertyValue result)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(propertyValueFactory);

        var type = value.GetType();
        if (!type.IsClass || value is string or IEnumerable || type.Namespace?.StartsWith("System", StringComparison.Ordinal) == true)
        {
            result = null!;
            return false;
        }

        var properties = new List<LogEventProperty>();
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.GetIndexParameters().Length == 0 && p.CanRead))
        {
            LogEventPropertyValue propertyValue = SensitiveName().IsMatch(property.Name)
                ? new ScalarValue(Mask)
                : propertyValueFactory.CreatePropertyValue(property.GetValue(value), destructureObjects: true);
            properties.Add(new LogEventProperty(property.Name, propertyValue));
        }

        result = new StructureValue(properties, type.Name);
        return true;
    }

    [GeneratedRegex("password|token|secret|key|otp|authorization|cookie|accountnumber", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SensitiveName();
}
