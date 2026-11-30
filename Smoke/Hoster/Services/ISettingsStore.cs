using Smoke.Hoster.Models;

namespace Smoke.Hoster.Services
{
    public interface ISettingsStore
    {
        AppSettings Load();
        void Save(AppSettings settings);
    }
}
