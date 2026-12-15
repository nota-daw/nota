// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Collections.Concurrent;
using Nota.Application;
using Nota.Application.Samples;

namespace Nota.Tests.Browser;

internal sealed class ControlledSampleIndex : ISampleIndex, IDisposable
{
    internal static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    private readonly ConcurrentDictionary<string, Request> _requests = new();

    internal sealed class Request
    {
        internal readonly TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource<IReadOnlyList<SimilarSample>> Result =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Finish(string? hit = null) => Result.SetResult(hit == null ? [] :
            [new SimilarSample(new SampleInfo(hit, 1, SampleKind.OneShot, default, 0, default, null, default, []), 0)]);
        public void Fail() => Result.SetException(new IOException("Index unavailable"));
    }

    public Request Expect(string path)
    {
        var request = new Request();
        if (!_requests.TryAdd(path, request)) throw new InvalidOperationException(path);
        return request;
    }

    public IReadOnlyList<SimilarSample> Similar(string path, int count)
    {
        if (!_requests.TryRemove(path, out var request)) throw new InvalidOperationException(path);
        _running.Add(request);
        request.Started.SetResult();
        return request.Result.Task.WaitAsync(Timeout).GetAwaiter().GetResult();
    }

    private readonly ConcurrentBag<Request> _running = new();

    public void Dispose()
    {
        foreach (var request in _requests.Values.Concat(_running)) request.Result.TrySetCanceled();
    }

    public SampleInfo? Get(string path) => null;
    public SampleInfo? GetOrAnalyze(string path) => throw new NotSupportedException();
    public SampleInfo Store(string path, SampleAnalysis analysis) => throw new NotSupportedException();
    public void Watch(IReadOnlyList<string> roots) { }
    public void Prioritize(string folder) => throw new NotSupportedException();
    public (int Done, int Total) Progress => default;
    public event Action? Changed { add { } remove { } }
    public IReadOnlyList<SampleInfo> Search(SampleFilter filter, string? text, int limit) => throw new NotSupportedException();
}
