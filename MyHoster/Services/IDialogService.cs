namespace MyHoster.Services
{
    /// <summary>Abstraction over modal dialogs so view models stay UI-framework free.</summary>
    public interface IDialogService
    {
        /// <summary>Shows a yes/no confirmation; returns true when the user confirms.</summary>
        bool Confirm(string message, string title);
    }
}
