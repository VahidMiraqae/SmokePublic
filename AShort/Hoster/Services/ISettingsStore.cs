using AShort.Hoster.Models;

namespace AShort.Hoster.Services
{
    public interface ISettingsStore
    {
        AppSettings Load();
        void Save(AppSettings settings);
    }
}
