namespace AShort.Hoster.Services
{
    public interface IDialogService
    {
        bool Confirm(string message, string title);
    }
}
