namespace BimGo.Sources
{
    /// <summary>The read-only source for a standalone .bimgo snapshot.</summary>
    public sealed class FileModelSource : IModelSource
    {
        public FileModelSource(string displayName) => DisplayName = displayName ?? "BimGo file";

        public string DisplayName { get; set; }

        public bool IsRevit => false;

        public void Pump(float dt) { }
    }
}
