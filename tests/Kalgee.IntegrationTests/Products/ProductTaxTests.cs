using System.Net;
using System.Net.Http.Json;

using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.Products;

/// <summary>The tax of products: the default is followed, own rates are kept, and "apply to selected" (TS-016 steps 3 to 5, BE-068).</summary>
[Trait("Batch", "WB-1.4.1")]
[Trait("Scenario", "BE-T-153")]
public sealed class ProductTaxTests : ProductTestBase
{
    private const string Apply = "/v1/company/tax-defaults/apply-to-products";

    public ProductTaxTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    public async Task ADefaultChange_MovesOnlyTheProductsOnTheDefault_AndApplyingPutsAnOwnRateProductBack()
    {
        var admin = await AsAsync(AshaId);
        var unit = await UnitAsync(admin);
        var category = await CategoryAsync(admin);
        var defaults = await SetDefaultsAsync(admin, 6);
        var onDefault = await CreateProductAsync(admin, Body(unit, category, "A-1", "On default"));
        var ownBody = Body(unit, category, "B-1", "Own rates");
        ownBody["taxOnDefault"] = false;
        ownBody["rates"] = new { cgstRate = 2.5m, sgstRate = 2.5m, igstRate = 5m };
        var own = await CreateProductAsync(admin, ownBody);
        var exemptBody = Body(unit, category, "C-1", "Exempt");
        exemptBody["taxType"] = "exempt";
        exemptBody["taxOnDefault"] = false;
        var exempt = await CreateProductAsync(admin, exemptBody);
        Assert.Equal((0m, 0m, 0m), RatesOf(exempt));

        var changed = await SetDefaultsAsync(admin, 9, VersionOf(defaults));

        Assert.Equal(1, changed.GetProperty("productsUpdated").GetInt32());
        Assert.Equal((9m, 9m, 18m), RatesOf(await GetProductAsync(admin, IdOf(onDefault))));
        Assert.Equal((2.5m, 2.5m, 5m), RatesOf(await GetProductAsync(admin, IdOf(own))));
        Assert.Equal((0m, 0m, 0m), RatesOf(await GetProductAsync(admin, IdOf(exempt))));
        Assert.Equal("1", await ScalarAsync("select products_affected::text from tax_rate_changes where scope = 'default' and new_igst = 18"));

        // The product on the default was saved by the set update; its version moved, so an edit with the old one is refused.
        var stale = Body(unit, category, "A-1", "On default");
        await ExpectProblemAsync(admin.PutAsJsonAsync($"{Products}/{IdOf(onDefault)}", WithVersion(stale, onDefault)), 409, "conflict-version");

        // Apply the default to the product with own rates, to the exempt one (skipped) and to the one already on it (nothing to do).
        var applied = await ExpectAsync(
            PostAsync(admin, Apply, new { productIds = new[] { IdOf(own), IdOf(exempt), IdOf(onDefault) } }), HttpStatusCode.OK);

        Assert.Equal(1, applied.GetProperty("productsUpdated").GetInt32());
        var back = await GetProductAsync(admin, IdOf(own));
        Assert.Equal((9m, 9m, 18m), RatesOf(back));
        Assert.True(back.GetProperty("taxOnDefault").GetBoolean());
        Assert.Equal((0m, 0m, 0m), RatesOf(await GetProductAsync(admin, IdOf(exempt))));
        Assert.Equal("1", await ScalarAsync($"select count(*)::text from tax_rate_changes where scope = 'product' and source = 'apply-default' and product_id = '{IdOf(own)}' and old_igst = 5 and new_igst = 18"));
        Assert.Equal("1", await ScalarAsync("select count(*)::text from tax_rate_changes where source = 'apply-default'"));
        // The creation of the product with own rates is one manual change, with no old rates.
        Assert.Equal("1", await ScalarAsync($"select count(*)::text from tax_rate_changes where scope = 'product' and source = 'manual' and product_id = '{IdOf(own)}' and old_igst is null"));

        // The history names the product.
        var changes = await ItemsAsync(admin, "/v1/tax/rate-changes?scope=product");
        Assert.Contains(changes, c => Str(c, "productName") == "Own rates" && Str(c, "source") == "apply-default");
    }

