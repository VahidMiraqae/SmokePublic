namespace AShort.Hoster.Services
{
    public interface IHostPublisher
    {
        void PrepareHost(int port);
        void PublishProject(int port, string projectDirectory);
        void ChangeAppId(int port);
    }
}
