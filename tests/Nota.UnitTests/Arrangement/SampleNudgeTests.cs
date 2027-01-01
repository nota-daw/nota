// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Editing;
using Nota.Application.Input;
using Xunit;

namespace Nota.UnitTests.Arrangement;

// Nudging clips by whole samples (#339, specs/165). The smoke test checks the rendered sound.
public sealed class SampleNudgeTests
{
    private const double Rate = 48000;

    // 120 bpm up to beat 4, then 60 bpm.
    private static double Seconds(double beat) => beat <= 4 ? beat / 2 : 2 + (beat - 4);
    private static double Beats(double seconds) => seconds <= 2 ? seconds * 2 : 4 + (seconds - 2);
    private static double Step(double start, int dir, int samples, double rate = Rate)
        => ArrangementMoves.SampleStep(start, dir, samples, rate, Seconds, Beats);

    [Theory]
    [InlineData(2, 1, 1, 2)]
    [InlineData(2, -1, 10, 20)]
    [InlineData(6, 1, 10, 10)]
    [InlineData(4, 1, 10, 10)]    // right of the tempo change
    [InlineData(4, -1, 10, 20)]   // left of it
    public void AStepFollowsTheTempoAtTheClip(double start, int dir, int samples, double beatsTimesRate)
        => Assert.Equal(beatsTimesRate / Rate, Step(start, dir, samples), 12);

    [Fact]
    public void ANudgeLeftStopsAtTheSongStart()
    {
        double start = 4 / Rate;   // two samples in
        Assert.Equal(-start, ArrangementMoves.NudgeDelta(start, Step(start, -1, 10), -1));
        Assert.Equal(0, Step(0, -1, 1));
    }

    [Theory]
    [InlineData(0, 1, Rate)]
    [InlineData(1, 0, Rate)]
    [InlineData(1, 1, 0)]
    public void NothingToMoveByIsNoStep(int samples, int dir, double rate) => Assert.Equal(0, Step(2, dir, samples, rate));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ItsKeysAreFree(bool mac)
    {
        var actions = KeyActionCatalog.Create(mac);
        foreach (string id in new[] { "arr.nudge10SamplesLeft", "arr.nudge10SamplesRight", "arr.nudgeSampleLeft", "arr.nudgeSampleRight" })
        {
            var key = actions.Single(a => a.Id == id).DefaultPrimary;
            Assert.NotNull(key);
            Assert.Null(ReservedKeys.Reason(key.Value, mac ? KeyPlatform.Mac : KeyPlatform.Windows));
            Assert.Single(actions, a => a.DefaultPrimary == key || a.DefaultAlternative == key);
        }
    }
}
