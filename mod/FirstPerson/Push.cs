using System; using UnityEngine;
namespace FirstPerson
{
    /// <summary>俯视和第一人称之间切换时，镜头从原来的地方推过去，不再一下子跳。每格先让别人把镜头摆到终点，再往起点拉回一截；到点就完全不碰。</summary>
    [DefaultExecutionOrder(29000)] // 在它摆完镜头以后、View 画枪以前
    internal class Push : MonoBehaviour
    {
        internal static float Seconds = 0.38f; internal Func<bool> First; internal static bool Busy;
        bool was, known; float left; Vector3 at, from; Quaternion face, fromFace; float fov, fromFov; Camera seen;
        void LateUpdate()
        {
            var cam = Camera.main; if (cam == null || CharacterMainControl.Main == null) { known = Busy = false; return; } if (cam != seen) { seen = cam; known = false; }
            bool now = First(); var t = cam.transform; if (known && now != was && Vector3.Distance(at, CharacterMainControl.Main.transform.position) < 90) { left = Seconds; from = at; fromFace = face; fromFov = fov; } was = now; known = true;
            if (left > 0) { left -= Time.deltaTime; float e = Mathf.Clamp01(1 - left / Seconds); e = e * e * (3 - 2 * e); float back = 1 - e; t.SetPositionAndRotation(Vector3.Lerp(t.position, from, back), Quaternion.Slerp(t.rotation, fromFace, back)); cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, fromFov, back); }
            Busy = left > 0; at = t.position; face = t.rotation; fov = cam.fieldOfView;
        }
        void OnDisable() => Busy = false;
    }
}
