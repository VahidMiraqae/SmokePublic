namespace AShort.Hoster.Services
{
    public interface IFolderPicker
    {
        string? PickFolder(string title, string? initialDirectory);
    }
}
