using MyHoster.Models;

namespace MyHoster.Services
{
    /// <summary>Loads and saves <see cref="AppSettings"/>.</summary>
    public interface ISettingsStore
    {
        AppSettings Load();
        void Save(AppSettings settings);
    }
}
