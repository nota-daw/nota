// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Collections.Specialized;
using System.ComponentModel;
using Nota.Presentation;
using Xunit;

namespace Nota.UnitTests.Areas;

/// <summary>A list whose contents are swapped at once.</summary>
public sealed class PrimitivesTests
{
    [Fact]
    public void ASwapIsOneNotification()
    {
        var list = new BulkObservableCollection<int> { 1, 2 };
        var told = new List<NotifyCollectionChangedAction>();
        var properties = new List<string?>();
        list.CollectionChanged += (_, e) => told.Add(e.Action);
        ((INotifyPropertyChanged)list).PropertyChanged += (_, e) => properties.Add(e.PropertyName);
        list.ReplaceAll([3, 4, 5]);
        Assert.Equal([3, 4, 5], list);
        Assert.Equal([NotifyCollectionChangedAction.Reset], told);
        Assert.Equal(["Count", "Item[]"], properties);
    }

    [Fact]
    public void AListCanBeSwappedForAPartOfItself()
    {
        var list = new BulkObservableCollection<int> { 1, 2, 3 };
        list.ReplaceAll(list.Where(i => i > 1));
        Assert.Equal([2, 3], list);
    }

    [Fact]
    public void AListWhoseSourceFailsStaysAsItWas()
    {
        var list = new BulkObservableCollection<int> { 1, 2 };
        Assert.Throws<DivideByZeroException>(() => list.ReplaceAll(new[] { 1, 0 }.Select(i => 1 / i)));
        Assert.Equal([1, 2], list);
    }

    [Fact]
    public void ASwapFromInsideItsOwnNotificationIsRefused()
    {
        var list = new BulkObservableCollection<int> { 1 };
        list.CollectionChanged += (_, _) => { };
        list.CollectionChanged += (_, _) => list.ReplaceAll([9]);
        Assert.Throws<InvalidOperationException>(() => list.ReplaceAll([2]));
    }
}
