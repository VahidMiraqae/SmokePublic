using MyHoster.Models;

namespace MyHoster.Services
{
    /// <summary>Loads and saves the main window's size and position.</summary>
    public interface IWindowPlacementStore
    {
        /// <summary>Returns the saved placement, or null if none has been saved (or it was unreadable).</summary>
        WindowPlacement? Load();

        void Save(WindowPlacement placement);
    }
}
