# Nextorm LINQPad demo (SQLite)

A reproducible demo for the separate `Nextorm.LINQPad` driver: run one typed
Nextorm query against a real SQLite database in LINQPad, in both the dynamic
and the static context mode, without writing a separate application.

## Prerequisites

- Windows x64 with LINQPad **9.12.5** (the verified host for this demo) running
  queries on **.NET 11.0.1**.
- The `Nextorm.LINQPad` driver installed in LINQPad as a third-party driver.
  The package is built from this repository — it is not published to nuget.org
  as part of this increment:

  ```powershell
  dotnet pack src/nextorm.linqpad/nextorm.linqpad.csproj -c Release -o $env:TEMP\nextorm-linqpad-feed
  ```

  Then, in LINQPad, open the driver installer (**More drivers…**), add the
  folder above as a NuGet source in **NuGet Settings**, and install
  **Nextorm.LINQPad**. Two drivers appear: `Nextorm (dynamic, SQLite)` and
  `Nextorm (static, SQLite)`.

## Files

| File | Purpose |
|---|---|
| `nextorm-demo.db` | Sample SQLite database (`authors`, `books` with a foreign key). |
| `create-demo-database.sql` | Recreates `nextorm-demo.db` from scratch (schema + rows). |
| `typed-query.linq` | The LINQPad query used below (identical for both modes). |
| `static-context/` | Source of the demo static context (`StaticDemoContext`). |

The database holds three authors — Ada (1), Alan (2), Grace (3) — and four
books (`Notes`, `Sketch`, `Machines`, `Compilers`). Point the connection at a
*copy* of `nextorm-demo.db` if you want to experiment with writes; the shipped
query only reads.

## Dynamic mode

1. Add a connection in LINQPad and choose **Nextorm (dynamic, SQLite)**.
2. In the connection dialog, browse to `nextorm-demo.db`, keep the default
   access mode (`ReadWrite` — open existing database), and click
   **Test connection**, then **OK**.
3. Expand the connection in **Schema Explorer**: tables `authors` and `books`
   appear with their columns, and `books` carries the relationship item
   `author_id → authors.id`.
4. Open `typed-query.linq` (or paste its contents into a new Statements query
   on this connection) and execute it. Expected dumped lines:

   ```text
   FILTERED:2=Alan,3=Grace
   JOINED:Notes=Ada=1843,Sketch=Ada=1842,Machines=Alan=1936
   ```

   (`Compilers` drops out of the JOIN because its `year` is `NULL`.)

5. Open the **SQL tab** to see the generated SQL. Parameter values are shown
   as `?` placeholders by default; the raw values appear only if you tick
   *Show raw parameter values in the SQL tab* in the connection dialog.

## Static mode

1. Build the demo context from this repository root:

   ```powershell
   dotnet build examples/nextorm.examples.linqpad/static-context/StaticDemoContext.csproj -c Release
   ```

2. Add a connection in LINQPad and choose **Nextorm (static, SQLite)**. In the
   connection dialog, select the built `StaticDemoContext.dll` (under
   `static-context/bin/windows/Release/net11.0-windows/`) and the type
   `NextormLinqPadDemo.StaticDemoContext`, then set the same SQLite database
   file and access mode as above.
3. Schema Explorer now lists the context's own tables (`Authors`, `Books`).
4. Run the same `typed-query.linq`; the expected lines are identical to the
   dynamic mode above.
