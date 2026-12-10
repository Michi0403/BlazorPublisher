# PublisherStudio typed workbook receiver

2026-12-10 · Apple silicon macOS · .NET SDK 10.0.404

The existing `publisher.document.create` capability accepts a structured `workbook` for `kind: "spreadsheet"` through the usual PublisherStudio approval. Typed workbooks require verified 1-Wire protection on the request and completed response, including loopback. Existing text and CSV callers keep their original forms and transport policy. A typed request selects the editor using the existing `sessionId` and specifies a sheet name and rows. Cells accept text, numbers, booleans, nulls and `{"sum":"B2:B3"}` for a same-sheet range of explicit numeric values.

PublisherStudio builds the XLSX, reopens its workbook and worksheet parts, verifies every cell and its native type, and checks formulas and cached results before inserting it. It saves the editable publication snapshot through the standard recovery service before returning success. The protected creation record retains the exact approved request identity, the receipt, and the delivered bytes. The receipt gives the publication, page and spreadsheet object IDs, sheet dimensions, populated cell and formula counts, input digest and file digest. The input digest is uppercase SHA-256 over the UTF-8 bytes from the default .NET `JsonSerializer.SerializeToUtf8Bytes(JsonElement)` for the approved `workbook` value.

When a sender misses completion, it sends a fresh protected `WorkStatusRequest` with the original correlation, request ID and requested session. The response has the original `DocumentCreation` receipt and the normal `WorkResult.ResultJson` with the same verified file. Large files use the existing `publisher.file.read` transfer. A new transfer handle may accompany the original bytes. An unsigned request, different peer, correlation or requested session cannot recover a typed result. An interrupted mutation whose durable receipt was never written remains unconfirmed and is protected from duplicate insertion by its existing claim.

## Verification

Build `tests/NativeDelivery/NativeDelivery.csproj` from the repository root with the usual licensed development environment. Run its output twice against the same dedicated scratch directory. On macOS, set `CFFIXED_USER_HOME` to an existing `profile` subdirectory of that directory for both processes. The test refuses to use the normal macOS user profile.

```sh
dotnet /path/to/NativeDelivery.dll --typed-workbook-create /path/to/isolated-scratch
dotnet /path/to/NativeDelivery.dll --typed-workbook-replay /path/to/isolated-scratch
```

The fixture checks text and number types, leading zeros, boolean and absent cells, preserved whitespace, literal formula-like text, a `SUM(B2:B3)` formula with cached result `20`, and independently computed source and artifact hashes. It refuses unsupported formulas, a self-reference, a value beyond Excel's exact precision, an invalid sheet name and an empty workbook. The second process reopens the existing publication snapshot, verifies the original object and workbook, compares the complete status payload with the initial result, and checks that concurrent exact retries and a changed-input retry leave one spreadsheet object.

The fixture checks the production approval coordinator refuses unsigned typed work and keeps the original CSV approval policy. It invokes the native receiver after the ordinary approval boundary and exercises the production receipt and status builder with isolated data. Full qualification still requires an ordinary LocalGPT request through live reciprocal 1-Wire approval, workbook verification at the sender, and an independently worded held-out task on supported platforms. The installed applications and their trust remain untouched by the fixture.

## PublisherStudio AI Assist entry point

Keep the publication open in a PublisherStudio editor tab. In a separate tab, open Organic Plugins, select **Spreadsheet / verified Excel workbook**, choose the open publication and current page, enter the request, and select **Request verified workbook**. The live Council capability must advertise `localgpt.council.verified-typed-workbook`. When one editor is open it is preselected. Multiple open editors require a choice. The profile uses `OrganicPlugins:DocumentCreation:VerifiedWorkbookCouncilMaxContextTokens` and `VerifiedWorkbookCouncilMaxOutputTokens` for its Council token budgets. The ordinary team and model settings still apply.

The request gives LocalGPT the exact PublisherStudio peer, the registered editor session and the reviewed one-based page. The publisher flow requests `organic.plugin.invoke` for `publisher.document.create` and keeps the existing LocalGPT and PublisherStudio approval stages. A typed request has no CSV/text proposal fallback. A separate CSV profile retains the original AI Assist route.

The UI rechecks the publication and page immediately before submission. A publication replacement or page reorder after submission but before eventual receiver approval still needs an end-to-end guard based on the original publication and page IDs. Keep that case in release qualification.