    [Fact]
    public async Task Apply_RefusesAnotherCompanysProduct_AMissingDefault_AndNonAdmins_AndChangesNothing()
    {
        var admin = await AsAsync(AshaId);
        var unit = await UnitAsync(admin);
        var category = await CategoryAsync(admin);
        await SetDefaultsAsync(admin, 6);
        var ownBody = Body(unit, category, "B-1");
        ownBody["taxOnDefault"] = false;
        ownBody["rates"] = new { cgstRate = 2.5m, sgstRate = 2.5m, igstRate = 5m };
        var own = await CreateProductAsync(admin, ownBody);

        var other = await AsAsync(ChitraId);
        var otherUnit = await UnitAsync(other);
        var otherCategory = await CategoryAsync(other);
        var otherBody = Body(otherUnit, otherCategory, "X-1");
        otherBody["taxOnDefault"] = false;
        otherBody["rates"] = new { cgstRate = 2.5m, sgstRate = 2.5m, igstRate = 5m };
        var foreign = await CreateProductAsync(other, otherBody);

        // One id of another company: not found, and the product of this company is untouched.
        await ExpectProblemAsync(PostAsync(admin, Apply, new { productIds = new[] { IdOf(own), IdOf(foreign) } }), 404, "not-found");
        Assert.Equal((2.5m, 2.5m, 5m), RatesOf(await GetProductAsync(admin, IdOf(own))));

        // The other company never saved a default.
        await ExpectProblemAsync(PostAsync(other, Apply, new { productIds = new[] { IdOf(foreign) } }), 422, "tax-defaults-not-set");
        Assert.Equal((2.5m, 2.5m, 5m), RatesOf(await GetProductAsync(other, IdOf(foreign))));

        await ExpectInvalidAsync(PostAsync(admin, Apply, new { productIds = Array.Empty<Guid>() }), "productIds");
        var staff = await StaffWithAsync("products:view", "products:edit", "tax:view");
        await ExpectProblemAsync(PostAsync(staff, Apply, new { productIds = new[] { IdOf(own) } }), 403, "forbidden");
        Assert.Equal("0", await ScalarAsync("select count(*)::text from tax_rate_changes where source = 'apply-default'"));
    }

    [Fact]
    public async Task ChangingTheOwnRatesOfAProduct_WritesOneRateChange_AndLeavingTheDefaultWritesOneToo()
    {
        var admin = await AsAsync(AshaId);
        var unit = await UnitAsync(admin);
        var category = await CategoryAsync(admin);
        await SetDefaultsAsync(admin, 6);
        var created = await CreateProductAsync(admin, Body(unit, category));

        var own = Body(unit, category);
        own["taxOnDefault"] = false;
        own["rates"] = new { cgstRate = 9m, sgstRate = 9m, igstRate = 18m };
        var updated = await ExpectAsync(admin.PutAsJsonAsync($"{Products}/{IdOf(created)}", WithVersion(own, created)), HttpStatusCode.OK);

        Assert.Equal((9m, 9m, 18m), RatesOf(updated));
        Assert.Equal("1", await ScalarAsync($"select count(*)::text from tax_rate_changes where product_id = '{IdOf(created)}' and old_igst = 12 and new_igst = 18 and source = 'manual'"));

        // Saving the same rates again changes nothing and writes nothing.
        await ExpectAsync(admin.PutAsJsonAsync($"{Products}/{IdOf(created)}", WithVersion(own, updated)), HttpStatusCode.OK);
        Assert.Equal("1", await ScalarAsync($"select count(*)::text from tax_rate_changes where product_id = '{IdOf(created)}'"));

        // Not taxable: rates are zero whatever was sent.
        var exempt = Body(unit, category);
        exempt["taxType"] = "nil-rated";
        exempt["taxOnDefault"] = true;
        var saved = await ExpectAsync(admin.PutAsJsonAsync($"{Products}/{IdOf(created)}", WithVersion(exempt, await GetProductAsync(admin, IdOf(created)))), HttpStatusCode.OK);
        Assert.Equal(((0m, 0m, 0m), false, "nil-rated"), (RatesOf(saved), saved.GetProperty("taxOnDefault").GetBoolean(), Str(saved, "taxType")));
    }
}
