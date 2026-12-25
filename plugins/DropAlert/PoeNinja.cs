using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Poe2Overlay.Core.Plugins;

namespace DropAlert;

/// <summary>Values in Exalted Orbs: by name for stackable items, by unique name and base type for uniques.</summary>
internal sealed record PriceBook(
    IReadOnlyDictionary<string, double> Items,
    IReadOnlyDictionary<string, double> Uniques,
    double ChaosInEx,
    double DivineInEx)
{
    public static readonly PriceBook Empty = new(new Dictionary<string, double>(), new Dictionary<string, double>(), 0, 0);

    public static string UniqueKey(string name, string baseType) => $"{name}|{baseType}".ToLowerInvariant();

    public string Format(double ex)
    {
        var (value, unit) = DivineInEx > 0 && ex >= DivineInEx ? (ex / DivineInEx, "d")
            : ChaosInEx > 0 && ex >= ChaosInEx ? (ex / ChaosInEx, "c")
            : (ex, "ex");
        return value.ToString(value >= 10 ? "0" : value >= 1 ? "0.#" : "0.##", CultureInfo.InvariantCulture) + unit;
    }

    /// <summary>Reads "24ex", "24c", "24d" or "24div" as Exalted Orbs; false when the text or the rate is not usable.</summary>
    public bool TryParse(string text, out double ex)
    {
        ex = 0;
        text = text.Trim().ToLowerInvariant();
        var split = 0;
        while (split < text.Length && (char.IsDigit(text[split]) || text[split] == '.')) split++;
        if (!double.TryParse(text[..split], NumberStyles.Float, CultureInfo.InvariantCulture, out var number)) return false;
        var rate = text[split..].Trim() switch { "ex" => 1.0, "c" => ChaosInEx, "d" or "div" => DivineInEx, _ => 0.0 };
        ex = number * rate;
        return rate > 0;
    }
}

/// <summary>
/// Downloads poe.ninja's economy data within its rules (https://poe.ninja/docs/api): one request at a time, spaced out,
/// each category at most hourly, cached on disk, with conditional requests. Every request is logged. A refusal stops
/// all requests for a while and slows later ones.
/// </summary>
internal sealed class PoeNinjaClient : IDisposable
{
    private const string Root = "https://poe.ninja/poe2/api/economy/";
    private const string LogFile = "poeninja.log";
    private const string StateFile = "state.json";
    private const int MaxPerHour = 40;
    private static readonly TimeSpan Refresh = TimeSpan.FromHours(1);

    private static readonly string[] Stackables =
    {
        "Currency", "Fragments", "Abyss", "UncutGems", "LineageSupportGems", "Essences", "SoulCores", "Idols", "Runes",
        "Ritual", "Expedition", "Delirium", "Breach", "Verisium", "Forgemarks",
    };
    private static readonly string[] UniqueTypes =
    {
        "UniqueWeapons", "UniqueArmours", "UniqueAccessories", "UniqueFlasks", "UniqueCharms", "UniqueJewels",
        "UniqueSanctumRelics", "UniqueTablets",
    };

    // Kept on disk, so restarting the Host neither repeats requests nor forgets a block.
    private sealed class Entry
    {
        public DateTime NextUtc { get; set; }
        public string? ETag { get; set; }
    }

    private sealed class State
    {
        public Dictionary<string, Entry> Urls { get; set; } = new();
        public List<DateTime> Sent { get; set; } = new();
        public DateTime BlockedUntilUtc { get; set; }
        public int Refusals { get; set; }
        public int SpacingSeconds { get; set; } = 5;
    }

