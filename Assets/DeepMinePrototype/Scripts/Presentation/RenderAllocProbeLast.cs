using UnityEngine;

namespace DeepMine
{
    /// <summary>The end of the frame's LateUpdate for RenderAllocProbe (runs after every other LateUpdate).</summary>
    [DefaultExecutionOrder(32000)]
    public sealed class RenderAllocProbeLast : MonoBehaviour
    {
        private void LateUpdate()
        {
            RenderAllocProbe.EndOfFrame();
        }
    }
}
