using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

// Voices and moving lips: -autotest -voice -shots <dir>
public partial class Game
{
    IEnumerator VoiceTest()
    {
        foreach (var d in InputSystem.devices) InputSystem.DisableDevice(d); yield return new WaitForSeconds(2f); StartGame(); timeOfDay = 14; godMode = true; yield return new WaitForSeconds(2); var p = player; Check("mouth shapes fit the models", MouthRig.Of(0).ok && MouthRig.Of(2).ok, MouthRig.Report);
        Check("the player has a voice", Voice.Find("you", "Holy shit!") != null); Check("so do people in the street", Voice.Find("m", "Watch it, asshole!") != null && Voice.Find("f", "Watch it, asshole!") != null); Check("and the story", Voice.Find("theo", "You will. Soon.") != null || Resources.LoadAll<AudioClip>("Voices/theo").Length > 0);
        int n0 = Voice.Played; hud.Say("You", "Nobody move, dammit! This is a robbery!"); yield return new WaitForSeconds(.25f); float top = 0; Mouth m = null; for (float t = 0; t < 1.6f; t += Time.deltaTime) { m = p.body.GetComponent<Mouth>(); if (m) top = Mathf.Max(top, m.Open); rig.overrideOn = true; var hd = p.body.Bone("head").position; rig.ovPos = hd + PF * .55f + PR * .1f + Vector3.up * .02f; rig.ovLook = hd + Vector3.up * .03f; rig.ovFov = 34; if (t > .5f && t < .55f) yield return Shot("vo1_player"); yield return null; } Check("a subtitle is spoken", Voice.Played > n0); Check("and his lips move", top > .3f, $"{top:0.00}");
        // everybody once, mouth wide open, from close
        for (int v = 0; v < 4; v++) { var o = Outfit.Random(); o.style = v; var h = HumanBody.Create(v >= 2, o, World.spawn + PF * 3 + PR * (v - 1.5f) * 1.2f, World.spawnYaw + 180); yield return new WaitForSeconds(.4f); var clip = Voice.Find(v >= 2 ? "f" : "m", "Watch it, asshole!"); var s = h.gameObject.AddComponent<AudioSource>(); s.clip = clip; s.loop = true; s.Play(); Mouth.Talk(h, s); var mm = h.GetComponent<Mouth>(); float op = 0; for (float t = 0; t < 1.1f; t += Time.deltaTime) { if (mm) op = Mathf.Max(op, mm.Open); var hd = h.Bone("head").position; var f = h.transform.forward; rig.ovPos = hd + f * .55f + Vector3.up * .03f; rig.ovLook = hd + Vector3.up * .03f; yield return null; } yield return Shot("vo2_talk" + v); Check("person " + v + " moves the lips", op > .3f, $"{op:0.00}"); foreach (var r in h.GetComponentsInChildren<SkinnedMeshRenderer>()) if (r.name == "Human" && MouthRig.Of(v).ok) { if (mm) mm.enabled = false; r.SetBlendShapeWeight(MouthRig.Of(v).open, 70); } yield return null; yield return Shot("vo3_open" + v); Destroy(h.gameObject); }
        rig.overrideOn = false; rig.ovFov = 60; int b0 = Voice.Played; var q = NearPed(PlayerPos, 0); if (q) { p.Teleport(q.transform.position + q.transform.forward * 2, 0); yield return new WaitForSeconds(.6f); Npcs.Bark(q, "Watch it, asshole!"); yield return new WaitForSeconds(.4f); Check("people in the street speak", Voice.Played > b0); } SetStars(1); for (float t = 0; t < 6; t += Time.deltaTime) yield return null; ClearWanted(); Debug.Log($"[VOICE] {checks - failed}/{checks} checks passed, spoken {Voice.Played}, {MouthRig.Report}"); Debug.Log("[AUTOTEST] done"); yield return new WaitForSeconds(.3f); Application.Quit();
    }
}
