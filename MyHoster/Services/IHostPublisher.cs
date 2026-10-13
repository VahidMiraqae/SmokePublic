namespace MyHoster.Services
{
    /// <summary>Prepares, copies UI into, and publishes a host's project. Stateless — paths are passed in.</summary>
    public interface IHostPublisher
    {
        void PrepareHost(int port);
        void CopyUi(int port, string uiSourceDirectory, string projectDirectory);
        void PublishProject(int port, string projectDirectory);
        void ChangeAppId(int port);
    }
}
