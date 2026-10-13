using AShort.Hoster.Models;

namespace AShort.Hoster.Services
{
    public interface IWindowPlacementStore
    {
        WindowPlacement? Load();
        void Save(WindowPlacement placement);
    }
}
