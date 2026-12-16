# Regression check

Run `dotnet run --project tests/Nota.ModularUiTest -c Release -- --detail-selection`. With automatic opening off, a pointer press and release on the empty part of a header leaves the panel closed. The next press opens the correct device chain. Before the change the Session case opened a rename prompt and failed, while Arrangement passed. Both pass after the fix.
