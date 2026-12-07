using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Idempotency;
using Kalgee.Application.Stock;
using Kalgee.Domain.Stock;
using Kalgee.Infrastructure.Idempotency;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Npgsql;

namespace Kalgee.IntegrationTests.Stock;

/// <summary>The stock engine (TS-017 MS-1.4 steps 2, 3 and 8, SD-106): the schema's last line of defence, locks, no negative stock, the ledger.</summary>
[Trait("Batch", "WB-1.4.2")]
public sealed class StockEngineTests : StockTestBase
{
    public StockEngineTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-106")]
    public async Task TheSchema_RefusesNegativeStock_AndAChangedLedgerRow()
    {
        var (admin, _, itemId) = await ProductAsync();
        await OpenAsync(admin, itemId, Batch(3));

        var negative = await Assert.ThrowsAsync<PostgresException>(() => Factory.ExecuteAsOwnerAsync($"update stock_batches set qty_on_hand = -1 where stock_item_id = '{itemId}'"));
        Assert.Equal(PostgresErrorCodes.CheckViolation, negative.SqlState);
        var item = await Assert.ThrowsAsync<PostgresException>(() => Factory.ExecuteAsOwnerAsync($"update stock_items set on_hand_qty = -1 where id = '{itemId}'"));
        Assert.Equal(PostgresErrorCodes.CheckViolation, item.SqlState);

        var changed = await Assert.ThrowsAsync<PostgresException>(() => Factory.ExecuteAsOwnerAsync($"update stock_movements set reason = 'changed' where stock_item_id = '{itemId}'"));
        Assert.Contains("append-only", changed.MessageText, StringComparison.OrdinalIgnoreCase);
        await Assert.ThrowsAsync<PostgresException>(() => Factory.ExecuteAsOwnerAsync($"delete from stock_movements where stock_item_id = '{itemId}'"));
        await AssertLedgerAsync(itemId);
    }

    [Fact]
    [Trait("Scenario", "BE-T-108")]
    public async Task TwoReductionsAtOnce_NeverMakeStockNegative()
    {
        var (admin, _, itemId) = await ProductAsync();
        var opened = await OpenAsync(admin, itemId, Batch(3));
        var batchId = opened.GetProperty("movements")[0].GetProperty("holdingId").GetGuid();
        var other = await AsAsync(AshaId);

        for (var i = 0; i < 25; i++)
        {
            var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var sends = new[] { admin, other }.Select(async client =>
            {
                await gate.Task;
                using var response = await AdjustAsync(client, itemId, "reduce", 2);
                var body = await response.Content.ReadAsStringAsync();
                return ((int)response.StatusCode, body);
            }).ToList();
            gate.SetResult();
            var results = await Task.WhenAll(sends);

            Assert.Equal([201, 422], results.Select(r => r.Item1).Order());
            Assert.Contains("insufficient-stock", results.Single(r => r.Item1 == 422).body, StringComparison.Ordinal);
            Assert.Equal(1m, await OnHandAsync(admin, itemId));
            await AssertLedgerAsync(itemId);

            // Back to 3 for the next round.
            await ExpectAsync(AdjustAsync(admin, itemId, "add", 2, batchId), HttpStatusCode.Created);
        }
    }

    [Fact]
    [Trait("Scenario", "BE-T-109")]
    public async Task PostingsOverTheSameItemsInOppositeOrder_BothComplete()
    {
        var (admin, _, first) = await ProductAsync("SKU-A");
        var (_, _, second) = await ProductAsync("SKU-B", admin: admin);
        var firstBatch = (await OpenAsync(admin, first, Batch(5))).GetProperty("movements")[0].GetProperty("holdingId").GetGuid();
        var secondBatch = (await OpenAsync(admin, second, Batch(5))).GetProperty("movements")[0].GetProperty("holdingId").GetGuid();

        Task PostAsync(params IncreaseLine[] lines) => InCompanyScopeAsync(CompanyA, AshaId, async services =>
        {
            var db = services.GetRequiredService<IAppDbContext>();
            await using var transaction = await db.Database.BeginTransactionAsync();
            await services.GetRequiredService<StockPostingService>().PostAsync(new StockPostingRequest(MovementSource.Adjustment, lines) { Reason = "Order test" }, CancellationToken.None);
            await transaction.CommitAsync();
        });

        var postings = Enumerable.Range(0, 10).SelectMany(_ => new[]
        {
            Task.Run(() => PostAsync(new IncreaseLine(first, firstBatch, 1), new IncreaseLine(second, secondBatch, 1))),
            Task.Run(() => PostAsync(new IncreaseLine(second, secondBatch, 1), new IncreaseLine(first, firstBatch, 1))),
        });
        await Task.WhenAll(postings);

        Assert.Equal((25m, 25m), (await OnHandAsync(admin, first), await OnHandAsync(admin, second)));
        await AssertLedgerAsync(first);
        await AssertLedgerAsync(second);
    }

