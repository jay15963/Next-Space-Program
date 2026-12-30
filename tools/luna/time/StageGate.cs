using System;
using System.Collections.Generic;

namespace LmpClient.Nsp
{
    // Called only from the Unity update loop, never the network receiver.
    internal sealed class StageGate
    {
        private Guid watching;
        private int lastStage;
        private double retry = double.PositiveInfinity;
        private readonly Dictionary<Guid, double> latest = new Dictionary<Guid, double>();

        internal void Reset()
        {
            FocusLost();
            latest.Clear();
        }

        internal void FocusLost()
        {
            watching = Guid.Empty;
            retry = double.PositiveInfinity;
        }

        // The ordinary 1.5 s refresh remains in place. The update channel is
        // unreliable, so repeat the latest state once after a stage change.
        internal bool Changed(Guid id, int stage, double now)
        {
            if (id == Guid.Empty) return false;
            if (watching != id)
            {
                watching = id;
                lastStage = stage;
                retry = double.PositiveInfinity;
                return false;
            }
            if (stage != lastStage)
            {
                lastStage = stage;
                retry = now + 0.12;
                return true;
            }
            if (now < retry) return false;
            retry = double.PositiveInfinity;
            return true;
        }

        // Compare timestamps per vessel. Staging can also increase after
        // docking or a manual edit, so comparing stage numbers is not safe.
        internal bool Accept(Guid id, double ut)
        {
            if (id == Guid.Empty || !(ut >= 0 && ut < double.PositiveInfinity)) return false;
            if (latest.TryGetValue(id, out var previous) && ut <= previous) return false;
            latest[id] = ut;
            return true;
        }
    }
}
