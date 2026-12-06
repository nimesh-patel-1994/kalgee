using System.Globalization;
using System.Text;

namespace Kalgee.Migrations.Seed;

/// <summary>
/// The seed of the tax master (TS-014 steps 1 and 2): India GST, its rates (OQ-31, still to be confirmed by the CA) and the HSN
/// headings of <c>hsn-in.csv</c>. Every insert adds only what is missing by code, so it may run again. The SQL has no braces, which
/// some ways of running raw SQL would read as parameters. Change it only together with a new migration.
/// </summary>
public static class TaxSeed
{
    private const string System = "IN-GST";

    private static readonly string[] Rates = ["0", "0.25", "3", "5", "12", "18", "28", "40"];

    public static string Insert { get; } = BuildInsert();

    /// <summary>Takes the seed away again; a system that company defaults still name stays.</summary>
    public static string Remove { get; } = $"""
        delete from hsn_codes where tax_system_id in (select id from tax_systems where code = '{System}');
        delete from tax_rates where tax_system_id in (select id from tax_systems where code = '{System}');
        delete from tax_systems s where s.code = '{System}'
            and not exists (select 1 from company_tax_defaults d where d.tax_system_id = s.id);
        """;

    /// <summary>The headings as code and description, from the embedded file.</summary>
    public static IReadOnlyList<(string Code, string Description)> HsnCodes()
    {
        using var stream = typeof(TaxSeed).Assembly.GetManifestResourceStream("hsn-in.csv")
            ?? throw new InvalidOperationException("The HSN seed file is not embedded.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var rows = new List<(string, string)>();
        // The first line is the header. A description with a comma is quoted.
        _ = reader.ReadLine();
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0)
            {
                continue;
            }

            var comma = line.IndexOf(',', StringComparison.Ordinal);
            rows.Add((line[..comma], line[(comma + 1)..].Trim('"')));
        }

        return rows;
    }

    private static string BuildInsert()
    {
        var sql = new StringBuilder();
        sql.AppendLine(CultureInfo.InvariantCulture, $"""
            insert into tax_systems (id, code, name, country_code, currency)
            values (gen_random_uuid(), '{System}', 'India GST', 'IN', 'INR')
            on conflict do nothing;
            """);

        var rates = Rates.Select((rate, i) =>
        {
            var half = (decimal.Parse(rate, CultureInfo.InvariantCulture) / 2).ToString(CultureInfo.InvariantCulture);
            return $"('GST{rate}', 'GST {rate}%', {rate}, {half}, {i + 1})";
        });
        sql.AppendLine(CultureInfo.InvariantCulture, $"""
            insert into tax_rates (id, tax_system_id, code, name, rate, components, sort_order)
            select gen_random_uuid(), s.id, r.code, r.name, r.rate,
                jsonb_build_array(
                    jsonb_build_object('code', 'CGST', 'ratePercent', r.half, 'appliesTo', 'intra-state'),
                    jsonb_build_object('code', 'SGST', 'ratePercent', r.half, 'appliesTo', 'intra-state'),
                    jsonb_build_object('code', 'IGST', 'ratePercent', r.rate, 'appliesTo', 'inter-state')),
                r.sort_order
            from tax_systems s
            cross join (values {string.Join(", ", rates)}) as r (code, name, rate, half, sort_order)
            where s.code = '{System}'
            on conflict do nothing;
            """);

        var codes = HsnCodes().Select(h => $"('{h.Code}', '{h.Description.Replace("'", "''", StringComparison.Ordinal)}')");
        sql.AppendLine(CultureInfo.InvariantCulture, $"""
            insert into hsn_codes (id, tax_system_id, code, description)
            select gen_random_uuid(), s.id, h.code, h.description
            from tax_systems s
            cross join (values
            {string.Join(",\n", codes)}
            ) as h (code, description)
            where s.code = '{System}'
            on conflict do nothing;
            """);
        return sql.ToString();
    }
}