    [Fact]
    [Trait("Scenario", "BE-T-110")]
    public async Task RandomPostings_KeepTheLedgerInvariants()
    {
        var (admin, _, a) = await ProductAsync("SKU-A", decimals: 2);
        var (_, _, b) = await ProductAsync("SKU-B", decimals: 2, admin: admin);
        var lots = await RawMaterialAsync(admin, CompanyA);
        var items = new[] { a, b, lots };
#pragma warning disable CA5394 // A seeded generator makes the property test repeatable; nothing here is about security.
        var random = new Random(20261207);
        var expiry = new DateOnly(2030, 1, 1);

        // Straight through the service (as the Company Admin, so nothing waits for approval): 200 HTTP calls would meet the company rate limit.
        for (var i = 0; i < 200; i++)
        {
            var itemId = items[random.Next(items.Length)];
            var quantity = random.Next(1, 500) / 100m;
            var holdings = await HoldingIdsAsync(itemId);
            var action = random.Next(3);
            var request = action switch
            {
                0 => new StockAdjustmentRequest
                {
                    StockItemId = itemId,
                    Direction = AdjustmentDirection.Add,
                    Quantity = quantity,
                    Reason = "Random add",
                    NewHolding = new HoldingInput { Quantity = quantity, UnitCost = 1m, ExpiryDate = expiry.AddDays(random.Next(365)) },
                },
                1 when holdings.Count > 0 => new StockAdjustmentRequest
                {
                    StockItemId = itemId,
                    Direction = AdjustmentDirection.Add,
                    Quantity = quantity,
                    Reason = "Random top-up",
                    HoldingId = holdings[random.Next(holdings.Count)],
                },
                _ => new StockAdjustmentRequest { StockItemId = itemId, Direction = AdjustmentDirection.Reduce, Quantity = quantity, Reason = "Random issue" },
            };

            await InCompanyScopeAsync(CompanyA, AshaId, async services =>
            {
                try
                {
                    await services.GetRequiredService<AdjustmentService>().CreateAsync(request, CancellationToken.None);
                }
                catch (BusinessRuleException ex) when (ex.Code == "insufficient-stock")
                {
                    // A short issue is refused whole; the invariants below still hold.
                }
            });
            await AssertLedgerAsync(itemId);
        }

#pragma warning restore CA5394
        Assert.True(int.Parse(await ScalarAsync("select count(*)::text from stock_movements"), System.Globalization.CultureInfo.InvariantCulture) > 100);
    }

