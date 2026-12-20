using System;
using System.Threading.Tasks;
using AccountingERP.Application.Localization;

namespace AccountingERP.Presentation.Wpf.Mvvm;

public abstract class ViewModelBase : ObservableObject
{
    private string _errorMessage = string.Empty;
    private bool _isBusy;

    /// <summary>The Persian message of the last failed action; empty when everything is fine.</summary>
    public string ErrorMessage
    {
        get => _errorMessage;
        protected set
        {
            if (SetProperty(ref _errorMessage, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    public bool HasError => _errorMessage.Length > 0;

    /// <summary>The title of the screen: shown on its tab and above its content.</summary>
    public virtual string PageTitle => string.Empty;

    /// <summary>One short sentence under the title that says what the screen is for.</summary>
    public virtual string PageSubtitle => string.Empty;

    /// <summary>The help topic opened by the "?" button and by F1.</summary>
    public virtual string HelpKey => string.Empty;

    public bool IsBusy
    {
        get => _isBusy;
        protected set => SetProperty(ref _isBusy, value);
    }

    /// <summary>Loads the data of the screen; called right after the screen is shown.</summary>
    public virtual Task LoadAsync() => Task.CompletedTask;

    /// <summary>
    /// Runs an action with a busy flag and turns any failure into a Persian message (technical details go to the log).
    /// A second action started while one is running is ignored.
    /// </summary>
    protected async Task ExecuteAsync(Func<Task> action)
    {
        if (IsBusy)
        {
            return;
        }

        ErrorMessage = string.Empty;
        IsBusy = true;
        try
        {
            await action();
        }
        catch (Exception exception)
        {
            ErrorMessage = Describe(exception);
        }
        finally
        {
            IsBusy = false;
        }
    }

    protected static string Describe(Exception exception)
    {
        var error = ErrorTranslator.Translate(exception, Services.UiText.Unit);
        if (error.IsUnexpected)
        {
            AppLog.Error("ui", "Unexpected error in a use case.", exception);
        }

        return error.Message;
    }
}

public abstract class DialogViewModelBase : ViewModelBase
{
    public event Action<bool>? CloseRequested;

    protected void Close(bool result) => CloseRequested?.Invoke(result);
}
