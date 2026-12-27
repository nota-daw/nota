// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application;
using Nota.Application.Generation;
using Nota.Application.Localization;

namespace Nota.Infrastructure;

/// <summary>The models behind Generate audio (specs/152 research R2, R3) and the programs they run
/// in. The weights come from the converters' Hugging Face pages, pinned to a revision; the programs
/// are built by .github/workflows/generators.yml, because their projects publish none.</summary>
public static class GeneratorCatalog
{
    public const string FlashDit = "ACE-Music-V1-Flash-dit-Q8_0.gguf", FlashDecoder = "ACE-Music-V1-Flash-decoder-F32.gguf";
    public const string AceLm = "acestep-5Hz-lm-1.7B-Q8_0.gguf", AceDit = "acestep-v15-sft-Q8_0.gguf";
    /// <summary>Bump when the license of ACE Music V1 Flash changes, with Generation/flash-terms.txt.</summary>
    public const string FlashTermsVersion = "2026-12-12";

    private const string FlashBase = "https://huggingface.co/Serveurperso/ACE-Music-V1-Flash-GGUF/resolve/ecafd84bdfeb3335ef97736c56b1cd21bada8000/";
    private const string AceBase = "https://huggingface.co/Serveurperso/ACE-Step-1.5-GGUF/resolve/666ac70204440867d8c01ba4b119cc79c95b370a/";
    private const string Programs = "https://github.com/nota-daw/nota-models/releases/download/generators-1/";

    // Size and sha256 of the archives, by program and platform. A platform without a row has no build.
    private static readonly Dictionary<string, (long Size, long Unpacked, string Sha)> Builds = new()
    {
        ["am-server-osx-arm64"] = (2685984, 9290172, "10297e9c456c19555af2212648466daef5fceadac524816b5fe66604ce5cf460"),
        ["am-server-linux-x64"] = (20757293, 64134532, "f553b4377f71c80d82faea7c3c02405dee21eca028ca31c73690a6d91ec42262"),
        ["am-server-win-x64"] = (15960511, 52910121, "dc8bdb4284d561def5e101b96ea3890a80142022163c5630acd519428f325158"),
        ["ace-server-osx-arm64"] = (2665951, 9258203, "b452f00c245d943a0bdfaf5870b18f519c494b6758719c2079ed81a2c0610945"),
        ["ace-server-linux-x64"] = (20738635, 64084995, "0434a9d9c7426db0593bbd1e9b6b44b0001a491b2c80391b0323d64a207c009b"),
        ["ace-server-win-x64"] = (15920271, 52808232, "268d1f7a582f52759c9084ae8475578e6965b2644fa724def495ab0a7e4f8c56"),
    };

    public static readonly IReadOnlyList<GeneratorModel> Models =
    [
        new(AiModels.Flash, "ACE Music V1 Flash", Loc.T("generate.model.flash_about"), Loc.T("generate.model.flash_needs"), FlashTermsVersion,
            "en zh ja ko es pt fr de ru it th vi id sv pl ms uk ro tl hu tr da cs hi nl sr af bg no el".Split(' ')),
        new(AiModels.AceStep, "ACE-Step 1.5", Loc.T("generate.model.ace_step_about"), Loc.T("generate.model.ace_step_needs"), null,
            "en zh ja ko es pt fr de ru it ar az bg bn ca cs da el fa fi he hi hr ht hu id is la lt ms ne nl no pa pl ro sa sk sr sv sw ta te th tl tr uk ur vi yue".Split(' ')),
    ];

    /// <summary>The catalog entries for a platform.</summary>
    public static IReadOnlyList<CatalogModel> For(string rid) =>
    [
        Entry(AiModels.Flash, "ACE Music", Loc.T("generate.model.flash_license"), "https://huggingface.co/ACE-Music/ACE-Music-V1-Flash", FlashBase, "am-server", rid,
            ("ACE-Music-V1-Flash-lm-Q8_0.gguf", 2088167040, "1d8fedee9a141795eabfea791eddfc0d6dead336fa368bc1a4a62ccdbe9de437"),
            (FlashDit, 3195109792, "aee4b1d7563513e9a8486324fcfbcd0dcae105fa698b9fcbfad76fc7061c6f67"),
            (FlashDecoder, 724339840, "1cf44fe9b25ac5c0e077fabd1a98318120237b4c59566a4c83d34cc71a700a05")),
        Entry(AiModels.AceStep, "ACE Studio, StepFun", "MIT", "https://github.com/ace-step/ACE-Step-1.5", AceBase, "ace-server", rid,
            (AceDit, 2549527936, "17f1984e48aaab27b3eb8ccbf0b754a6656e677884c60ea7003845cfc0059b70"),
            (AceLm, 1975837568, "726f99a82f050b32ebc5c5e36acaa9d7acd06bfe5e579a62b00e0d0d6d0b7ec6"),
            ("Qwen3-Embedding-0.6B-Q8_0.gguf", 784144960, "972f23255e46adfe744a0eb9a0039f3c63988f65753b0968d776e8b27168c321"),
            ("vae-BF16.gguf", 337420928, "0599862ac5d15cd308e1d2e368373aea6c02e25ebd1737ad4a4562a0901b0ef8")),
    ];

    private static CatalogModel Entry(string id, string author, string license, string source, string from, string program, string rid,
                                      params (string Name, long Size, string Sha)[] files)
    {
        var info = Models.First(m => m.Id == id);
        long size = files.Sum(f => f.Size);
        return new CatalogModel(
            new StoreModel(id, info.Name, Loc.T("generate.title"), info.About, author, license, source, size, size),
            new ModelAsset(from + files[0].Name, files[0].Sha, files[0].Size, "file", [], files[0].Name,
                files.Skip(1).Select(f => new ModelFile(from + f.Name, f.Sha, f.Size, f.Name)).ToList()),
            new ModelProgram(program, Program(program, rid)));
    }

    /// <summary>The program for a platform, or null when there is no build for it.</summary>
    public static CatalogModel? Program(string name, string rid)
    {
        if (!Builds.TryGetValue($"{name}-{rid}", out var b)) return null;
        string exe = rid.StartsWith("win", StringComparison.Ordinal) ? name + ".exe" : name;
        return new CatalogModel(new StoreModel(name, name, Loc.T("generate.title"), "", "Serveurperso", "MIT", "https://github.com/ServeurpersoCom", b.Size, b.Unpacked),
            new ModelAsset($"{Programs}{name}-{rid}.zip", b.Sha, b.Size, "zip", [], exe));
    }
}
