# Telemetry

Use this guide to choose where to collect logs, metrics, and traces for a database-backed NextORM context. NextORM provides SQL logging, interceptor callbacks, and the `NextORM` activity source. It doesn't provide a `Meter` or an `ActivityService.AddFactory` API.

## Log SQL

Configure `UseLoggerFactory` to write SQL and connection events through `Microsoft.Extensions.Logging`. To configure log levels and control whether parameter values appear in logs, see [Logging](04-logging.md).

With `Debug` enabled for the context logger, NextORM logs the batch SQL before sending it under `Executing batch: {sql}`. It logs bound parameter values only when `LogSensitiveData(true)` is set.

## Measure SQL commands

Register an [`IQueryInterceptor`](xref:NextORM.Core.IQueryInterceptor) through `DataContextBuilder.AddInterceptor` for contexts created by a builder, or `DataContext.AddInterceptor` for one context. Use the command callbacks to record metrics in your application's `System.Diagnostics.Metrics.Meter`:

* In `CommandExecuting`, count execution attempts, including executions that reuse a cached command. `CommandInitialized` tracks command creation and doesn't fire when NextORM reuses the command.
* In `CommandExecuted`, record the supplied `elapsed` value in a duration histogram.
* In `CommandFailed`, count failed executions. This callback supplies the exception; it doesn't supply a duration.

To collect these metrics with OpenTelemetry, register the name of your meter with `AddMeter`. To check what an interceptor covers, see [Interceptors](02-interceptors.md#limitations).

## Trace database operations

Subscribe to the `NextORM` activity source with `ActivityListener`, or call `AddSource("NextORM")` when configuring OpenTelemetry. The source traces query preparation, including cache lookup and SQL generation when they occur, and [SQL batch operations](#trace-sql-batches). This subscription needs no metric interceptor. To measure preparation independently of trace sampling, register an [`IQueryPreparationInterceptor`](xref:NextORM.Core.IQueryPreparationInterceptor); see [Query preparation diagnostics](02-interceptors.md#query-preparation-diagnostics).

To see SQL commands in a request trace, enable OpenTelemetry instrumentation for your ADO.NET driver if it supports tracing. For example, use [`AddSqlClientInstrumentation()`](https://github.com/open-telemetry/opentelemetry-dotnet-contrib/tree/main/src/OpenTelemetry.Instrumentation.SqlClient) for SqlClient or [`AddNpgsql()`](https://www.npgsql.org/doc/diagnostics/tracing.html) for Npgsql.

If you need a custom command span, use your own `ActivitySource` in an `IQueryInterceptor`: start the span in `CommandExecuting` and finish it in `CommandExecuted` or `CommandFailed`. Keep span state per execution because the interceptor can serve multiple contexts and commands can be reused. Register your source name with `AddSource` when configuring OpenTelemetry.

For reader commands, `CommandExecuted` fires when the driver returns the reader. To measure the full operation, start a span in your application around the terminal call and, for streaming queries, keep it open until you finish enumerating the results. This includes reading and materializing rows.

## Trace SQL batches

The same `NextORM` activity source reports these spans for [supported SQL batches](../guide/25-sql-batch.md#provider-support), whether the driver uses a native `DbBatch` or a single `DbCommand` with joined statements:

| Span | What it measures |
|---|---|
| `nextorm.batch.prepare` | Building the batch plan and result mappers. This happens before direct execution or in an explicit `Prepare()` call. |
| `nextorm.batch.execute` | One `ExecuteReader` or `ExecuteReaderAsync` call for the entire batch. The span ends when the driver returns the reader, throws an error, or reports cancellation. It excludes reading rows, moving between result sets, and materializing results. |

Each execution of a prepared batch produces an execution span when it reaches the driver, without repeating the preparation span. `ToSql()` only renders SQL: it can produce a `nextorm.sql.render` span but doesn't produce a batch execution span.

The `IQueryInterceptor` command callbacks don't observe batch execution, and NextORM provides no built-in batch metrics or per-statement batch spans. To measure end-to-end batch latency, record the duration in your application around the terminal call. For a streaming batch, measure through the end of enumeration.
