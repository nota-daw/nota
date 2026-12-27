# Quickstart: check Generate audio

## Without a model
```
dotnet test tests/Nota.UnitTests -c Release --filter Generation
dotnet tests/Nota.SmokeTest/bin/Release/net10.0/Nota.SmokeTest.dll --generate-audio
dotnet run --project tests/Nota.ModularUiTest -c Release -- --generate-audio <folder for screenshots>
```
The smoke part runs a fake generator over HTTP, so it covers the process, the protocol, the fit, the files and the placing.

## With a model
1. Build `am-server` and `ace-server` at the commits in `.github/workflows/generators.yml`, or take the workflow's artifacts, and put them in one folder.
2. Start Nota with `NOTA_GENERATOR_DIR` set to it.
3. Open Generate audio, accept the terms and download ACE Music V1 Flash.
4. At 174 BPM ask for a 4-bar "Jungle, chopped amen, dusty" at bar 5. It must run from bar 5 to bar 9, in time with the metronome, and one Undo must remove it with its track.
5. In A minor ask for a melody, then for an 8-bar vocal with Voice only on.
6. Turn the network off and repeat step 4.

## Before release
- Publish the programs of `generators.yml` as release `generators-1` of nota-daw/nota-models. They must be the very archives
  whose checksums are in `GeneratorCatalog.cs`: `ace-server-osx-arm64` from
  [run 52091926543](https://github.com/nota-daw/nota/actions/runs/52091926543), the other five from
  [run 52092419890](https://github.com/nota-daw/nota/actions/runs/52092419890) (kept until 2027-03-27). A new build has other checksums.
  Until then the download of a model fails at its program.
- Get the team's answer on the Flash license.
- Measure SC-002 to SC-004 and SC-007 for each model, and SC-005 on a Mac.
