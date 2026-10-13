namespace AShort.Hoster.Services
{
    public interface IHostPublisher
    {
        void PrepareHost(int port);
        void CopyUi(int port, string uiSourceDirectory, string projectDirectory);
        void PublishProject(int port, string projectDirectory);
        void ChangeAppId(int port);
    }
}
