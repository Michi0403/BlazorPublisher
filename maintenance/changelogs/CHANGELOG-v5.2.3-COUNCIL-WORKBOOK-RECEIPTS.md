# PublisherStudio 5.2.3

- Treat an explicit OneWire Council completion receipt as the prerequisite for reporting workbook-request completion. Surface failed, cancelled, declined and unreported results in the workbook editor.
- Keep workbook changes marked unverified until the author reviews the cells and applies the workbook to its frame. Preserve legacy status handling for chat replies.
- The RTX 3060 acceptance pass reproduced a workbook request that reported completion while its target cells remained empty. This release covers receipt interpretation. An authenticated workbook edit with cell-by-cell read-back remains an acceptance case.
