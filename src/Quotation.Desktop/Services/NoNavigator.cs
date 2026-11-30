namespace Quotation.Desktop.Services;

/// <summary>A navigator that does nothing (pages used on their own, e.g. in tests).</summary>
public sealed class NoNavigator : INavigator
{
    public static readonly NoNavigator Instance = new();
    public void Navigate(string key) { }
    public void OpenQuotation(Guid id) { }
    public void NewQuotation() { }
    public void GoBack() { }
    public Task<bool> ConfirmAsync(string title, string message, string yes = "Yes", string no = "No") => Task.FromResult(false);
    public Task<string?> AskAsync(string title, string message, string inputLabel, bool secret = false, string ok = "OK", bool stamp = false) =>
        Task.FromResult<string?>(null);
}
