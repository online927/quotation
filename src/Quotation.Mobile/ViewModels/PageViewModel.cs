using CommunityToolkit.Mvvm.ComponentModel;
using Quotation.ApiClient;

namespace Quotation.Mobile.ViewModels;

/// <summary>One phone screen: a title, busy while loading, and a red line when something went wrong.</summary>
public abstract partial class PageViewModel : ObservableObject
{
    public abstract string Title { get; }
    /// <summary>A back arrow instead of the bottom menu's own pages.</summary>
    public virtual bool HasBack => false;

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] private string? _infoMessage;

    /// <summary>The panel over the page's lower part (an item being changed); it stays set while it goes down.</summary>
    [ObservableProperty] private ItemSheet? _sheet;
    [ObservableProperty] private bool _isSheetOpen;
    /// <summary>The page has its own bar at the bottom instead of the menu (Add items: "Done").</summary>
    public virtual bool HidesMenu => false;
    /// <summary>Something here is not saved: leaving asks first.</summary>
    public virtual bool HasUnsavedWork => false;
    /// <summary>The phone's Back button closes something on the page first.</summary>
    public virtual bool GoBackInside()
    {
        if (!IsSheetOpen) return false;
        IsSheetOpen = false;
        return true;
    }

    /// <summary>Something has just happened that the screen may show with a short animation (Round 56); nothing depends on it.</summary>
    public event Action<string>? Moment;
    protected void Tell(string moment) => Moment?.Invoke(moment);
    /// <summary>The screen shows the tick of a real save (under half a second; nothing when animations are off).</summary>
    public Func<Task>? ShowSaved { get; set; }
    protected Task SavedAsync() => ShowSaved?.Invoke() ?? Task.CompletedTask;

    /// <summary>Called each time the screen is shown.</summary>
    public virtual Task LoadAsync() => Task.CompletedTask;

    protected async Task RunAsync(Func<Task> work)
    {
        IsBusy = true;
        ErrorMessage = null;
        try { await work(); }
        catch (ApiException ex) { ErrorMessage = ex.IsConnectionFailure ? "The Quotation Server cannot be reached. Check the office Wi-Fi." : ex.FullMessage; }
        catch (HttpRequestException) { ErrorMessage = "The Quotation Server cannot be reached. Check the office Wi-Fi."; }
        catch (TaskCanceledException) { ErrorMessage = "The Quotation Server did not answer in time."; }
        catch (IOException ex) { ErrorMessage = ex.Message; }
        finally { IsBusy = false; }
    }
}
