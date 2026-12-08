// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The Assistant's connection to a model server (specs/124 US1): which source is active, its
// address and key, the models it listed, the one picked, and what Nota learned about each
// model's tool support. Preferences ▸ Assistant and the panel's model picker both show this
// one object, so a pick in either shows in the other. Keys go to the system's secret store
// through IAssistantKeys; where there is none, a key lives for the session only.

using Nota.Application;

namespace Nota.Application.Assistant.Model;

/// <summary>Where a server's key is kept: the system's secret store, by "assistant/host:port".</summary>
public interface IAssistantKeys
{
    /// <summary>False when the system has no store: keys last for the session only.</summary>
    bool Persistent { get; }
    string? Read(string account);
    bool Write(string account, string key);
    bool Delete(string account);
}

public enum ConnectionState { Idle, Connecting, Connected, Failed }

public sealed class ModelConnection
{
    public delegate IChatModel ClientFactory(ModelSourceKind kind, Uri address, string? key);

    private readonly ISettingsService _settings;
    private readonly ClientFactory _factory;
    private readonly IAssistantKeys _keys;
    private readonly Dictionary<string, string> _sessionKeys = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ModelInfo> _described = new(StringComparer.Ordinal);
    private IReadOnlyList<ModelInfo> _models = [];
    // Bumped whenever the server (source, address, key) changes or what was learned is dropped,
    // so a description still in flight from the old server is not filed under the new one.
    private int _generation;
    private CancellationTokenSource? _connecting;

    public ModelConnection(ISettingsService settings, ClientFactory factory, IAssistantKeys keys)
    {
        _settings = settings;
        _factory = factory;
        _keys = keys;
    }

    /// <summary>Raised on the calling thread after anything here changed.</summary>
    public event Action? Changed;

    public ConnectionState State { get; private set; }
    /// <summary>The last connect's error, safe to show (never contains the key).</summary>
    public string? Error { get; private set; }
    public ModelServerError? ErrorKind { get; private set; }
    /// <summary>The models the server listed on the last successful connect.</summary>
    public IReadOnlyList<ModelInfo> Models => _models;
    public bool KeysPersistent => _keys.Persistent;

    private Settings S => _settings.Current;

    public ModelSourceKind Source => S.AssistantSource;

    /// <summary>Whether answers can come from a model at all (a server source with a model picked).</summary>
    public bool HasModel => Source is ModelSourceKind.Ollama or ModelSourceKind.OpenAiCompatible && ActiveModel is not null && BaseUri is not null;

    public void SetSource(ModelSourceKind kind)
    {
        if (S.AssistantSource == kind) return;
        S.AssistantSource = kind;
        _settings.Save();
        ResetList();
    }

    /// <summary>The address as typed for the current source.</summary>
    public string Address => Source switch
    {
        ModelSourceKind.Ollama => S.AssistantOllamaAddress,
        ModelSourceKind.OpenAiCompatible => S.AssistantOpenAiAddress,
        _ => "",
    };

    public Uri? BaseUri => ModelAddress.Normalize(Address, Source);

    public void SetAddress(string text)
    {
        text = text.Trim();
        if (text == Address) return;
        if (Source == ModelSourceKind.Ollama) S.AssistantOllamaAddress = text;
        else if (Source == ModelSourceKind.OpenAiCompatible) S.AssistantOpenAiAddress = text;
        else return;
        _settings.Save();
        ResetList();
    }

    /// <summary>The model picked for the current source, or null.</summary>
    public string? ActiveModel => S.AssistantModels.TryGetValue(Source.ToString(), out var m) && m.Length > 0 ? m : null;

    public void SelectModel(string? model)
    {
        var key = Source.ToString();
        if (string.IsNullOrWhiteSpace(model)) S.AssistantModels.Remove(key);
        else S.AssistantModels[key] = model.Trim();
        _settings.Save();
        Changed?.Invoke();
    }

    // ---- key --------------------------------------------------------------------------------

    private static string Account(Uri address) => "assistant/" + RemoteHost.HostKey(address);

    /// <summary>The key stored for the current address, or null. Reads the secret store: call off the UI thread.</summary>
    public string? Key
    {
        get
        {
            if (BaseUri is not { } uri) return null;
            var account = Account(uri);
            return _sessionKeys.TryGetValue(account, out var k) ? k : _keys.Read(account);
        }
    }

    /// <summary>The key's last four characters for "••••abcd", or null when there is none.</summary>
    public static string? Hint(string? key) => string.IsNullOrEmpty(key) ? null : key.Length <= 4 ? "••••" : "••••" + key[^4..];

    /// <summary>Saves the key for the current address; false when it could only be kept for this session.</summary>
    public bool SetKey(string? key)
    {
        if (BaseUri is not { } uri) return false;
        var account = Account(uri);
        if (string.IsNullOrEmpty(key))
        {
            _sessionKeys.Remove(account);
            _keys.Delete(account);
            ResetList();
            return true;
        }
        bool saved = _keys.Persistent && _keys.Write(account, key);
        if (saved) _sessionKeys.Remove(account);
        else _sessionKeys[account] = key;
        ResetList();
        return saved;
    }

    // ---- remote confirmation (FR-006) ---------------------------------------------------------

    /// <summary>True when the address isn't on this computer and the user hasn't agreed to it yet.</summary>
    public bool NeedsRemoteConfirmation(Uri address) =>
        !RemoteHost.IsOnThisComputer(address) && !S.AssistantConfirmedHosts.Contains(RemoteHost.HostKey(address));

