// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Presentation.Devices;

/// <summary>The refresh callbacks of one device card, for as long as that card is shown. Once
/// retired it runs nothing and accepts nothing, so a late callback from a replaced card cannot
/// join the cards that took its place.</summary>
public sealed class CardRefresh
{
    private readonly List<Action> _device = [], _parameters = [], _followers = [];
    private readonly Action<CardRefresh>? _joined;
    private Action? _visual;
    private bool _listed;

    public CardRefresh() { }
    internal CardRefresh(Action<CardRefresh> joined) => _joined = joined;

    public bool IsRetired { get; private set; }

    /// <summary>Meters, device knobs and header readouts.</summary>
    public void Add(Action refresh) => Register(_device, refresh);

    /// <summary>Rack parameters, which also run as soon as a macro moves.</summary>
    public void AddParameter(Action refresh) => Register(_parameters, refresh);

    /// <summary>Instrument knobs that follow automation, after the graphs.</summary>
    public void AddFollower(Action refresh) => Register(_followers, refresh);

    /// <summary>The instrument's graphs: one callback, the last one set.</summary>
    public void SetVisual(Action? refresh)
    {
        if (IsRetired) return;
        _visual = refresh;
        Join();
    }

    /// <summary>Runs every callback once.</summary>
    public void Tick()
    {
        RunDevice();
        RunParameters();
        RunVisual();
        RunFollowers();
    }

    public void Retire()
    {
        IsRetired = true;
        _device.Clear();
        _parameters.Clear();
        _followers.Clear();
        _visual = null;
    }

    internal void RunDevice() => Run(_device);
    internal void RunParameters() => Run(_parameters);
    internal void RunVisual() => _visual?.Invoke();
    internal void RunFollowers() => Run(_followers);

    private void Register(List<Action> phase, Action refresh)
    {
        if (IsRetired) return;
        phase.Add(refresh);
        Join();
    }

    private void Join()
    {
        if (_listed) return;
        _listed = true;
        _joined?.Invoke(this);
    }

    // By index: a callback may add another (a page built on demand) or retire the card.
    private static void Run(List<Action> phase)
    {
        for (int i = 0; i < phase.Count; i++) phase[i]();
    }
}

/// <summary>The cards one view shows together. Replacing them ends every card's callbacks.</summary>
public sealed class CardRefreshHost
{
    private List<CardRefresh> _cards = [];

    /// <summary>A new card's callbacks. It joins the tick with its first registration.</summary>
    public CardRefresh Open()
    {
        var cards = _cards;
        return new CardRefresh(cards.Add);
    }

    /// <summary>Retires every card opened so far.</summary>
    public void Clear()
    {
        var cards = _cards;
        _cards = [];
        foreach (var card in cards) card.Retire();
    }

    /// <summary>Refreshes each shown card once: device controls of every card first, then rack
    /// parameters, graphs and followers. A callback may replace the cards; the new ones, just
    /// built from current values, start on the next tick.</summary>
    public void Tick()
    {
        var cards = _cards;
        for (int i = 0; i < cards.Count; i++) cards[i].RunDevice();
        for (int i = 0; i < cards.Count; i++) cards[i].RunParameters();
        for (int i = 0; i < cards.Count; i++) cards[i].RunVisual();
        for (int i = 0; i < cards.Count; i++) cards[i].RunFollowers();
    }

    /// <summary>Runs only the rack parameters: a macro moved and its targets follow now.</summary>
    public void SyncParameters()
    {
        var cards = _cards;
        for (int i = 0; i < cards.Count; i++) cards[i].RunParameters();
    }
}
