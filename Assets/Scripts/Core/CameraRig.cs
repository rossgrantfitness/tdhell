using UnityEngine;
using UnityEngine.InputSystem;

namespace TDFH
{
    /// <summary>Isometric follow camera. Scroll / right stick Y to zoom, middle-drag / right stick X to rotate, hold Tab for the whole map.</summary>
    public class CameraRig : MonoBehaviour
    {
        public float yaw = 0f, pitch = 54f, dist = 32f;
        public float minDist = 14f, maxDist = 46f;
        Vector3 focus;
        float shake;

        public static CameraRig I;
        void Awake() { I = this; }

        public void Shake(float amount) { shake = Mathf.Max(shake, amount); }

        void LateUpdate()
        {
            var gm = GameManager.I;
            float dt = Time.unscaledDeltaTime;
            float sc = Inp.Scroll;
            if (!HUD.PointerOverUI() && Mathf.Abs(sc) > 0.01f) dist = Mathf.Clamp(dist - Mathf.Sign(sc) * 2.5f, minDist, maxDist);
            if (Inp.MiddleHeld) yaw += Inp.MouseDelta.x * 0.25f;
            var rs = Inp.RStick;
            yaw += rs.x * 90f * dt;
            dist = Mathf.Clamp(dist - rs.y * 20f * dt, minDist, maxDist);

            Vector3 target = focus;
            float d = dist, p = pitch;
            if (gm != null)
            {
                if (gm.Hero != null && !gm.Hero.Dead) target = gm.Hero.Pos;
                else if (gm.Core != null) target = gm.Core.Pos;
                if (gm.phase == Phase.Briefing) { target = new Vector3(0, 0, -6); d = 120f; p = 62f; }
            }
            if (Inp.Held(Key.Tab) || Inp.PadHeld(g => g.leftStickButton)) { target = new Vector3(0, 0, -6); d = 125f; p = 66f; }
            if (gm != null && !gm.InMatch && gm.phase != Phase.Briefing && gm.Core != null) { target = gm.Core.Pos; d = 40f; }

            focus = Vector3.Lerp(focus, target, 1f - Mathf.Exp(-8f * dt));
            curDist = Mathf.Lerp(curDist <= 0 ? d : curDist, d, 1f - Mathf.Exp(-6f * dt));
            curPitch = Mathf.Lerp(curPitch <= 0 ? p : curPitch, p, 1f - Mathf.Exp(-6f * dt));
            var rot = Quaternion.Euler(curPitch, yaw, 0);
            var pos = focus + rot * Vector3.back * curDist;
            if (shake > 0) { pos += Random.insideUnitSphere * shake; shake = Mathf.Max(0, shake - dt * 3f); }
            transform.position = pos;
            transform.rotation = rot;
        }
        float curDist, curPitch;
    }
}