    public void ConfirmRemote(Uri address)
    {
        var host = RemoteHost.HostKey(address);
        if (S.AssistantConfirmedHosts.Contains(host)) return;
        S.AssistantConfirmedHosts.Add(host);
        _settings.Save();
    }

    // ---- connect ----------------------------------------------------------------------------

    /// <summary>A client for the current source and address, or null for Search only / no address.</summary>
    public IChatModel? CreateClient()
    {
        if (Source is not (ModelSourceKind.Ollama or ModelSourceKind.OpenAiCompatible) || BaseUri is not { } uri) return null;
        return _factory(Source, uri, Key);
    }

    /// <summary>Lists the server's models. Refresh also forgets what was learned about tool support.
    /// Runs the network calls off the calling thread; raises Changed on it.</summary>
    public async Task<bool> ConnectAsync(bool refresh = false, CancellationToken ct = default)
    {
        _connecting?.Cancel();
        var cts = _connecting = CancellationTokenSource.CreateLinkedTokenSource(ct);
        State = ConnectionState.Connecting;
        Error = null; ErrorKind = null;
        Changed?.Invoke();
        if (refresh) ForgetToolSupport();

        IReadOnlyList<ModelInfo>? list = null;
        try
        {
            if (Address.Length == 0 || BaseUri is null)
                throw new ModelServerException(ModelServerError.Unreachable, "Type the server's address first.");
            list = await Task.Run(async () =>
            {
                var client = CreateClient() ?? throw new ModelServerException(ModelServerError.Unreachable, "No server for this source.");
                try { return await client.ListModelsAsync(cts.Token).ConfigureAwait(false); }
                finally { (client as IDisposable)?.Dispose(); }
            }, cts.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            return false;   // superseded or cancelled: the newer call reports
        }
        catch (ModelServerException e)
        {
            Error = e.Message; ErrorKind = e.Kind;
        }
        if (!ReferenceEquals(cts, _connecting)) return false;
        _connecting = null;
        if (list is null)
        {
            _models = [];
            State = ConnectionState.Failed;
            Changed?.Invoke();
            return false;
        }
        _models = list.Select(WithLearnedTools).ToList();
        State = ConnectionState.Connected;
        Changed?.Invoke();
        return true;
    }

    /// <summary>Asks the server about one model (context length, tool support) and remembers it.</summary>
    public async Task<ModelInfo?> DescribeAsync(string model, CancellationToken ct = default)
    {
        if (_described.TryGetValue(model, out var known)) return known;
        int generation = _generation;
        try
        {
            var info = await Task.Run(async () =>
            {
                var client = CreateClient();
                if (client is null) return null;
                try { return await client.DescribeAsync(model, ct).ConfigureAwait(false); }
                finally { (client as IDisposable)?.Dispose(); }
            }, ct).ConfigureAwait(true);
            if (info is null || generation != _generation) return null;
            var listed = _models.FirstOrDefault(m => m.Id == model);
            info = WithLearnedTools(Merge(listed, info));
            _described[model] = info;
            _models = _models.Select(m => m.Id == model ? info : m).ToList();
            Changed?.Invoke();
            return info;
        }
        catch (ModelServerException) { return null; }
    }

    private static ModelInfo Merge(ModelInfo? listed, ModelInfo described) => listed is null ? described : listed with
    {
        Family = described.Family ?? listed.Family,
        Parameters = described.Parameters ?? listed.Parameters,
        Quantization = described.Quantization ?? listed.Quantization,
        ContextLength = described.ContextLength ?? listed.ContextLength,
        Tools = described.Tools != ToolSupport.Unknown ? described.Tools : listed.Tools,
    };

    // ---- tool support (R2) ------------------------------------------------------------------

    private string ToolKey(string model) => (BaseUri?.ToString() ?? "") + "|" + model;

    /// <summary>What Nota knows about a model's tool support: the server's word, else what it learned.</summary>
    public ToolSupport ToolsFor(string model)
    {
        var m = _models.FirstOrDefault(x => x.Id == model);
        if (m is { Tools: not ToolSupport.Unknown }) return m.Tools;
        return S.AssistantToolSupport.TryGetValue(ToolKey(model), out var yes) ? (yes ? ToolSupport.Yes : ToolSupport.No) : ToolSupport.Unknown;
    }

    /// <summary>Remembers what a request taught about a model's tool support.</summary>
    public void LearnToolSupport(string model, bool canCallTools)
    {
        S.AssistantToolSupport[ToolKey(model)] = canCallTools;
        _settings.Save();
        _models = _models.Select(WithLearnedTools).ToList();
        Changed?.Invoke();
    }

    private ModelInfo WithLearnedTools(ModelInfo m) =>
        m.Tools != ToolSupport.Unknown ? m
        : S.AssistantToolSupport.TryGetValue(ToolKey(m.Id), out var yes) ? m with { Tools = yes ? ToolSupport.Yes : ToolSupport.No } : m;

    private void ForgetToolSupport()
    {
        var prefix = (BaseUri?.ToString() ?? "") + "|";
        foreach (var k in S.AssistantToolSupport.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList())
            S.AssistantToolSupport.Remove(k);
        _described.Clear();
        _generation++;
        _settings.Save();
    }

    private void ResetList()
    {
        _connecting?.Cancel();
        _connecting = null;
        _models = [];
        _described.Clear();
        _generation++;
        State = ConnectionState.Idle;
        Error = null; ErrorKind = null;
        Changed?.Invoke();
    }
}
