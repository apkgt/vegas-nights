using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

// Standing still and jumping: -autotest -stand -shots <dir>
public partial class Game
{
    IEnumerator StandTest()
    {
        foreach (var d in InputSystem.devices) InputSystem.DisableDevice(d); vk = InputSystem.AddDevice<Keyboard>(); InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus; vk.MakeCurrent(); yield return new WaitForSeconds(2f); StartGame(); timeOfDay = 14; godMode = true; yield return new WaitForSeconds(2); var p = player; autotestKeys = true; p.Teleport(World.spawn, World.spawnYaw); yield return new WaitForSeconds(1.5f);
        IEnumerator Still(HumanBody b, string who, System.Action<float> res) { var l = b.Bone("foot.L"); var r = b.Bone("foot.R"); var h = b.Bone("hips"); Vector3 l0 = l.position, r0 = r.position, h0 = h.position; float ml = 0, mr = 0, mh = 0; for (float t = 0; t < 5; t += Time.deltaTime) { rig.overrideOn = true; rig.ovPos = b.transform.position + b.transform.forward * 2.6f + b.transform.right * .7f + Vector3.up * 1.1f; rig.ovLook = b.transform.position + Vector3.up * .85f; yield return null; ml = Mathf.Max(ml, Vector3.Distance(l.position, l0)); mr = Mathf.Max(mr, Vector3.Distance(r.position, r0)); mh = Mathf.Max(mh, Vector3.Distance(h.position, h0)); } Check(who + " stands still", ml < .02f && mr < .02f, $"left foot {ml * 100:0.0} cm, right foot {mr * 100:0.0} cm, hips {mh * 100:0.0} cm"); res(mh); }
        yield return Still(p.body, "the player", x => { }); yield return Shot("st0_player");
        for (int v = 0; v < 4; v++) { var o = Outfit.Random(); o.style = v; var h = HumanBody.Create(v >= 2, o, World.spawn + Quaternion.Euler(0, World.spawnYaw, 0) * new Vector3(v - 1.5f, 0, 4), World.spawnYaw + 180); yield return new WaitForSeconds(1f); yield return Still(h, "person " + v, x => { }); yield return Shot("st1_person" + v); Destroy(h.gameObject); }
        // walk, stop, stand
        rig.overrideOn = false; var f = Quaternion.Euler(0, World.spawnYaw, 0) * Vector3.forward; for (float t = 0; t < 1.5f; t += Time.deltaTime) { p.ctlMove = f; yield return null; } p.ctlMove = Vector3.zero; yield return new WaitForSeconds(1f); Check("stops walking", p.body.Current == "Idle", p.body.Current); yield return Still(p.body, "after a walk the player", x => { });
        // jump: down first, then up, and soft knees at the end
        rig.overrideOn = false; var hp = p.body.Bone("hips"); float y0 = hp.position.y, low = 9, top = 0, after = 9, tLow = 0, tTop = 0; held.Add(Key.Space); SendKeys(); yield return null; yield return null; held.Remove(Key.Space); SendKeys(); for (float t = 0; t < 1.6f; t += Time.deltaTime) { float y = hp.position.y - y0; if (tTop == 0 && y < low) { low = y; tLow = t; } if (y > top) { top = y; tTop = t; } if (t > tTop + .25f && y < after) after = y; if (Mathf.Abs(t - .11f) < .012f) yield return Shot("st2_dip"); if (Mathf.Abs(t - .45f) < .012f) yield return Shot("st3_air"); yield return null; } Check("the body goes down before a jump", low < -.08f && tLow < tTop, $"{low * 100:0} cm down at {tLow:0.00} s, {top * 100:0} cm up at {tTop:0.00} s"); Check("and gives in on landing", after < -.04f, $"{after * 100:0} cm"); yield return new WaitForSeconds(.6f); Check("stands straight again", Mathf.Abs(hp.position.y - y0) < .05f, $"{(hp.position.y - y0) * 100:0.0} cm");
        Debug.Log($"[STAND] {checks - failed}/{checks} checks passed"); Debug.Log("[AUTOTEST] done"); yield return new WaitForSeconds(.3f); Application.Quit();
    }
}
