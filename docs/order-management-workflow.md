# AdminFlow — Order Management Workflow

This document covers how orders are created, priced, progressed and cancelled, and how stock stays
correct under concurrent requests. Code: `AdminFlow.Domain/Entities/Order.cs` (rules) and
`AdminFlow.Infrastructure/Business/OrderService.cs` (transactions).

## 1. Order creation

`POST /api/v1/orders` with `{ customerId, notes?, items: [{ productId, quantity }] }`.

```mermaid
sequenceDiagram
    participant C as Client
    participant A as API / OrderService
    participant D as SQL Server
    C->>A: customerId + [productId, quantity]
    A->>A: validate input (1–100 lines, quantity 1–10,000), merge duplicate lines
    A->>D: customer exists and is active?
    A->>D: BEGIN TRANSACTION
    A->>D: SELECT products WHERE Id IN (…)  (must exist and be active)
    loop each product, in a fixed order
        A->>D: UPDATE Products SET StockQuantity -= @q WHERE Id=@id AND IsActive=1 AND StockQuantity >= @q
        alt 0 rows affected
            A->>D: ROLLBACK (all earlier reservations undone)
            A-->>C: 409 order.insufficient_stock
        end
    end
    A->>A: build Order: UnitPrice = Product.Price (snapshot), LineTotal, Subtotal, Tax, Total
    A->>D: INSERT Order + OrderItems
    A->>D: COMMIT
    A-->>C: 201 Created + order details
```

Validation, in order:
1. **Input:** at least one line and at most 100; each quantity between 1 and 10,000. Lines for the same
   product are merged, so stock is checked against the combined quantity.
2. **Customer:** must exist and be active (400).
3. **Products:** must all exist and be active (400, listing the offending ids).
4. **Stock:** reserved atomically per product (409 with the SKU and the available quantity).
5. **Amounts:** calculated on the server only (see section 3).
6. **Persistence:** the order and its items are inserted, then the transaction commits.

The `OrderDate` is the server's UTC time. The client cannot set it.

## 2. Transactions and rollback

The whole creation runs in **one database transaction**, wrapped in EF Core's execution strategy, so
SQL Server's transient-error retries re-run the complete unit. If any step fails (an unavailable product,
insufficient stock for any line, or a database error), nothing is saved: the order isn't inserted, and
every stock reservation made earlier in the transaction is undone.

A test places an order for 10 of product A and 3 of product B when only 2 of B exist. It confirms that
the request fails, product A's stock is unchanged, and no order was created.

## 3. Price snapshots and totals

- `OrderItem.UnitPrice` is copied from `Product.Price` when the item is added, and never changes afterwards.
  Changing the product price (`PUT /products/{id}`) has no effect on existing orders. This is verified
  both in tests and live.
- `LineTotal = UnitPrice × Quantity`, `Subtotal = Σ LineTotal`,
  `Tax = round(Subtotal × Orders:TaxRate, 2, away from zero)`, `TotalAmount = Subtotal + Tax`.
- Request fields such as `unitPrice`, `lineTotal`, `subtotal` or `totalAmount` don't exist in the contract
  and are ignored.
- The database also enforces non-negative amounts and positive quantities with check constraints.

## 4. Status transitions

```mermaid
stateDiagram-v2
    [*] --> Pending
    Pending --> Confirmed
    Pending --> Cancelled
    Confirmed --> Processing
    Confirmed --> Cancelled
    Processing --> Shipped
    Processing --> Cancelled
    Shipped --> Delivered
    Delivered --> [*]
    Cancelled --> [*]
```

- Only these transitions are allowed. The table lives in the domain (`Order.AllowedTransitionsFrom`),
  and every order response includes `allowedTransitions`, so the frontend can show only valid actions.
- Anything else, such as skipping a step, going backwards, or changing a Delivered or Cancelled order,
  returns **409** `order.invalid_status_transition`. Unknown status names return 400.
- **Cancellation is allowed until shipment.** Shipped and Delivered orders cannot be cancelled. That would
  need a returns workflow, which isn't implemented.
- Items can only be added while an order is Pending (domain rule). The API has no endpoint to edit order
  lines yet.
- Staff can progress orders (Confirm, Process, Ship, Deliver). Cancelling requires Admin or Manager.

## 5. Cancellation and stock restoration

When an order moves to `Cancelled`, all of this happens in one transaction:

1. The status update runs as `UPDATE Orders SET Status = 'Cancelled' … WHERE Id = @id AND Status = @current`.
   `Status` is an optimistic-concurrency token.
2. For each product on the order: `UPDATE Products SET StockQuantity = StockQuantity + @q WHERE Id = @id`.
3. Commit.

**Stock is restored exactly once:**
- A second cancellation request after the first has committed fails the transition check
  (Cancelled is final), so it returns 409 without touching stock.
- Concurrent cancellations both read `Pending`, but only one `UPDATE … WHERE Status = 'Pending'` can
  affect the row. The other gets a concurrency exception, its transaction (including its stock
  restoration) is rolled back, and it returns 409 `order.concurrent_status_change`.
- Verified on SQL Server: 8 simultaneous cancellations of one order gave 1 × 200 and 7 × 409, and the
  stock was restored once.

Inactive products still get their stock back. Cancelled orders stay in the database for history and are
excluded from revenue.

## 6. Concurrency strategy

| Risk | Protection |
|---|---|
| Overselling (two orders for the last unit) | Atomic conditional `UPDATE … WHERE StockQuantity >= @q`. SQL Server evaluates the condition under a row lock at write time, so a value read earlier is never trusted. |
| Lost stock updates (adjustment vs. order) | All stock changes are relative updates (`StockQuantity ± @n`) in a single statement; stock is never read and then written back. |
| Deadlocks between multi-line orders | Products are always reserved in the same order (sorted by id), whatever the order of the request lines. |
| Double cancellation / conflicting transitions | `Orders.Status` is an optimistic-concurrency token (`WHERE Status = @current`). |
| Negative stock from any path | `CK_Products_StockQuantity_NonNegative` check constraint as the last line of defence. |
| Duplicate order numbers | Unique index `IX_Orders_OrderNumber` plus retry with a new number (up to 3 attempts). |
| Removing the last administrator concurrently | Serializable transaction around the admin-count check; deadlock victims are retried by the execution strategy and then see the updated count. |

**Verified on SQL Server** (automated, against a throwaway database built from the real migrations):

| Scenario | Result |
|---|---|
| 20 parallel orders for a product with 5 in stock | exactly 5 created, 15 × 409, stock 0, 5 distinct order numbers |
| 20 parallel two-line orders with lines in opposite orders | no deadlock errors; stock exactly consistent |
| 25 parallel −1 and 5 parallel +2 adjustments on stock 10 | no lost updates; never negative |
| 8 parallel cancellations | 1 success; stock restored once |
| 2 admins demoting each other at the same instant | 1 success; 1 active admin remains |

These guarantees come from SQL Server's locking. The SQLite-based API tests cover the functional rules,
but they are **not** evidence of concurrency behaviour.

## 7. Order numbers

Format: `ORD-{yyyyMMdd}-{8 random Crockford Base32 characters}`, for example `ORD-20261129-6YEJBYKJ`.

- It is generated in the application from a cryptographic RNG (40 bits per day), so concurrent requests
  need no database round trip and no shared counter.
- The existing unique index is the final guarantee. On the practically impossible collision, the whole
  transaction is rolled back and retried with a new number.
- Crockford Base32 avoids the easily confused letters I, L, O and U.
- The number is not sequential, so it doesn't reveal order volume.
