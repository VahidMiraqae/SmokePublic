namespace MyHoster.Services
{
    /// <summary>Abstraction over a folder-browse dialog so view models stay UI-framework free.</summary>
    public interface IFolderPicker
    {
        /// <summary>Shows a folder browse dialog; returns the chosen path, or null if cancelled.</summary>
        string? PickFolder(string title, string? initialDirectory);
    }
}
