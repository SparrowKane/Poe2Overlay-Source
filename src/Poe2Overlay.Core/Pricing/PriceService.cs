using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Poe2Overlay.Core.Plugins;

namespace Poe2Overlay.Core.Pricing;

/// <summary>An item's worth in Exalted Orbs. Min and Max differ when it could be one of several uniques.</summary>
public readonly record struct ItemValue(double Min, double Max, double Change);

/// <summary>Values in Exalted Orbs: by name for stackable items, by unique name and base type for uniques.</summary>
public sealed record PriceBook(
    IReadOnlyDictionary<string, double> Items,
    IReadOnlyDictionary<string, double> Uniques,
    double ChaosInEx,
    double DivineInEx)
{
    public static readonly PriceBook Empty = new(new Dictionary<string, double>(), new Dictionary<string, double>(), 0, 0);

    /// <summary>Change over the last 7 days in percent, by item name or unique key.</summary>
    public IReadOnlyDictionary<string, double> Changes { get; init; } = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

    public static string UniqueKey(string name, string baseType) => $"{name}|{baseType}".ToLowerInvariant();

    /// <summary>
    /// The value of a whole stack, or null when there is no price. <paramref name="uniqueNames"/> may hold several names
    /// separated by " / " (uniques that share art).
    /// </summary>
    public ItemValue? ValueOf(string baseName, string uniqueNames, bool isUnique, int stack)
    {
        if (!isUnique)
        {
            if (!Items.TryGetValue(baseName, out var each)) return null;
            var total = each * Math.Max(1, stack);
            return new ItemValue(total, total, Changes.GetValueOrDefault(baseName));
        }

        double min = double.MaxValue, max = 0, change = 0;
        foreach (var name in uniqueNames.Split(" / ", StringSplitOptions.RemoveEmptyEntries))
        {
            var key = UniqueKey(name, baseName);
            if (!Uniques.TryGetValue(key, out var ex)) continue;
            if (ex < min) (min, change) = (ex, Changes.GetValueOrDefault(key));
            max = Math.Max(max, ex);
        }
        return min == double.MaxValue ? null : new ItemValue(min, max, change);
    }

    public string Format(double ex)
    {
        var (value, unit) = DivineInEx > 0 && ex >= DivineInEx ? (ex / DivineInEx, "d")
            : ChaosInEx > 0 && ex >= ChaosInEx ? (ex / ChaosInEx, "c")
            : (ex, "ex");
        return Number(value) + unit;
    }

    public string FormatRange(ItemValue value) =>
        value.Min == value.Max ? Format(value.Min) : $"{Format(value.Min)}-{Format(value.Max)}";

    public static string Number(double value) =>
        value.ToString(value >= 10 ? "0" : value >= 1 ? "0.#" : "0.##", CultureInfo.InvariantCulture);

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
/// One client serves every plugin and the Settings tab, so the request limits are shared.
/// </summary>
public sealed class PriceService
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

    /// <summary>The choice that follows poe.ninja's current challenge league.</summary>
    public const string CurrentLeague = "Current challenge league";
    public const string DefaultContact = "https://github.com/SparrowKane/Poe2Overlay-Source";

    private static PriceService? _shared;

    /// <summary>The one client, created by the settings window at start-up.</summary>
    public static PriceService? Shared => _shared;

    public static PriceService Start(string dataDirectory, Action<string> log) => _shared ??= new PriceService(dataDirectory, log);

    private readonly PluginStorage _storage;
    private readonly Action<string> _log;
    private readonly HttpClient _http = new(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All })
    {
        Timeout = TimeSpan.FromSeconds(20),
    };
    private readonly State _state;
    private volatile string _wantedLeague = "", _contact = DefaultContact;
    private volatile IReadOnlyList<string> _leagues = Array.Empty<string>();
    private volatile PriceBook _prices = PriceBook.Empty;
    private long _lastUsed = long.MinValue / 2, _leaguesWanted = long.MinValue / 2;
    private string _builtFor = "", _summary = "Waiting for price data.";

    /// <summary>Prices of the league chosen on the Settings tab. Call <see cref="Use"/> to keep them current.</summary>
    public PriceBook Prices => _prices;
    public string Status { get; private set; } = "Starting.";

    /// <summary>poe.ninja's leagues, the current challenge league first; empty until they have been downloaded.</summary>
    public IReadOnlyList<string> Leagues => _leagues;

    private PriceService(string dataDirectory, Action<string> log)
    {
        Import(dataDirectory, log);
        _storage = new PluginStorage(dataDirectory, "PoeNinja");
        _log = log;
        try { _state = _storage.ReadJson<State>(StateFile) ?? new State(); }
        catch { _state = new State(); }
        try { _leagues = ReadLeagues(); }
        catch (Exception ex) when (IsUnreadable(ex)) { Discard("leagues.json", ex); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Note($"could not read the league list: {ex.Message}"); }
        _ = Task.Run(Run);
    }

    // Drop alert kept the cache, request log and any wait after a refusal; they must not be lost in the move.
    private static void Import(string dataDirectory, Action<string> log)
    {
        try
        {
            var from = new PluginStorage(dataDirectory, "Drop alert").RootDirectory;
            var to = new PluginStorage(dataDirectory, "PoeNinja").RootDirectory;
            if (!Directory.Exists(from) || File.Exists(Path.Combine(to, StateFile))) return;
            Directory.CreateDirectory(to);
            // The state file goes last, so an interrupted copy is repeated.
            foreach (var file in Directory.GetFiles(from).OrderBy(f => Path.GetFileName(f) == StateFile))
                File.Copy(file, Path.Combine(to, Path.GetFileName(file)), overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log($"[prices] could not bring over the saved price data: {ex.Message}");
        }
    }

    /// <summary>Set from the Settings tab.</summary>
    public void Configure(string league, string contact)
    {
        _wantedLeague = league == CurrentLeague ? "" : league.Trim();
        _contact = contact.Trim();
    }

    /// <summary>Call every tick while prices are needed. No prices are requested once these calls stop.</summary>
    public void Use() => Interlocked.Exchange(ref _lastUsed, Environment.TickCount64);

    /// <summary>Call while the league list is on screen; only the list is requested for it.</summary>
    public void WantLeagues() => Interlocked.Exchange(ref _leaguesWanted, Environment.TickCount64);

    private async Task Run()
    {
        while (true)
        {
            try
            {
                var now = Environment.TickCount64;
                var prices = now - Interlocked.Read(ref _lastUsed) < 5000;
                if (prices || now - Interlocked.Read(ref _leaguesWanted) < 5000) await Step(prices);
                await Task.Delay(1000);
            }
            catch (Exception ex)
            {
                Note($"error: {ex.Message}");
                Status = $"Price error: {ex.Message}";
                await Task.Delay(60_000);
            }
        }
    }

    // Does at most one request, then rebuilds the price book from the cached files when something changed.
    private async Task Step(bool prices)
    {
        var now = DateTime.UtcNow;
        var wantedLeague = _wantedLeague;
        var league = wantedLeague.Length == 0 ? _leagues.FirstOrDefault() ?? ""
            : _leagues.FirstOrDefault(l => l.Equals(wantedLeague, StringComparison.OrdinalIgnoreCase)) ?? wantedLeague;
        if (league != _builtFor) Build(league);

        if (now < _state.BlockedUntilUtc)
        {
            Status = $"poe.ninja refused requests; waiting until {_state.BlockedUntilUtc.ToLocalTime():HH:mm}.";
            return;
        }
        _state.Sent.RemoveAll(t => now - t > TimeSpan.FromHours(1));
        if (prices && league.Length > 0) ShowProgress(league);
        if (_state.Sent.Count >= MaxPerHour) return;
        if (_state.Sent.Count > 0 && now - _state.Sent[^1] < TimeSpan.FromSeconds(_state.SpacingSeconds)) return;

        var wanted = new List<(string Url, string File)> { (Root + "leagues", "leagues.json") };
        if (prices && league.Length > 0)
        {
            var query = "?league=" + Uri.EscapeDataString(league) + "&type=";
            wanted.AddRange(Stackables.Select(t => (Root + "exchange/current/overview" + query + t, FileFor(league, t))));
            wanted.AddRange(UniqueTypes.Select(t => (Root + "stash/current/item/overview" + query + t, FileFor(league, t))));
        }

        var due = wanted.FirstOrDefault(w => !_state.Urls.TryGetValue(w.Url, out var e) || now >= e.NextUtc);
        if (due.Url is null) return;
        if (!await Fetch(due.Url, due.File)) return;
        if (due.File == "leagues.json") _leagues = ReadLeagues();
        else Build(league);
    }

    // Until every list of a league is here, some items have no price; say so, and say when the request limit is the cause.
    private void ShowProgress(string league)
    {
        var all = Stackables.Length + UniqueTypes.Length;
        var have = Stackables.Concat(UniqueTypes).Count(t => _storage.Exists(FileFor(league, t)));
        if (have == all) return;
        var wait = _state.Sent.Count >= MaxPerHour
            ? $" Request limit reached; downloads resume at {_state.Sent[0].AddHours(1).ToLocalTime():HH:mm}."
            : "";
        Status = $"{_summary} {league}: {have} of {all} price lists downloaded; items in the others have no price yet.{wait}";
    }

    private async Task<bool> Fetch(string url, string file)
    {
        if (!_state.Urls.TryGetValue(url, out var entry)) _state.Urls[url] = entry = new Entry();

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.TryAddWithoutValidation("User-Agent", $"Poe2Overlay/1.0 (contact: {_contact})");
        if (entry.ETag is not null && _storage.Exists(file)) request.Headers.TryAddWithoutValidation("If-None-Match", entry.ETag);

        var sent = DateTime.UtcNow;
        _state.Sent.Add(sent);
        entry.NextUtc = sent + TimeSpan.FromMinutes(10); // in case this attempt fails
        Save();

        HttpResponseMessage response;
        try { response = await _http.SendAsync(request); }
        catch (Exception ex)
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
                var body = await response.Content.ReadAsStringAsync();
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
                _log($"[prices] poe.ninja refused a request ({code}); see data/plugin-storage for {LogFile}");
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
                var text = await response.Content.ReadAsStringAsync();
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
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private void Save()
    {
        try { _storage.WriteJson(StateFile, _state); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Note($"could not save state: {ex.Message}"); }
    }

    // What reading a damaged or unexpectedly shaped file throws.
    private static bool IsUnreadable(Exception ex) =>
        ex is JsonException or InvalidOperationException or KeyNotFoundException or FormatException;

    // A file that is kept would only be confirmed as unchanged (304), so it is deleted to be downloaded in full again.
    private void Discard(string file, Exception reason)
    {
        Note($"discarded {file}: {reason.Message}");
        try { _storage.Delete(file); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Note($"could not delete {file}: {ex.Message}"); }
    }

    private static string FileFor(string league, string type) =>
        $"{string.Concat(league.Split(Path.GetInvalidFileNameChars()))}.{type}.json";

    private IReadOnlyList<string> ReadLeagues()
    {
        if (_storage.ReadText("leagues.json") is not { } text) return Array.Empty<string>();
        using var doc = JsonDocument.Parse(text);
        return doc.RootElement.EnumerateArray().Select(l => l.GetProperty("id").GetString() ?? "")
            .Where(id => id.Length > 0).Append("Standard").Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private void Build(string league)
    {
        _builtFor = league;
        var items = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        var uniques = new Dictionary<string, (double Ex, int Listed)>();
        var changes = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        double chaos = 0, divine = 0;

        foreach (var type in Stackables.Concat(UniqueTypes))
        {
            if (league.Length == 0) continue;
            var file = FileFor(league, type);
            // One bad file must not stop the other lists, or leave another league's prices in place.
            try
            {
                if (_storage.ReadText(file) is not { } text) continue;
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
                        if (!uniques.TryGetValue(key, out var known) || count > known.Listed)
                        {
                            uniques[key] = (ex, count);
                            changes[key] = Change(line, "sparkLine");
                        }
                    }
                    else if (names.TryGetValue(line.GetProperty("id").ToString(), out var name) && name.Length > 0)
                    {
                        items[name] = ex;
                        changes[name] = Change(line, "sparkline");
                    }
                }
            }
            catch (Exception ex) when (IsUnreadable(ex)) { Discard(file, ex); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Note($"could not read {file}: {ex.Message}"); }
        }

        // The reference currencies themselves may have no line of their own.
        items["Exalted Orb"] = 1;
        if (chaos > 0) items["Chaos Orb"] = chaos;
        if (divine > 0) items["Divine Orb"] = divine;

        _prices = new PriceBook(items, uniques.ToDictionary(u => u.Key, u => u.Value.Ex), chaos, divine) { Changes = changes };
        Status = _summary = divine > 0
            ? $"{league}: {items.Count} items and {uniques.Count} uniques priced. 1d = {divine:0}ex = {divine / Math.Max(chaos, 1):0.#}c."
            : "Waiting for price data.";
    }

    private static double Change(JsonElement line, string property) =>
        line.TryGetProperty(property, out var spark) && spark.ValueKind == JsonValueKind.Object
        && spark.TryGetProperty("totalChange", out var total) && total.ValueKind == JsonValueKind.Number
            ? total.GetDouble() : 0;
}
