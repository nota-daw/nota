# Desktop review registry

One TSV per area. The key is (path, scope). Use repository-relative paths and ordinal ordering. A type row covers residual responsibilities in that file. Named decision rows separate independently testable operations within a mixed type. Qualify nested types with dots and use a signature when overloads need different owners. Split additional decisions before verifying a mixed row. AXAML has a markup row. An assigned review package does not imply review completion.

- **package** is the slice accountable for the final review of this path. Earlier pilots can add evidence. Keep moves and replacements traceable to the old row.
- **origin** is seed for the historical inventory and added for paths introduced since. Keep the immutable [inventory](../../../specs/128-avalonia-ui-refactor/inventory.tsv) unchanged.
- **status** starts at unreviewed. Move to change-required or retained, then verified only after evidence review. Use a dash for fields not yet assessed.
- **owner** identifies the responsible component or decision function. **case_id** names an executable test or visual check. **evidence** links its result. **disposition** explains extraction, justified retention, replacement or retirement.

For the scripting merge the new review assignments are experimental preferences (022), custom devices (038), Assistant focus (052) and scripting UI (053). Preserve the current trust and enablement behavior. Include the existing App → Scripting and Scripting → Application/Mcp references when deriving the dependency baseline. Keep scripting outside Presentation.
