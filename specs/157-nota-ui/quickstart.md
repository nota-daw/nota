# Quickstart: checking Nota.UI

```powershell
dotnet build Nota.sln -c Release
dotnet run --project tests/Nota.SmokeTest -c Release --no-build
dotnet run --project tests/Nota.ArchitectureTests -c Release --no-build -- --changed origin/develop
dotnet run --project showcase/Nota.UI.Showcase.Tests -c Release
dotnet run --project showcase/Nota.UI.Showcase.Desktop
```

Expected: all checks pass; the Showcase opens on the overview; switching theme, accent and text size repaints at once; search for "switch" leaves the switch page; Nota looks as before in all four themes and in the classic look.
