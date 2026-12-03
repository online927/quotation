namespace Quotation.Desktop.Services;

/// <summary>
/// SD-2 (Round 48): "Add to dictionary" is shared: the words are kept on the server and every PC reads them (at sign-in and
/// every 10 minutes). The words this PC had added before are sent once. A View-only user's words stay on their PC.
/// </summary>
public static class SharedDictionary
{
    private static AppSession? _session;
    private static DateTime _readAt = DateTime.MinValue;
    private static bool _hooked;
    /// <summary>Bumped by every change made here; a read that started before a change does not overwrite it.</summary>
    private static int _version;

    public static TimeSpan RefreshEvery { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>Reads the shared words (at most every 10 minutes unless <paramref name="force"/>) and sends this PC's own once.</summary>
    public static async Task SyncAsync(AppSession session, bool force = false)
    {
        _session = session;
        if (!_hooked)
        {
            _hooked = true;
            SpellChecker.Shared.WordAdded += word => _ = SendAsync([word]);
        }
        if (!force && DateTime.UtcNow - _readAt < RefreshEvery) return;
        _readAt = DateTime.UtcNow;
        try
        {
            if (!session.Config.DictionarySent && !session.IsViewOnly && SpellChecker.Shared.PersonalWords.Count > 0)
            {
                await session.Api.AddDictionaryWordsAsync(SpellChecker.Shared.PersonalWords);
                session.Config.DictionarySent = true;
                try { session.Config.Save(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
            var version = Interlocked.Increment(ref _version);
            if (await session.Api.DictionaryAsync() is { } words && version == Volatile.Read(ref _version))
                SpellChecker.Shared.SetShared(words.Select(w => w.Word));
        }
        catch (Exception ex) when (ex is Quotation.ApiClient.ApiException or HttpRequestException or TaskCanceledException)
        {
            // the server is not reachable now: the words come next time
        }
    }

    /// <summary>The administrator removed a word: it is underlined again at once (a read still under way can't bring it back).</summary>
    public static void Removed(string word)
    {
        Interlocked.Increment(ref _version);
        SpellChecker.Shared.RemoveShared(word);
    }

    private static async Task SendAsync(IReadOnlyList<string> words)
    {
        if (_session is not { IsViewOnly: false } session) return;
        try { await session.Api.AddDictionaryWordsAsync(words); }
        catch (Exception ex) when (ex is Quotation.ApiClient.ApiException or HttpRequestException or TaskCanceledException) { }
    }
}
