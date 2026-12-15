// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Presentation.Shell;
using Xunit;

namespace Nota.UnitTests.Areas;

/// <summary>B1–B2 (#1247, 012): the main window's one disposal path for what it attached to
/// longer-lived services. The window itself is checked headlessly in
/// <c>--detail-selection</c>.</summary>
public class BindingsTests
{
    private sealed class Source
    {
        public event Action? Changed;
        public Func<int>? Callback { get; set; }
        public void Raise() => Changed?.Invoke();
        public int Listeners => Changed?.GetInvocationList().Length ?? 0;
    }

    [Fact]
    public void B1_OneBindingGivesOneResponsePerEvent()
    {
        var source = new Source();
        using var bindings = new BindingSet();
        int calls = 0;
        bindings.On<Action>(() => calls++, h => source.Changed += h, h => source.Changed -= h);
        source.Raise();
        source.Raise();
        Assert.Equal(2, calls);
        Assert.Equal(1, source.Listeners);
    }

    [Fact]
    public void B2_DisposeReleasesEveryHandlerOnce()
    {
        var source = new Source();
        var bindings = new BindingSet();
        int calls = 0;
        bindings.On<Action>(() => calls++, h => source.Changed += h, h => source.Changed -= h);
        bindings.On<Action>(() => calls += 10, h => source.Changed += h, h => source.Changed -= h);
        Assert.Equal(2, bindings.Count);
        bindings.Dispose();
        bindings.Dispose();
        source.Raise();
        Assert.Equal(0, calls);
        Assert.Equal(0, source.Listeners);
        Assert.Equal(0, bindings.Count);
        Assert.True(bindings.IsDisposed);
    }

    [Fact]
    public void B2_DisposeLeavesOtherListenersAlone()
    {
        var source = new Source();
        int others = 0;
        source.Changed += () => others++;
        var bindings = new BindingSet();
        bindings.On<Action>(() => { }, h => source.Changed += h, h => source.Changed -= h);
        bindings.Dispose();
        source.Raise();
        Assert.Equal(1, others);
        Assert.Equal(1, source.Listeners);
    }

    [Fact]
    public void B2_ReleasesRunNewestFirst()
    {
        var order = new List<int>();
        var bindings = new BindingSet();
        for (int i = 1; i <= 3; i++)
        {
            int n = i;
            bindings.On<Action>(() => { }, _ => { }, _ => order.Add(n));
        }
        bindings.Dispose();
        Assert.Equal([3, 2, 1], order);
    }

    [Fact]
    public void B2_ACallbackSlotIsClearedOnlyWhileItHoldsOurs()
    {
        var mine = new Source();
        var replaced = new Source();
        var bindings = new BindingSet();
        Func<int> ours = () => 1;
        bindings.Set(ours, () => mine.Callback!, v => mine.Callback = v, null!);
        bindings.Set(ours, () => replaced.Callback!, v => replaced.Callback = v, null!);
        Func<int> theirs = () => 2;
        replaced.Callback = theirs;
        bindings.Dispose();
        Assert.Null(mine.Callback);
        Assert.Same(theirs, replaced.Callback);
    }

    [Fact]
    public void B2_ASlotCanFallBackToADefault()
    {
        var source = new Source();
        Func<int> fallback = () => 4;
        var bindings = new BindingSet();
        bindings.Set<Func<int>>(() => 7, () => source.Callback!, v => source.Callback = v, fallback);
        Assert.Equal(7, source.Callback!());
        bindings.Dispose();
        Assert.Same(fallback, source.Callback);
    }

    [Fact]
    public void B2_NothingBindsAfterDispose()
    {
        var source = new Source();
        var bindings = new BindingSet();
        bindings.Dispose();
        bindings.On<Action>(() => { }, h => source.Changed += h, h => source.Changed -= h);
        bindings.Set<Func<int>>(() => 7, () => source.Callback!, v => source.Callback = v, null!);
        Assert.Equal(0, source.Listeners);
        Assert.Null(source.Callback);
        Assert.Equal(0, bindings.Count);
    }
}
