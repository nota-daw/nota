// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application;
using Nota.Application.Samples;
using Nota.Engine;
using Nota.Presentation;

namespace Nota.Tests.Browser;

internal sealed class BrowserFixture : IDisposable
{
    public ControlledSampleIndex Index { get; } = new();
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("nota-similar-");
    public string FilePath => Path.Combine(_folder.FullName, "source.wav");
    public BrowserViewModel Model { get; }

    public string FolderPath => _folder.FullName;

    public BrowserFixture()
    {
        File.WriteAllBytes(FilePath, []);
        var library = new EmptyLibrary(_folder.FullName);
        Model = new BrowserViewModel(library, library, library, settings: library, sampleIndex: Index);
    }

    public static BrowserItem Sample(string path) => new() { Kind = BrowserItemKind.Sample, Path = path, Name = Path.GetFileName(path) };

    public void Dispose()
    {
        Model.Dispose();
        Index.Dispose();
        _folder.Delete(true);
    }

    private sealed class EmptyLibrary(string folder) : IPluginCatalog, IPresetLibrary, IFactoryPresets, ISettingsService
    {
        public Settings Current { get; } = new();
        public void Save() { }
        public event Action? Changed { add { } remove { } }
        public string ResolvedSamplesFolder() => folder;
        public string ResolvedProjectsFolder() => folder;
        public string PresetsFolder() => folder;
        public IReadOnlyList<PluginFormat> Formats => [];
        public int Count => 0;
        public PluginEntry? Entry(int index) => null;
        public string? Id(int index) => null;
        public int IndexOfId(string identifier) => -1;
        public IReadOnlyList<PresetInfo> List(string folder) => [];
        public IReadOnlyList<FactoryPresetInfo> All() => [];
        public string Apply(TrackCollection tracks, EditHistory history, SampleProvenance samples, string id, Track? targetTrack = null) => throw new NotSupportedException();
        public string ApplyInPlace(Track track, EditHistory history, SampleProvenance samples, string id, int deviceIndex) => throw new NotSupportedException();
        public string ApplyMosaicInPlace(Track track, string id) => throw new NotSupportedException();
        public string ResetMosaic(Track track) => throw new NotSupportedException();
        public string ApplyRackInstrumentInPlace(ChainInstrument instrument, EditHistory history, SampleProvenance samples, string id, Action<ChainInstrument>? onReplaced = null) => throw new NotSupportedException();
        public string ApplyRackMidiInPlace(DeviceEditTarget target, string id) => throw new NotSupportedException();
        public string ApplyRackEffectInPlace(DeviceEditTarget target, string id) => throw new NotSupportedException();
        public string ResetInPlace(Track track, EditHistory history, SampleProvenance samples, int deviceIndex, bool midiEffect) => throw new NotSupportedException();
    }
}
