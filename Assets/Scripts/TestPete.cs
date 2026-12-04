using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

// Party Pete, the Monkey Gang and its secret shop, the banana guns, the tuxedo monkey bodyguard, the biker dog,
// golden bananas, cheat codes, the silly free-roam events and the five new story missions: -autotest -pete
public partial class Game
{
    IEnumerator PeteTest()
    {
        foreach (var d in InputSystem.devices) InputSystem.DisableDevice(d); vk = InputSystem.AddDevice<Keyboard>(); InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus; vk.MakeCurrent(); if (Application.isBatchMode) Application.targetFrameRate = 60;
        yield return new WaitForSeconds(2f); StartGame(); godMode = true; money = 200000; timeOfDay = 14; yield return new WaitForSeconds(4f); var p = player;

        // ---------------------------------------------------------------- Party Pete
        PartyPete.Test(); float t = 0; while (!PartyPete.On && t < 10) { t += Time.deltaTime; yield return null; }
        var pete = PartyPete.pete; Check("Party Pete is in the game", pete); if (!pete) { PeteEnd(); yield break; }
        Check("he has his own body (old fat grandpa, summer shirt, khaki shorts, bucket hat)", pete.body.custom == "pete");
        Check("he walks drunk", pete.body.GetComponent<DrunkSway>() && pete.st == Ped.State.Walk, pete.st.ToString());
        yield return new WaitForSeconds(1.5f); Check("he holds a beer", BodyPose.On(pete.body).Held, BodyPose.On(pete.body).Now.ToString());
        yield return PeteLook(pete.transform, 1.6f, 30, "pete_face"); yield return PeteLook(pete.transform, 3.6f, 45, "pete_body");
        p.Teleport(pete.transform.position + pete.transform.forward * 4, 0); int th0 = PartyPete.thrown;
        float logT = 0; for (t = 0; t < 60 && PartyPete.thrown == th0 && pete; t += Time.deltaTime) { Follow(pete); if (t > logT) { logT = t + 4; var bp0 = BodyPose.On(pete.body); var bt0 = bp0.Held ? bp0.Held.GetComponent<Bottle>() : null; Debug.Log($"[PETEDBG] t {t:0} level {(bt0 ? bt0.level : -1):0.00} pose {bp0.Now} sipping {bp0.Sipping} held {(bp0.Held ? bp0.Held.activeSelf.ToString() : "none")} down {pete.Down} st {pete.st} mind {(pete.mind != null ? pete.mind.job.ToString() : "-")} enabled {bp0.enabled}"); } yield return null; }
        Check("he finishes his beer and throws the bottle", PartyPete.thrown > th0, $"{t:0} s"); yield return Shot("pete_throw");
        for (t = 0; t < 4 && pete; t += Time.deltaTime) { Follow(pete); yield return null; } rig.overrideOn = false;
        p.Teleport(pete.transform.position + pete.transform.forward * 1.8f, pete.transform.eulerAngles.y + 180); yield return new WaitForSeconds(.4f);
        Check("you can talk to Pete", global::Talk.Start(pete) && hud.Talking, hud.TalkLine); yield return Shot("pete_talk");
        hud.PickTalk(1); yield return new WaitForSeconds(.3f); Check("he tells a story", hud.Talking && hud.TalkLine.Length > 40, hud.TalkLine); yield return Shot("pete_story"); hud.EndTalk(); global::Talk.Close();

        // ---------------------------------------------------------------- the Monkey Gang
        Monkeys.Test(); for (t = 0; t < 10 && !Monkeys.boss; t += Time.deltaTime) yield return null;
        var bongo = Monkeys.boss; Check("Bongo the monkey is in the game", bongo); if (!bongo) { PeteEnd(); yield break; }
        Check("he walks on two legs in sunglasses, with his gang", bongo.body.custom == "monkey" && bongo.body.customShades && bongo.st == Ped.State.Walk && Monkeys.gang.Count == 2, $"{bongo.st} gang {Monkeys.gang.Count}");
        yield return new WaitForSeconds(1f); yield return PeteLook(bongo.transform, 1.6f, 30, "monkey_face"); yield return PeteLook(bongo.transform, 4.2f, 50, "monkey_gang");
        p.Teleport(bongo.transform.position + bongo.transform.forward * 1.8f, bongo.transform.eulerAngles.y + 180); yield return new WaitForSeconds(.4f);
        Check("you can talk to Bongo", global::Talk.Start(bongo) && hud.Talking && hud.TalkCount == 4, $"{hud.TalkCount}: {hud.TalkLine}"); yield return Shot("monkey_talk");
        hud.PickTalk(0); yield return null; hud.PickTalk(0); yield return new WaitForSeconds(.5f);
        Check("you join the Monkey Gang and look like a monkey", Monkeys.Member && p.body.Worn == "monkey", p.body.Worn); hud.EndTalk(); global::Talk.Close();
        rig.overrideOn = true; rig.ovFov = 45; rig.ovPos = p.transform.position + p.transform.forward * 3.4f + Vector3.up * 1.3f; rig.ovLook = p.transform.position + Vector3.up * .95f; yield return null; yield return Shot("you_monkey"); rig.overrideOn = false;
        global::Talk.Start(bongo); hud.PickTalk(1); yield return null; Check("the secret monkey shop opens", hud.Talking && hud.TalkCount == 5, $"{hud.TalkCount}: {hud.TalkLine}"); yield return Shot("monkey_shop");
        int m0 = money; hud.PickTalk(0); yield return null; Check("you buy the Banana Minigun (member price)", Arsenal.Owned(Gun.BananaMinigun) && m0 - money == Monkeys.P_MINI * 3 / 4, $"paid {m0 - money}");
        hud.PickTalk(1); yield return null; Check("you buy the Explosive Banana Glock", Arsenal.Owned(Gun.BananaGlock));
        int team0 = StoreGuard.Out; hud.PickTalk(2); yield return null; Check("you hire a monkey bodyguard", StoreGuard.Out == team0 + 1, hud.TalkLine); hud.EndTalk(); global::Talk.Close();
        Ped guard = null; for (t = 0; t < 25 && !guard; t += .5f) { foreach (var q in Ped.all) if (q && q.body && q.body.customSkin == "monkey_tux") guard = q; yield return new WaitForSeconds(.5f); }
        Check("the bodyguard is a monkey in a tuxedo and shades with an AK-47", guard && guard.body.customShades && guard.gun == Gun.Rifle, guard ? guard.gun.ToString() : "none");
        if (guard) { for (t = 0; t < 12 && (guard.transform.position - p.transform.position).sqrMagnitude > 25; t += Time.deltaTime) yield return null; yield return PeteLook(guard.transform, 3f, 45, "monkey_guard"); }

        // ---------------------------------------------------------------- banana guns
        var fwd = p.transform.forward; System.Func<Vector3> ahead = () => p.transform.position + fwd * 25 + Vector3.up * 1.2f;
        p.Select(Gun.BananaMinigun); yield return new WaitForSeconds(.6f); int c0 = p.clip[(int)Gun.BananaMinigun];
        for (t = 0; t < 2.2f; t += Time.deltaTime) { p.ctlAim = true; p.ctlAt = ahead(); p.ctlFire = true; if (t > 1.4f && t - Time.deltaTime <= 1.4f) { rig.overrideOn = true; rig.ovFov = 50; rig.ovPos = p.transform.position - fwd * 2.5f + p.transform.right * 1.6f + Vector3.up * 1.9f; rig.ovLook = ahead(); yield return Shot("banana_minigun"); } yield return null; }
        p.ctlFire = false; Check("the Banana Minigun fires", p.clip[(int)Gun.BananaMinigun] < c0 - 20, $"{c0} -> {p.clip[(int)Gun.BananaMinigun]}");
        p.Select(Gun.BananaGlock); yield return new WaitForSeconds(.6f); c0 = p.clip[(int)Gun.BananaGlock]; p.ctlAim = true; p.ctlAt = ahead(); yield return new WaitForSeconds(.4f); p.ctlFirePressed = true; yield return null; p.ctlFirePressed = false; yield return new WaitForSeconds(.25f); yield return Shot("banana_glock"); yield return new WaitForSeconds(1.2f); yield return Shot("banana_boom");
        Check("the Explosive Banana Glock fires", p.clip[(int)Gun.BananaGlock] < c0, $"{c0} -> {p.clip[(int)Gun.BananaGlock]}"); p.ctlAim = false; p.ctlAt = null; rig.overrideOn = false;

        // ---------------------------------------------------------------- the biker dog
        DogBiker.forceNear = true; DogBiker.Spawn(); DogBiker.forceNear = false; Check("a dog riding a motorcycle is on the road", DogBiker.On);
        if (DogBiker.On) { var d0 = DogBiker.Pos; float dist = 0; var last = d0; for (t = 0; t < 9; t += Time.deltaTime) { dist += (DogBiker.Pos - last).magnitude; last = DogBiker.Pos; var bt = DogBiker.Pos; rig.overrideOn = true; rig.ovFov = 50; rig.ovLook = bt + Vector3.up * .8f; rig.ovPos = Vector3.Lerp(rig.ovPos, bt + Vector3.up * 2.2f + (Quaternion.Euler(0, t * 20, 0) * Vector3.forward) * 5.5f, t < .1f ? 1 : Time.deltaTime * 4); if (t > 3 && t - Time.deltaTime <= 3) yield return Shot("dog_bike"); yield return null; }
            Check("the dog rides along the road", dist > 15, $"{dist:0} m"); DogBiker.Wheelie(); yield return new WaitForSeconds(.8f); yield return Shot("dog_wheelie"); rig.overrideOn = false; }

        // ---------------------------------------------------------------- easter eggs
        int f0 = EasterEggs.Found; var g = EasterEggs.GoldAt(3); p.Teleport(g - Vector3.up * .45f + Vector3.forward * 4, 180); yield return new WaitForSeconds(1.5f);
        rig.overrideOn = true; rig.ovFov = 40; rig.ovPos = g + new Vector3(1.5f, .6f, 2.2f); rig.ovLook = g; yield return null; yield return Shot("golden_banana"); rig.overrideOn = false;
        p.Teleport(g - Vector3.up * .45f, 180); yield return new WaitForSeconds(1.2f); Check("you pick up a golden banana", EasterEggs.Found == f0 + 1, $"{EasterEggs.Found}");
        foreach (var c in new[] { "BANANAS", "PARTYTIME", "MONKEYMODE", "WOOFWOOF", "BEERRAIN", "MOONJUMP" }) { EasterEggs.Cheat(c); yield return new WaitForSeconds(.5f); }
        Check("all six cheat codes work", EasterEggs.codes == 6 && Oddities.moonJump > 0, $"{EasterEggs.codes}"); yield return Shot("cheats_beer_rain");
        EasterEggs.Cheat("MONKEYMODE"); for (int k = 0; k < 4; k++) { EasterEggs.Fun(k); yield return new WaitForSeconds(1.2f); } Check("the four silly free-roam events run", EasterEggs.funs == 4); yield return Shot("fun_conga");
        hud.EndTalk(); global::Talk.Close();

        // ---------------------------------------------------------------- the five new story missions
        Check("the story has 17 missions", Story.Count == 17 && Story.Id(2) == "beer" && Story.Id(16) == "here", $"{Story.Count}");
        for (int i = 0; i < Story.Count; i++)
        {
            var id = Story.Id(i); if (id != "beer" && id != "monkey" && id != "dog" && id != "block" && id != "war") continue;
            godMode = true; ClearWanted(); hud.EndTalk(); if (p.InCar) p.ExitCar(true); p.Teleport(World.spawn, World.spawnYaw); Story.StartForTest(i); yield return new WaitForSeconds(.6f); int guardN = 0, shots = 0;
            while (Story.Running && guardN++ < 30)
            {
                int st = Story.StepIndex; t = 0; bool shot = false; while (Story.Running && Story.StepIndex == st && t < 3.2f) { t += Time.deltaTime; if (!shot && t > 1.5f && shots < 3) { shot = true; shots++; yield return Shot($"m_{id}_{st}"); } if (hud.Talking && t > 1) hud.PickTalk(0); yield return null; }
                if (!Story.Running) break; if (Story.Marker.HasValue && Story.StepIndex == st) { var mk = Story.Marker.Value; if (!p.InCar) p.Teleport(mk + new Vector3(1.5f, .4f, 0), 0); yield return new WaitForSeconds(1.2f); } if (Story.Running && Story.StepIndex == st) Story.SkipStep(); yield return null;
            }
            Check($"story mission {Story.Title(i)} runs to the end", !Story.Running && Save.data.done.Contains(id), $"{guardN} steps"); foreach (var pd in Ped.all.ToArray()) if (pd && pd.cop) Destroy(pd.gameObject); ClearWanted(); yield return new WaitForSeconds(.5f);
        }
        PeteEnd();
    }
    IEnumerator PeteLook(Transform tr, float dist, float fov, string name)
    {
        if (!tr) yield break; float h = fov < 35 ? 1.55f : 1.0f; rig.overrideOn = true; rig.ovFov = fov; rig.ovPos = tr.position + tr.forward * dist + Vector3.up * (h + .05f); rig.ovLook = tr.position + Vector3.up * h; yield return null; yield return Shot(name); rig.overrideOn = false;
    }
    void PeteEnd() { rig.overrideOn = false; Debug.Log($"[PETE] {checks - failed}/{checks} checks passed"); Debug.Log("[AUTOTEST] done"); Application.Quit(); }
}