    private readonly PluginStorage _storage;
    private readonly Action<string> _log;
    private readonly HttpClient _http = new(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All })
    {
        Timeout = TimeSpan.FromSeconds(20),
    };
    private readonly CancellationTokenSource _stop = new();
    private readonly State _state;
    private volatile string _wantedLeague = "", _contact = "";
    private long _lastUsed;
    private string _builtFor = "";

    public PriceBook Prices { get; private set; } = PriceBook.Empty;
    public string Status { get; private set; } = "Starting.";

    public PoeNinjaClient(PluginStorage storage, Action<string> log)
    {
        _storage = storage;
        _log = log;
        try { _state = storage.ReadJson<State>(StateFile) ?? new State(); }
        catch { _state = new State(); }
        _ = Task.Run(Run);
    }

    /// <summary>Call every tick. Nothing is requested once these calls stop.</summary>
    public void Use(string league, string contact)
    {
        _wantedLeague = league.Trim();
        _contact = contact.Trim();
        Interlocked.Exchange(ref _lastUsed, Environment.TickCount64);
    }

    public void Dispose() => _stop.Cancel();

    private async Task Run()
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                if (Environment.TickCount64 - Interlocked.Read(ref _lastUsed) < 5000) await Step();
                await Task.Delay(1000, _stop.Token);
            }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                Note($"error: {ex.Message}");
                Status = $"Price error: {ex.Message}";
                try { await Task.Delay(60_000, _stop.Token); } catch (OperationCanceledException) { return; }
            }
        }
    }

    // Does at most one request, then rebuilds the price book from the cached files when something changed.
    private async Task Step()
    {
        var now = DateTime.UtcNow;
        var leagues = Leagues();
        var league = leagues.FirstOrDefault(l => l.Equals(_wantedLeague, StringComparison.OrdinalIgnoreCase))
            ?? leagues.FirstOrDefault() ?? "";
        if (league != _builtFor) Build(league);

        if (now < _state.BlockedUntilUtc)
        {
            Status = $"poe.ninja refused requests; waiting until {_state.BlockedUntilUtc.ToLocalTime():HH:mm}.";
            return;
        }
        _state.Sent.RemoveAll(t => now - t > TimeSpan.FromHours(1));
        if (_state.Sent.Count >= MaxPerHour) return;
        if (_state.Sent.Count > 0 && now - _state.Sent[^1] < TimeSpan.FromSeconds(_state.SpacingSeconds)) return;

        var wanted = new List<(string Url, string File)> { (Root + "leagues", "leagues.json") };
        if (league.Length > 0)
        {
            var query = "?league=" + Uri.EscapeDataString(league) + "&type=";
            wanted.AddRange(Stackables.Select(t => (Root + "exchange/current/overview" + query + t, FileFor(league, t))));
            wanted.AddRange(UniqueTypes.Select(t => (Root + "stash/current/item/overview" + query + t, FileFor(league, t))));
        }

        var due = wanted.FirstOrDefault(w => !_state.Urls.TryGetValue(w.Url, out var e) || now >= e.NextUtc);
        if (due.Url is null) return;
        if (await Fetch(due.Url, due.File)) Build(league);
    }

    private async Task<bool> Fetch(string url, string file)
    {
        if (!_state.Urls.TryGetValue(url, out var entry)) _state.Urls[url] = entry = new Entry();

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.TryAddWithoutValidation("User-Agent", $"Poe2Overlay-DropAlert/1.0 (contact: {_contact})");
        if (entry.ETag is not null && _storage.Exists(file)) request.Headers.TryAddWithoutValidation("If-None-Match", entry.ETag);

        var sent = DateTime.UtcNow;
        _state.Sent.Add(sent);
        entry.NextUtc = sent + TimeSpan.FromMinutes(10); // in case this attempt fails
        Save();

        HttpResponseMessage response;
        try { response = await _http.SendAsync(request, _stop.Token); }
        catch (Exception ex) when (!_stop.IsCancellationRequested)
        {
            Note($"failed {url}: {ex.Message}; {Counts()}");
            Status = "Could not reach poe.ninja; trying again later.";
            return false;
        }

        using (response)
        {
            var code = (int)response.StatusCode;
            Note($"{code} {url} in {(DateTime.UtcNow - sent).TotalMilliseconds:0} ms; {Counts()}");

            if (code is 403 or 429 or 503)
            {
                var body = await response.Content.ReadAsStringAsync(_stop.Token);
                _state.Refusals++;
                var minutes = Math.Min(5 * Math.Pow(2, _state.Refusals - 1), 240);
                var wait = TimeSpan.FromMinutes(minutes);
                var after = RetryAfter(response.Headers);
                if (after > wait) wait = after;
                _state.BlockedUntilUtc = DateTime.UtcNow + wait;
                _state.SpacingSeconds = Math.Min(_state.SpacingSeconds * 2, 80);
                entry.NextUtc = _state.BlockedUntilUtc;
                Save();
                var headers = string.Join(" | ", response.Headers.Select(h => $"{h.Key}: {string.Join(",", h.Value)}"));
                Note($"REFUSED {code} {response.ReasonPhrase}; waiting {wait.TotalMinutes:0} min; spacing now {_state.SpacingSeconds} s; " +
                     $"{Counts()}; headers: {headers}; body: {body[..Math.Min(body.Length, 500)].ReplaceLineEndings(" ")}");
                _log($"[dropalert] poe.ninja refused a request ({code}); see data/plugin-storage for {LogFile}");
                return false;
            }

            var maxAge = response.Headers.CacheControl?.MaxAge ?? TimeSpan.Zero;
            entry.NextUtc = sent + (maxAge > Refresh ? maxAge : Refresh);
            if (response.StatusCode == HttpStatusCode.NotModified || response.IsSuccessStatusCode)
            {
                _state.Refusals = 0;
                if (_state.SpacingSeconds > 5) _state.SpacingSeconds--;
            }

            var changed = false;
            if (response.IsSuccessStatusCode)
            {
                var text = await response.Content.ReadAsStringAsync(_stop.Token);
                using (JsonDocument.Parse(text)) { } // never cache something that is not data
                _storage.WriteText(file, text);
                entry.ETag = response.Headers.ETag?.ToString();
                changed = true;
            }
            Save();
            return changed;
        }
    }

    private static TimeSpan RetryAfter(HttpResponseHeaders headers) =>
        headers.RetryAfter?.Delta
        ?? (headers.RetryAfter?.Date is { } date ? date - DateTimeOffset.UtcNow : TimeSpan.Zero);

    private string Counts()
    {
        var now = DateTime.UtcNow;
        int Within(int minutes) => _state.Sent.Count(t => now - t <= TimeSpan.FromMinutes(minutes));
        return $"requests in 1/10/60 min: {Within(1)}/{Within(10)}/{Within(60)}";
    }

    private void Note(string line)
    {
        try
        {
            var path = _storage.ResolvePath(LogFile);
            if (File.Exists(path) && new FileInfo(path).Length > 1_000_000) File.Move(path, path + ".old", overwrite: true);
            _storage.AppendLine(LogFile, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}");
        }
        catch (IOException) { }
    }

    private void Save()
    {
        try { _storage.WriteJson(StateFile, _state); }
        catch (IOException ex) { Note($"could not save state: {ex.Message}"); }
    }

    private static string FileFor(string league, string type) =>
        $"{string.Concat(league.Split(Path.GetInvalidFileNameChars()))}.{type}.json";

    private IReadOnlyList<string> Leagues()
    {
        if (_storage.ReadText("leagues.json") is not { } text) return Array.Empty<string>();
        using var doc = JsonDocument.Parse(text);
        return doc.RootElement.EnumerateArray().Select(l => l.GetProperty("id").GetString() ?? "")
            .Where(id => id.Length > 0).ToArray();
    }

    private void Build(string league)
    {
        _builtFor = league;
        var items = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        var uniques = new Dictionary<string, (double Ex, int Listed)>();
        double chaos = 0, divine = 0;

        foreach (var type in Stackables.Concat(UniqueTypes))
        {
            if (league.Length == 0 || _storage.ReadText(FileFor(league, type)) is not { } text) continue;
            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement;
            if (!root.TryGetProperty("core", out var core) || !root.TryGetProperty("lines", out var lines)) continue;

            // Each file quotes values in its own primary currency and gives the rates from it.
            var primary = core.GetProperty("primary").GetString() ?? "";
            var rates = core.GetProperty("rates");
            double PerPrimary(string id) => id == primary ? 1 : rates.TryGetProperty(id, out var r) ? r.GetDouble() : 0;
            var exalted = PerPrimary("exalted");
            if (exalted <= 0) continue;
            if (PerPrimary("chaos") > 0) chaos = exalted / PerPrimary("chaos");
            if (PerPrimary("divine") > 0) divine = exalted / PerPrimary("divine");

            var names = new Dictionary<string, string>();
            if (root.TryGetProperty("items", out var listed))
                foreach (var item in listed.EnumerateArray())
                    names[item.GetProperty("id").ToString()] = item.GetProperty("name").GetString() ?? "";

            foreach (var line in lines.EnumerateArray())
            {
                if (!line.TryGetProperty("primaryValue", out var value) || value.ValueKind != JsonValueKind.Number) continue;
                var ex = value.GetDouble() * exalted;

                if (line.TryGetProperty("baseType", out var baseType))
                {
                    if (line.TryGetProperty("corrupted", out var corrupted) && corrupted.ValueKind == JsonValueKind.True) continue;
                    var key = PriceBook.UniqueKey(line.GetProperty("name").GetString() ?? "", baseType.GetString() ?? "");
                    var count = line.TryGetProperty("listingCount", out var c) && c.TryGetInt32(out var n) ? n : 0;
                    if (!uniques.TryGetValue(key, out var known) || count > known.Listed) uniques[key] = (ex, count);
                }
                else if (names.TryGetValue(line.GetProperty("id").ToString(), out var name) && name.Length > 0)
                    items[name] = ex;
            }
        }

        // The reference currencies themselves may have no line of their own.
        items["Exalted Orb"] = 1;
        if (chaos > 0) items["Chaos Orb"] = chaos;
        if (divine > 0) items["Divine Orb"] = divine;

        Prices = new PriceBook(items, uniques.ToDictionary(u => u.Key, u => u.Value.Ex), chaos, divine);
        Status = divine > 0
            ? $"{league}: {items.Count} items and {uniques.Count} uniques priced. 1d = {divine:0} ex = {divine / Math.Max(chaos, 1):0.#} c."
            : "Waiting for price data.";
    }
}