    [Fact]
    [Trait("Scenario", "BE-T-111")]
    public async Task AShortIssue_NamesTheItem_AndAHeldLock_IsBusy()
    {
        var (admin, _, itemId) = await ProductAsync();
        await OpenAsync(admin, itemId, Batch(3));

        using var shortIssue = await AdjustAsync(admin, itemId, "reduce", 4);
        await AssertProblemAsync(shortIssue, 422, "insufficient-stock");
        var problem = await ReadJsonAsync(shortIssue);
        Assert.Equal(("Item SKU-1", 3m, 4m, "u0"), (Str(problem, "itemName"), problem.GetProperty("available").GetDecimal(), problem.GetProperty("requested").GetDecimal(), Str(problem, "unitCode")));

        await using var holder = new NpgsqlConnection(PostgresFixture.AsOwner(Factory.ConnectionString));
        await holder.OpenAsync();
        await using var transaction = await holder.BeginTransactionAsync();
        await using (var lockRow = new NpgsqlCommand($"select id from stock_items where id = '{itemId}' for update", holder, transaction))
        {
            await lockRow.ExecuteScalarAsync();
        }

        using var busy = await AdjustAsync(admin, itemId, "reduce", 1);
        await AssertProblemAsync(busy, 409, "stock-busy");
        Assert.Equal("1", busy.Headers.RetryAfter!.Delta!.Value.TotalSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture));
        await transaction.RollbackAsync();
        Assert.Equal(3m, await OnHandAsync(admin, itemId));
    }

    [Fact]
    [Trait("Scenario", "BE-T-158")]
    public async Task APostingThatFails_LeavesNothing_AndAStaleKeyIsTakenOver()
    {
        var (admin, _, itemId) = await ProductAsync();

        // A fault after the ledger insert: the whole posting and its key go.
        await Factory.ExecuteAsOwnerAsync("""
            create function test_stock_fault() returns trigger language plpgsql as $$ begin raise exception 'injected fault'; end $$;
            create trigger test_stock_fault after insert on stock_movements for each row when (new.qty_delta = 13) execute function test_stock_fault();
            """);
        var faultKey = Guid.NewGuid();
        try
        {
            using var failed = await SendWithKeyAsync(admin, Opening, new { stockItemId = itemId, lines = new[] { Batch(13) } }, faultKey);
            Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        }
        finally
        {
            await Factory.ExecuteAsOwnerAsync("drop trigger test_stock_fault on stock_movements; drop function test_stock_fault();");
        }

        Assert.Equal("0|0|0|0", await ScalarAsync(
            $"select (select count(*) from stock_movements)::text || '|' || (select count(*) from stock_batches)::text || '|' || (select on_hand_qty::int from stock_items where id = '{itemId}')::text || '|' || (select count(*) from idempotency_keys where key = '{faultKey}')::text"));

        // A record left in progress by a crashed request (same hash) is taken over after 60 s, and the posting runs once.
        var json = $"{{\"stockItemId\":\"{itemId}\",\"lines\":[{{\"quantity\":7,\"unitCost\":10,\"expiryDate\":\"2030-12-31\"}}]}}";
        var key = Guid.NewGuid();
        await using var db = Factory.CreateDbContext(CompanyA);
        var store = new IdempotencyStore(db, Factory.Clock, Microsoft.Extensions.Options.Options.Create(new IdempotencyOptions()));
        var started = await store.BeginAsync(AshaId, CompanyA, key, "POST", Opening, SHA256.HashData(Encoding.UTF8.GetBytes(json)), allowTakeover: true, CancellationToken.None);
        Assert.Equal(IdempotencyOutcome.Started, started.Outcome);

        HttpRequestMessage Send()
        {
            var request = new HttpRequestMessage(HttpMethod.Post, Opening) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
            request.Headers.Add("Idempotency-Key", key.ToString());
            return request;
        }

        await ExpectProblemAsync(admin.SendAsync(Send()), 409, "idempotency-in-progress");
        Factory.Clock.UtcNow = Factory.Clock.UtcNow.AddSeconds(61);
        var taken = await ExpectAsync(admin.SendAsync(Send()), HttpStatusCode.Created);
        var replay = await ExpectAsync(admin.SendAsync(Send()), HttpStatusCode.Created);
        // The crashed request wakes up: with its old lease it can neither complete nor release the record the retry took over.
        Assert.False(await store.CompleteAsync(started.RecordId, started.Lease, 201, "{}", CancellationToken.None));
        await store.ReleaseAsync(started.RecordId, started.Lease, CancellationToken.None);
        Assert.True(JsonElement.DeepEquals(taken, await ExpectAsync(admin.SendAsync(Send()), HttpStatusCode.Created)));
        Assert.True(JsonElement.DeepEquals(taken, replay), $"Replay differs: {replay}");
        Assert.Equal(7m, await OnHandAsync(admin, itemId));
        Assert.Equal("1", await ScalarAsync("select count(*)::text from stock_batches"));

        // A posting route needs the key.
        await ExpectProblemAsync(admin.PostAsJsonAsync(Opening, new { stockItemId = itemId, lines = new[] { Batch(1) } }), 400, "validation-failed");
    }

    [Fact]
    [Trait("Scenario", "BE-T-158")]
    public async Task AStalledRequestWhoseKeyWasTakenOver_CannotPostASecondTime()
    {
        var (admin, _, itemId) = await ProductAsync();
        var key = Guid.NewGuid();
        var body = new { stockItemId = itemId, lines = new[] { Batch(7) } };

        // The original request stalls on the item lock held by another transaction.
        await using var holder = new NpgsqlConnection(PostgresFixture.AsOwner(Factory.ConnectionString));
        await holder.OpenAsync();
        await using var transaction = await holder.BeginTransactionAsync();
        await using (var lockRow = new NpgsqlCommand($"select id from stock_items where id = '{itemId}' for update", holder, transaction))
        {
            await lockRow.ExecuteScalarAsync();
        }

#pragma warning disable CA2025 // Both requests are awaited below, before anything is disposed.
        var original = SendWithKeyAsync(admin, Opening, body, key);
        await WaitForLockWaitersAsync(1);

        // 61 s later a retry takes the key over and waits on the lock as well; then the lock is let go and both run.
        Factory.Clock.UtcNow = Factory.Clock.UtcNow.AddSeconds(61);
        var retry = SendWithKeyAsync(admin, Opening, body, key);
        await WaitForLockWaitersAsync(2);
        await transaction.RollbackAsync();

        using var first = await original;
        using var second = await retry;
#pragma warning restore CA2025
        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Conflict], new[] { first.StatusCode, second.StatusCode }.Order());
        var refused = first.StatusCode == HttpStatusCode.Conflict ? first : second;
        await AssertProblemAsync(refused, 409, "idempotency-in-progress");
        Assert.Equal(7m, await OnHandAsync(admin, itemId));
        Assert.Equal("1|1|completed", await ScalarAsync(
            $"select (select count(*) from stock_batches where stock_item_id = '{itemId}')::text || '|' || (select count(*) from stock_movements where stock_item_id = '{itemId}')::text || '|' || (select status from idempotency_keys where key = '{key}')"));
        await ExpectAsync(SendWithKeyAsync(admin, Opening, body, key), HttpStatusCode.Created);
        Assert.Equal(7m, await OnHandAsync(admin, itemId));
        await AssertLedgerAsync(itemId);
    }

    [Fact]
    [Trait("Scenario", "BE-T-158")]
    public async Task APostingUnderATakenOverLease_IsRefusedAndRolledBack()
    {
        var (admin, _, itemId) = await ProductAsync();
        await OpenAsync(admin, itemId, Batch(7));
        var key = Guid.NewGuid();
        var hash = SHA256.HashData([1, 2, 3]);
        var options = Microsoft.Extensions.Options.Options.Create(new IdempotencyOptions());

        // The original begins; 61 s later a retry takes the key over with a new lease.
        IdempotencyDecision original;
        await using (var db = Factory.CreateDbContext(CompanyA))
        {
            original = await new IdempotencyStore(db, Factory.Clock, options).BeginAsync(AshaId, CompanyA, key, "POST", Opening, hash, allowTakeover: true, CancellationToken.None);
        }

        Factory.Clock.UtcNow = Factory.Clock.UtcNow.AddSeconds(61);
        await using (var db = Factory.CreateDbContext(CompanyA))
        {
            var retry = await new IdempotencyStore(db, Factory.Clock, options).BeginAsync(AshaId, CompanyA, key, "POST", Opening, hash, allowTakeover: true, CancellationToken.None);
            Assert.Equal((IdempotencyOutcome.Started, original.RecordId), (retry.Outcome, retry.RecordId));
            Assert.NotEqual(original.Lease, retry.Lease);
        }

        // The original now posts through the service under its old lease: refused, and the posting rolls back.
        var refused = await Assert.ThrowsAsync<ConflictException>(() => InCompanyScopeAsync(CompanyA, AshaId, async services =>
        {
            var context = services.GetRequiredService<Kalgee.Api.Filters.IdempotencyContext>();
            // Start is the filter's (internal to the API); the test plays the filter.
            typeof(Kalgee.Api.Filters.IdempotencyContext).GetMethod("Start", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .Invoke(context, [original.RecordId, original.Lease, "test"]);
            await services.GetRequiredService<OpeningStockService>().PostAsync(
                new OpeningStockRequest { StockItemId = itemId, Lines = [new HoldingInput { Quantity = 5, UnitCost = 10, ExpiryDate = new DateOnly(2030, 12, 31) }] },
                CancellationToken.None);
        }));

        Assert.Equal("idempotency-in-progress", refused.Code);
        Assert.Equal("1|1|in_progress", await ScalarAsync(
            $"select (select count(*) from stock_batches where stock_item_id = '{itemId}')::text || '|' || (select count(*) from stock_movements where stock_item_id = '{itemId}')::text || '|' || (select status from idempotency_keys where key = '{key}')"));
        Assert.Equal(7m, await OnHandAsync(admin, itemId));
        await AssertLedgerAsync(itemId);
    }

    [Fact]
    [Trait("Scenario", "BE-T-159")]
    public async Task TheEngineRules_AreKeptOverTheApi()
    {
        var (admin, product, itemId) = await ProductAsync();

        // 1.5 of a unit with no decimals.
        await ExpectInvalidAsync(PostOpeningAsync(admin, itemId, Batch(1.5m)), "lines[0].quantity");

        // Expiry before manufacturing; selling above MRP.
        await ExpectInvalidAsync(PostOpeningAsync(admin, itemId, new { quantity = 1, unitCost = 1, manufacturedOn = "2027-01-02", expiryDate = "2027-01-01" }), "lines[0].expiryDate");
        await ExpectProblemAsync(PostOpeningAsync(admin, itemId, new { quantity = 1, unitCost = 1, expiryDate = "2027-01-01", sellingPrice = 105, mrp = 100 }), 422, "price-above-mrp");

        // A batch number is unique per item.
        await OpenAsync(admin, itemId, Batch(2, number: "BATCH-7"));
        await ExpectProblemAsync(PostOpeningAsync(admin, itemId, Batch(1, number: "BATCH-7")), 409, "holding-number-taken");

        // Opening stock closes with the first other movement.
        await ExpectAsync(AdjustAsync(admin, itemId, "reduce", 1), HttpStatusCode.Created);
        await ExpectProblemAsync(PostOpeningAsync(admin, itemId, Batch(1)), 422, "opening-stock-closed");

        // A product that has moved keeps its unit, even back at 0 on hand.
        await ExpectAsync(AdjustAsync(admin, itemId, "reduce", 1), HttpStatusCode.Created);
        var moved = await GetProductAsync(admin, IdOf(product));
        Assert.Equal((0m, true), (moved.GetProperty("onHandQty").GetDecimal(), moved.GetProperty("unitLocked").GetBoolean()));
        var otherUnit = await UnitAsync(admin, "box");
        var body = Body(otherUnit, product.GetProperty("categoryId").GetGuid(), "SKU-1", "Item SKU-1");
        await ExpectProblemAsync(admin.PutAsJsonAsync($"{Products}/{IdOf(product)}", WithVersion(body, moved)), 422, "unit-locked");
        await ExpectProblemAsync(admin.DeleteAsync($"{Products}/{IdOf(product)}"), 422, "product-in-use");
        await AssertLedgerAsync(itemId);
    }

    /// <summary>Waits until that many sessions wait for a row lock (at most 10 s).</summary>
    private async Task WaitForLockWaitersAsync(int count)
    {
        // As the owner: wait events of other roles' sessions are hidden from the application role.
        await using var connection = new NpgsqlConnection(PostgresFixture.AsOwner(Factory.ConnectionString));
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("select count(*) from pg_stat_activity where datname = current_database() and wait_event_type = 'Lock'", connection);
        for (var i = 0; i < 100; i++)
        {
            if ((long)(await command.ExecuteScalarAsync())! >= count)
            {
                return;
            }

            await Task.Delay(100);
        }

        Assert.Fail($"Fewer than {count} requests reached the item lock.");
    }

    private async Task<List<Guid>> HoldingIdsAsync(Guid stockItemId)
    {
        await using var db = Factory.CreateDbContext(CompanyA);
        var batches = await db.StockBatches.Where(h => h.StockItemId == stockItemId).Select(h => h.Id).ToListAsync();
        var lots = await db.InventoryLots.Where(h => h.StockItemId == stockItemId).Select(h => h.Id).ToListAsync();
        return [.. batches.Concat(lots).Order()];
    }
}
