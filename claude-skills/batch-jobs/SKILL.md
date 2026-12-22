---
name: batch-jobs
description: How to write scheduled and batch jobs in this project with Hangfire — per-tenant execution, business date, idempotency via job_runs, batching and checkpoints, and the daily, month-end and year-end job list (interest accrual and posting, penalties, arrears, delinquency, dormancy, provisioning, period close, dividends). Use when creating or changing any background or end-of-day process.
---

# Batch jobs

Reference: `docs/04-architecture.md §10`, `docs/01-requirements.md §3.11`, ADR-011.

## Shape of every job

```csharp
public sealed class SavingsInterestAccrualJob(ITenantJobRunner runner, ISavingsInterestService service)
{
    [AutomaticRetry(Attempts = 3)]
    [DisableConcurrentExecution(timeoutInSeconds: 3600)]
    public Task Run(Guid tenantId, DateOnly businessDate, CancellationToken ct) =>
        runner.RunOnce(tenantId, "savings-interest-accrual", businessDate, ct,
            (ctx, ct2) => service.AccrueAsync(businessDate, ctx.Checkpoint, ct2));
}
```

`ITenantJobRunner.RunOnce`:
1. Sets `ITenantContext` and `app.tenant_id` for the tenant.
2. Inserts or reads the `job_runs (tenant_id, job_name, business_date)` row; if `Completed`, returns immediately (idempotent).
3. Marks `Running`, runs the work, records processed/failed counts and errors, marks `Completed` or `Failed`.

## Rules

- **Per tenant.** A dispatcher enqueues one job per active tenant; jobs never loop over tenant data themselves.
- **Business date.** Jobs receive the tenant business date as a parameter. Never use the server clock to decide what to process.
- **Idempotent at two levels:** the `job_runs` guard for the whole run, and idempotency keys on each posting (e.g. `INT-POST:{accountId}:{periodEnd}`) so a partially completed run can resume without double posting.
- **Batching.** Process in batches (e.g. 500 accounts) ordered by ID, each batch in its own transaction; store the last processed ID as a checkpoint so a retry resumes.
- **All money through the posting engine.** Jobs call domain services, which call `IPostingEngine`.
- **Errors.** A failing account is logged to `job_run_errors` and skipped; the job finishes as `CompletedWithErrors` and is visible on the dashboard. Do not let one bad record stop a tenant's month-end.
- **Order matters.** End-of-day runs steps in a defined order; a step starts only when the previous one completed.

## End-of-day order (per tenant)

1. Close teller sessions check (warn if any open)
2. Standing instructions
3. Maturities (fixed-term deposits)
4. Savings interest accrual (for the business date)
5. Savings interest posting (if the date is a posting date for the product)
6. Contribution arrears and missed-contribution penalties
7. Loan installment due processing and penalty calculation
8. Delinquency (DPD, bucket) update
9. Guarantor notifications and recovery queue
10. Dormancy and hold expiry
11. Subledger ↔ GL reconciliation (alert on difference)
12. Advance business date

Month-end (after the last day's EOD): provisioning, accrual postings for accrual basis, period soft-close, month-end reports.
Year-end (manual, after GA approval): close income/expense to surplus, surplus allocation, dividend run, hard-close.

## Testing

- Run twice for the same date → no new postings.
- Kill mid-run (throw after batch N) → retry completes with the correct totals.
- Two tenants → each job only touches its tenant (isolation test).
- Rate change mid-period → accrual uses both versions correctly.
- Compare posted interest against the worked examples and a spreadsheet portfolio.

## Hosting notes (no Docker)

- Hangfire uses PostgreSQL storage (`Hangfire.PostgreSql`), schema `hangfire`.
- **The Hangfire server runs only in `Sacco.Worker`** (Windows Service via `UseWindowsService()`, or systemd via `UseSystemd()`), never inside the API/IIS process (ADR-022). The API only enqueues. Give the worker a shutdown timeout long enough for a batch to reach its checkpoint.
- Cross-tenant infrastructure (tenant dispatcher, outbox relay) uses the `sacco_system` role; per-tenant job work uses `sacco_app` with the tenant set per transaction.
- Test Hangfire.PostgreSql against Npgsql 10 before go-live (Npgsql 10 returns `DateOnly` for `date` columns).
- Hangfire dashboard only for platform admins and tenant managers (filtered to their tenant's runs through our own job dashboard UI, not the raw Hangfire dashboard).
