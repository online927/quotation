using CommunityToolkit.Mvvm.ComponentModel;
using Quotation.ApiClient;

namespace Quotation.Desktop.ViewModels;

public abstract partial class ViewModelBase : ObservableObject
{
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] private string? _infoMessage;

    /// <summary>Runs an async operation, converting server/network errors into a visible message.</summary>
    /// <summary>
    /// Something has just happened that the screen may show with a short animation (Round 56), e.g. "copied". Nothing
    /// waits for it and nothing depends on it.
    /// </summary>
    public event Action<string>? Moment;
    protected void Tell(string moment) => Moment?.Invoke(moment);

    protected async Task<bool> RunAsync(Func<Task> action)
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            await action();
            return true;
        }
        catch (ApiException ex)
        {
            ErrorMessage = ex.FullMessage;
            return false;
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }
}
