using UnityEngine;
using UnityEngine.InputSystem;

// Third-person orbit camera with collision, over-the-shoulder aiming and recoil; chases behind the car when the mouse is idle.
public class CameraRig : MonoBehaviour
{
    public float yaw, pitch = 12f; public bool far; public float shake;
    public bool overrideOn; public Vector3 ovPos, ovLook; public float ovFov = 60;
    Vector3 gLag, lastV; float dist = 4.5f, curDist = 4.5f, lastMouse = -10, recoil, aimW, crouchY; Vector3 tgt; bool init; Camera cam;
    public float sensitivity = .11f; public float AimW => aimW;

    void Start() { cam = GetComponent<Camera>(); }
    public void Kick(float k) { recoil += k * .62f; pitch -= k * .13f; yaw += Random.Range(-.22f, .22f) * k; shake = Mathf.Max(shake, k * .022f); }

    void LateUpdate()
    {
        var G = Game.I; if (!G || !G.player) return;
        float dt = Time.deltaTime;
        if (overrideOn) { transform.SetPositionAndRotation(ovPos, Quaternion.LookRotation(ovLook - ovPos)); if (cam) cam.fieldOfView = ovFov; return; }
        if (!G.started) { Cinematic(); return; }
        var m = Mouse.current; var k = Keyboard.current; var p = G.player; bool aim = p.Aiming && !p.IsDown; aimW = Mathf.MoveTowards(aimW, aim ? 1 : 0, dt * 6);
        if (m != null && G.MouseFree && !G.menu && !G.paused)
        {
            Vector2 d = m.delta.ReadValue() * Mathf.Lerp(1, .6f, aimW) * Mathf.Lerp(1, Exotic.ScopeFov / 36f, Exotic.scopeW);
            if (d.sqrMagnitude > .01f) { yaw += d.x * sensitivity * Options.Mouse; pitch = Mathf.Clamp(pitch - d.y * sensitivity * .8f * Options.Mouse, p.InCar ? -20 : -48, 70); lastMouse = Time.time; }
        }
        if (aim) lastMouse = Time.time;
        if (k != null && k.cKey.wasPressedThisFrame && !G.menu) far = !far;
        recoil = Mathf.Lerp(recoil, 0, 1 - Mathf.Exp(-dt * 9)); Vector3 want; float shoulderX, shoulderY = 0;
        if (p.InCar)
        {
            var c = p.car; float big = c.fly ? c.fly.CamScale : c.tracked ? 1.5f : c.type == CarType.Truck ? 1.35f : 1; want = c.transform.position + Vector3.up * (c.fly ? c.fly.CamUp : c.tracked ? 2.6f : c.type == CarType.Truck ? 2.3f : 1.55f);
            dist = Mathf.Lerp(((far ? 10.5f : 6.8f) + Mathf.Clamp(Mathf.Abs(c.Speed) * .04f, 0, 1.8f)) * big, 4.6f * big, aimW * (c.tracked ? .3f : .6f)); shoulderX = aimW * (c.tracked ? 0 : .35f); shoulderY = aimW * .25f;
            { var acc = dt > 0 ? (c.rb.linearVelocity - lastV) / dt : Vector3.zero; lastV = c.rb.linearVelocity; acc = Vector3.ClampMagnitude(acc, 14); gLag = Vector3.Lerp(gLag, acc, 1 - Mathf.Exp(-dt * 4)); want -= Vector3.ProjectOnPlane(gLag, Vector3.up) * .022f; float sp0 = Mathf.Abs(c.Speed); if (sp0 > 22) shake = Mathf.Max(shake, (sp0 - 22) * .0007f + c.slip * .002f); }
            if (Time.time - lastMouse > 1.4f)
            {
                Vector3 v = c.rb.linearVelocity; float spd = new Vector2(v.x, v.z).magnitude;
                float heading = c.transform.eulerAngles.y;
                if (c.Speed < -2) heading += 0; else if (spd > 6) heading = Mathf.LerpAngle(heading, Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg, .35f);
                yaw = Mathf.LerpAngle(yaw, heading, Mathf.Min(1, dt * (1.3f + Mathf.Min(spd, 20) * .12f)));
                pitch = Mathf.Lerp(pitch, 11, dt * 1.5f);
            }
        }
        else { crouchY = Mathf.MoveTowards(crouchY, p.crouching ? -.42f : 0, dt * 1.6f); want = p.transform.position + Vector3.up * (1.55f + crouchY); dist = Mathf.Lerp(far ? 6.5f : 4.1f, 1.85f, aimW); shoulderX = Mathf.Lerp(.45f, .54f, aimW); shoulderY = aimW * .02f; }
        if (!init) { tgt = want; init = true; }
        tgt = Vector3.Lerp(tgt, want, 1 - Mathf.Exp(-dt * (p.InCar ? 16 : Mathf.Lerp(12, 24, aimW)))); if ((tgt - want).sqrMagnitude > 900) tgt = want;
        Quaternion rot = Quaternion.Euler(pitch - recoil, yaw, 0);
        Vector3 shoulder = rot * new Vector3(shoulderX, shoulderY, 0);
        Vector3 dir = rot * Vector3.back; float d2 = dist;
        if (Physics.SphereCast(tgt, .2f, shoulder.sqrMagnitude > .001f ? shoulder.normalized : Vector3.up, out RaycastHit sh, shoulder.magnitude, Game.GroundMask, QueryTriggerInteraction.Ignore)) shoulder = shoulder.normalized * Mathf.Max(0, sh.distance - .05f);
        if (Physics.SphereCast(tgt + shoulder, .22f, dir, out RaycastHit hit, dist, Game.GroundMask, QueryTriggerInteraction.Ignore)) d2 = Mathf.Max(.5f, hit.distance - .1f);
        curDist = d2 < curDist ? d2 : Mathf.Lerp(curDist, d2, dt * Mathf.Lerp(3, 10, aimW));
        Vector3 pos = tgt + shoulder + dir * curDist;
        float gy = World.GroundH(pos.x, pos.z) + .3f; bool clamped = pos.y < gy; if (clamped) pos.y = gy;
        if (shake > 0) { pos += Random.insideUnitSphere * shake * .5f; shake = Mathf.Max(0, shake - dt * 1.8f); }
        var look = clamped && aimW < .5f ? Quaternion.LookRotation(tgt + shoulder - pos) : rot; if (p.InCar && aimW < .5f) look = Quaternion.LookRotation(tgt + shoulder + Vector3.up * .2f - pos);
        if (Exotic.scopeW > .01f && !p.InCar) { float sw = Exotic.scopeW * Exotic.scopeW * (3 - 2 * Exotic.scopeW); pos = Vector3.Lerp(pos, p.transform.position + Vector3.up * (1.57f + crouchY) + rot * new Vector3(.05f, 0, .34f), sw); look = Quaternion.Slerp(look, rot * Quaternion.Euler((Mathf.PerlinNoise(Time.time * .7f, 3) - .5f) * .35f, (Mathf.PerlinNoise(5, Time.time * .6f) - .5f) * .35f, 0), sw); }
        transform.SetPositionAndRotation(pos, look);
        float fov = p.InCar ? 60 + Mathf.Clamp(Mathf.Abs(p.car.Speed) - 15, 0, 45) * .32f - aimW * 10 : Mathf.Lerp(60, 47, aimW);
        fov = Mathf.Lerp(fov, Exotic.ScopeFov, Exotic.scopeW); if (cam && Exotic.scopeW > .95f) cam.fieldOfView = fov; if (cam) cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, fov, 1 - Mathf.Exp(-dt * (aimW > .05f || cam.fieldOfView < 58 ? 13 : 3)));
    }

    void Cinematic()
    {
        float t = Time.time * .04f;
        var pos = World.titlePos + new Vector3(Mathf.Sin(t) * 40, Mathf.Sin(t * 2) * 6, Mathf.Cos(t) * 30);
        transform.SetPositionAndRotation(pos, Quaternion.LookRotation(World.titleLook - pos));
        yaw = World.spawnYaw; pitch = 10;
    }
}
