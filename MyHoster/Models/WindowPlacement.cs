namespace MyHoster.Models
{
    /// <summary>Persisted main-window geometry (normal-state bounds) so size/position survive restarts.</summary>
    public class WindowPlacement
    {
        public double Left { get; set; }
        public double Top { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
        public bool Maximized { get; set; }
    }
}
