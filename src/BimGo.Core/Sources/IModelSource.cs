// The class belongs to the Sources namespace
namespace BimGo.Sources
{
    /// <summary>
    /// Identifies the source of a walkthrough and pumps source-side housekeeping on the game thread.
    /// </summary>
    public interface IModelSource
    {
        /// <summary>A short name for the HUD ("Model.rvt" / "Model.bimgo").</summary>
        string DisplayName { get; }

        /// <summary>True when the snapshot is connected to a live Revit model.</summary>
        bool IsRevit { get; }

        /// <summary>
        /// Per-frame source housekeeping (heartbeat checks and receiving live review messages).
        /// </summary>
        /// <param name="dt">Frame time in seconds.</param>
        void Pump(float dt);
    }
}
