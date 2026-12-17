using UnityEngine;
using UnityEngine.InputSystem;

namespace TDFH
{
    /// <summary>
    /// Shows the whole hill from the front, slightly above, like a diorama. Scroll / right stick Y zooms in toward the hero,
    /// middle-drag / right stick X turns the hill. The briefing screen slowly circles it.
    /// </summary>
    public class CameraRig : MonoBehaviour
    {
        public float yaw = 0f, pitch = 57f, dist = 88f;
        public float minDist = 45f, maxDist = 110f;
        static readonly Vector3 Center = new Vector3(0, 2f, -10f);
        Vector3 focus = Center;
        float shake;

        public static CameraRig I;
        void Awake() { I = this; }

        public void Shake(float amount) { shake = Mathf.Max(shake, amount); }

        void LateUpdate()
        {
            var gm = GameManager.I;
            float dt = Time.unscaledDeltaTime;
            float sc = Inp.Scroll;
            if (!HUD.PointerOverUI() && Mathf.Abs(sc) > 0.01f) dist = Mathf.Clamp(dist - Mathf.Sign(sc) * 5f, minDist, maxDist);
            if (Inp.MiddleHeld) yaw += Inp.MouseDelta.x * 0.25f;
            var rs = Inp.RStick;
            yaw += rs.x * 90f * dt;
            dist = Mathf.Clamp(dist - rs.y * 40f * dt, minDist, maxDist);

            // Zoomed all the way out the camera frames the hill; zooming in drifts it toward the hero.
            var rot0 = Quaternion.Euler(0, yaw, 0);
            Vector3 target = new Vector3(0, Center.y, 0) + rot0 * new Vector3(0, 0, Center.z);
            float zoomIn = Mathf.InverseLerp(88f, minDist, dist);
            if (gm != null && gm.Hero != null && !gm.Hero.Dead && zoomIn > 0) target = Vector3.Lerp(target, gm.Hero.Pos, zoomIn * 0.85f);
            float d = dist, p = pitch, y = yaw;
            if (gm != null)
            {
                if (gm.phase == Phase.Briefing) { briefYaw += dt * 6f; y = briefYaw; d = 100f; p = 52f; target = new Vector3(0, 3f, 0); }
                else if (!gm.InMatch && gm.Core != null) { target = gm.Core.Pos; d = 45f; }
            }

            focus = Vector3.Lerp(focus, target, 1f - Mathf.Exp(-6f * dt));
            curDist = Mathf.Lerp(curDist <= 0 ? d : curDist, d, 1f - Mathf.Exp(-5f * dt));
            curPitch = Mathf.Lerp(curPitch <= 0 ? p : curPitch, p, 1f - Mathf.Exp(-5f * dt));
            curYaw = Mathf.LerpAngle(curYaw, y, 1f - Mathf.Exp(-4f * dt));
            var rot = Quaternion.Euler(curPitch, curYaw, 0);
            var pos = focus + rot * Vector3.back * curDist;
            if (shake > 0) { pos += Random.insideUnitSphere * shake; shake = Mathf.Max(0, shake - dt * 3f); }
            transform.position = pos;
            transform.rotation = rot;
        }
        float curDist, curPitch, curYaw, briefYaw;
    }
}
