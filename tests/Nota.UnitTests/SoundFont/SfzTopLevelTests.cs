// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Which SFZ files in a SoundFont folder are instruments: a file another one #includes is a
// fragment, and only the file the include reaches — not every file with that name.

using Nota.Application.Mosaic;
using Xunit;

namespace Nota.UnitTests.SoundFont;

public class SfzTopLevelTests
{
    private static string Folder(string name)
    {
        string root = Path.Combine(Path.GetTempPath(), "nota-sfz-toplevel", name);
        if (Directory.Exists(root)) Directory.Delete(root, true);
        Directory.CreateDirectory(root);
        return root;
    }

    private static void Write(string root, string rel, string text)
    {
        string path = Path.Combine(root, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private static string[] Names(string root) =>
        SfzImporter.TopLevel(root).Select(f => Path.GetRelativePath(root, f).Replace('\\', '/')).ToArray();

    [Fact]
    public void AFragmentOfOneBankDoesNotHideAnotherBanksFileOfTheSameName()
    {
        string root = Folder("two-banks");
        Write(root, "Kit A/Main.sfz", "#include \"regions.sfz\"\n");
        Write(root, "Kit A/regions.sfz", "<region> sample=a.wav\n");
        Write(root, "Kit B/regions.sfz", "<region> sample=b.wav\n");
        Assert.Equal(["Kit A/Main.sfz", "Kit B/regions.sfz"], Names(root));
    }

    [Fact]
    public void IncludesFoundBesideTheTopFileOrTheIncludingFileAreFragments()
    {
        string root = Folder("nested");
        // keys.sfz names its own include from the top file's folder, as the loader resolves it.
        Write(root, "Piano/Piano.sfz", "#include \"map/keys.sfz\"\n");
        Write(root, "Piano/map/keys.sfz", "#include \"map/velocity.sfz\"\n#include \"pedal.sfz\"\n");
        Write(root, "Piano/map/velocity.sfz", "<region> sample=v.wav\n");
        Write(root, "Piano/map/pedal.sfz", "<region> sample=p.wav\n");
        Assert.Equal(["Piano/Piano.sfz"], Names(root));
    }

    [Fact]
    public void ASharedFragmentIsFollowedFromEveryTopFile()
    {
        string root = Folder("shared");
        // voice.sfz names keys.sfz from the top file's folder: each bank reaches its own.
        Write(root, "A/Main.sfz", "#include \"../shared/voice.sfz\"\n");
        Write(root, "B/Main.sfz", "#include \"../shared/voice.sfz\"\n");
        Write(root, "shared/voice.sfz", "#include \"keys.sfz\"\n");
        Write(root, "A/keys.sfz", "<region> sample=a.wav\n");
        Write(root, "B/keys.sfz", "<region> sample=b.wav\n");
        Assert.Equal(["A/Main.sfz", "B/Main.sfz"], Names(root));
    }

    [Fact]
    public void IncludesUseDefinesAndSkipComments()
    {
        string root = Folder("defines");
        Write(root, "Kit/Kit.sfz", "#define $DIR map\n#include \"$DIR/regions.sfz\"\n// #include \"other.sfz\"\n");
        Write(root, "Kit/map/regions.sfz", "<region> sample=r.wav\n");
        Write(root, "Kit/other.sfz", "<region> sample=o.wav\n");
        Assert.Equal(["Kit/Kit.sfz", "Kit/other.sfz"], Names(root));
    }
}
