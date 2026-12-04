using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// Five action missions with Party Pete, Bongo's Monkey Gang and the biker dog, slotted between the main story missions:
//   Beer Run (after Fare), Monkey Business (after Cheese), Hot Dog (after Pursuit), Block Party (after Air), Banana Republic (after House).
// Old saves are fine: missions already passed are skipped, the new ones are offered in order.
public static partial class Story
{
    static Vector3 peteHome, beerShop, bongoHome, partyAt;
    static Mission Mk(string id, string title, string who, string call, Func<Vector3> at, int pay, Action<List<Step>> build) => new Mission { id = id, title = title, who = who, call = call, at = at, pay = pay, build = build };
    static void After(string id, Mission m) { int i = all.FindIndex(x => x.id == id); if (i < 0) all.Add(m); else all.Insert(i + 1, m); }

    static void Extras()
    {
        peteHome = Walk(Store(StoreKind.Mart, World.spawn, 120).pos); beerShop = Walk(Store(StoreKind.Mart, peteHome, 280).pos);
        bongoHome = Walk(Store(StoreKind.Clothes, World.spawn, 220).pos); partyAt = Walk(Store(StoreKind.Dealer, World.spawn, 160).pos);

        // ------------------------------------------------------------------ 1. Beer Run
        After("fare", Mk("beer", "Beer Run", "pete", "Heyyy, buddy! It's Pete! PARTY Pete! We got an emergency. The beer is gone. ALL of it. Come find me, I'm on the corner. Probably.", () => peteHome, 3000, s =>
        {
            Actor pete = null; List<Ped> w = null; GameObject crate = null;
            s.Add(new Step { text = "Find Party Pete", enter = () => pete = PeteAt(peteHome + new Vector3(1.5f, 0, 1), 200), tick = dt => stepT > .3f && !G.player.InCar, at = () => peteHome });
            s.Add(Scene(() => pete, (false, "RAFE! Buddy! Pal! Light of my life!"), (true, "Have we met?"), (false, "You have NOW. Pete. Party Pete. *burp* We have a crisis."), (false, "*shakes an empty bottle* The beer. Is. GONE."), (true, "It's ten in the morning, Pete."), (false, "Exactly! Breakfast! The mart across town has the last cold crate in the city."), (false, "Problem is, the Hog Riders are sitting on it. Leather vests. They HATE fun. GO!")));
            s.Add(Go("Get to the mart across town", () => beerShop, 9));
            s.Add(new Step { text = "", enter = () => { w = Goons(beerShop, 5, Gun.Pistol, 90, 13); H.Say("Party Pete", "*on the phone* Leather vests? That's them! Bonk 'em!"); }, tick = dt => stepT > .3f });
            s.Add(Kill("Take out the Hog Riders guarding the beer", () => w));
            var grab = Go("Grab the last crate of beer", () => beerShop, 3); grab.enter = () => crate = Keep(Crate(beerShop)); grab.exit = () => { if (crate) Object.Destroy(crate); }; s.Add(grab);
            s.Add(new Step { text = "", enter = () => { G.money = Mathf.Max(0, G.money - 20); G.SetStars(2); H.Toast("YOU LEFT $20 ON THE COUNTER. THE CLERK CALLED THE COPS ANYWAY.", PartyPete.PINK); H.Say("Party Pete", "COPS?! Don't let 'em take the beer! Cops LOVE beer!"); }, tick = dt => stepT > .5f });
            s.Add(Lose());
            s.Add(new Step { text = "Get the beer to Pete before it gets warm", at = () => peteHome, tick = dt => Flat(peteHome - G.PlayerPos) < (G.player.InCar ? 9 : 5), limit = 170, extra = () => limitT > 110 ? "Beer: ICE COLD" : limitT > 55 ? "Beer: still cold" : "Beer: getting WARM" });
            s.Add(Scene(() => pete, (false, "BEER! You BEAUTIFUL human being!"), (false, "*chugs one in four seconds flat*"), (true, "Pete, that's-"), (false, "*chugs another one*"), (false, "You're alright, Rafe. You're ALRIGHT. Here, catch!")));
            s.Add(new Step { text = "", enter = () => PeteThrows(pete), tick = dt => stepT > 1.6f });
            s.Add(Say(("pete", "Sorry! Reflex! Same time tomorrow?"), ("Rafe", "Absolutely not.")));
        }));

        // ------------------------------------------------------------------ 2. Monkey Business
        After("cheese", Mk("monkey", "Monkey Business", "bongo", "Ooh ooh! Is this the human? Bongo, Monkey Gang. Somebody stole our banana truck. FORTY TONS of bananas! Come quick!", () => bongoHome, 6000, s =>
        {
            Actor bongo = null; Car truck = null; List<Ped> w = null; Vector3 drop = Vector3.zero;
            s.Add(new Step { text = "Meet Bongo", enter = () => { bongo = Stand("bongo", bongoHome + new Vector3(1.5f, 0, 1), 180); Gang(bongoHome, 2); }, tick = dt => stepT > .3f && !G.player.InCar, at = () => bongoHome });
            s.Add(Scene(() => bongo, (false, "Ooh ooh! You came! They took the BANANA TRUCK!"), (true, "Who steals a banana truck?"), (false, "Monsters. People with no respect for potassium."), (false, "It's yellow. It's full of bananas. It's on the road RIGHT NOW."), (false, "Take this. Every banana goes BOOM. Do NOT eat the ammo.")));
            s.Add(new Step { text = "", enter = () => { G.player.Give(Gun.BananaGlock, 36); G.player.Select(Gun.BananaGlock); H.Toast("EXPLOSIVE BANANA GLOCK", Monkeys.GOLD); truck = BananaTruck(); }, tick = dt => stepT > .4f });
            s.Add(new Step { text = "Stop the stolen banana truck", at = () => truck ? truck.transform.position : (Vector3?)null, tick = dt => { if (!truck) return true; drop = truck.transform.position; if (truck.ai && stepT > 4 && Mathf.Repeat(stepT, 6) < dt) truck.ai.Flee(); return truck.dead || truck.driverDead || truck.health < 22 || stepT > 5 && truck.rb.linearVelocity.magnitude < 1.2f && truck.health < 60; }, fail = () => truck && Flat(truck.transform.position - G.PlayerPos) > 420 && stepT > 8 ? "The bananas got away" : null, limit = 260 });
            s.Add(new Step { text = "", enter = () => { if (drop == Vector3.zero) drop = G.PlayerPos; for (int i = 0; i < 8; i++) EasterEggs.DropPeel(drop + new Vector3(Random.Range(-6f, 6f), 0, Random.Range(-6f, 6f))); w = Goons(drop, 5, Gun.Smg, 100, 15); H.Toast("BANANAS EVERYWHERE. WATCH YOUR STEP.", Monkeys.GOLD); H.Say("Bongo", "*on the radio* They brought friends! PEEL THEM!"); }, tick = dt => stepT > .3f });
            s.Add(Kill("Fight off the banana thieves", () => w));
            s.Add(Go("Get back to Bongo", () => bongoHome, 6));
            s.Add(Scene(() => bongo, (false, "MY BANANAS! Ooh ooh ah ah!"), (false, "*counts bananas* ...one is missing."), (true, "I didn't take one."), (false, "*stares at you for a very long time*"), (false, "...Okay. Bongo believes you. The secret monkey shop is open for you, friend.")));
        }));

        // ------------------------------------------------------------------ 3. Hot Dog
        After("pursuit", Mk("dog", "Hot Dog", "pete", "Rafe! RAFE! A DOG! On a MOTORCYCLE! He took my HAT! My LUCKY hat! I'm not even drunk! ...I'm a little drunk. COME QUICK!", () => peteHome, 5000, s =>
        {
            Actor pete = null; List<Ped> w = null; GameObject hat = null; Vector3 hatAt = Vector3.zero; float near = 0;
            s.Add(new Step { text = "Find Party Pete", enter = () => pete = PeteAt(peteHome + new Vector3(1.5f, 0, 1), 200), tick = dt => stepT > .3f && !G.player.InCar, at = () => peteHome });
            s.Add(Scene(() => pete, (false, "He went THAT way! Or that way. There were two of him."), (true, "Pete. The hat is on your head."), (false, "That's my EVERYDAY hat. He took my LUCKY hat. It has a FISH on it!"), (true, "A dog. On a motorcycle."), (false, "Wearing GOGGLES, Rafe. He had a PLAN.")));
            s.Add(new Step { text = "", enter = () => { near = 0; DogBiker.chase = true; DogBiker.forceNear = true; if (!DogBiker.On) DogBiker.Spawn(); else DogBiker.Place(40, 90, false); DogBiker.forceNear = false; H.Toast("THE BIKER DOG IS GETTING AWAY. GET A CAR!", DogBiker.TAN); }, tick = dt => stepT > .3f });
            s.Add(new Step { text = "Catch the biker dog", at = () => DogBiker.On ? DogBiker.Pos : (Vector3?)null, tick = dt => { if (!DogBiker.On) return true; if (Flat(DogBiker.Pos - G.PlayerPos) < 8) near += dt; return near >= 3; }, extra = () => $"Stay close  {Mathf.Clamp01(near / 3) * 100:0}%", fail = () => DogBiker.On && Flat(DogBiker.Pos - G.PlayerPos) > 520 && stepT > 10 ? "The dog got away" : null, limit = 240, exit = () => { DogBiker.chase = false; hatAt = DogBiker.On ? DogBiker.Pos : G.PlayerPos; } });
            s.Add(new Step { text = "", enter = () => { DogBiker.Wheelie(); H.Say("Biker Dog", "WOOF! *spits out the hat and pops a wheelie*"); hat = Keep(Hat(hatAt)); }, tick = dt => stepT > .4f });
            var pick = Go("Grab Pete's lucky hat", () => hatAt, 3); pick.exit = () => { if (hat) hat.SetActive(false); }; s.Add(pick);
            s.Add(new Step { text = "", enter = () => { w = Goons(hatAt, 6, Gun.Pistol, 95, 16); H.Toast("THE DOG CALLED HIS BIKER GANG", DogBiker.TAN); H.Say("Biker Dog", "AWOOOOOO!"); }, tick = dt => stepT > .3f });
            s.Add(Kill("Fight off the Hounds MC. The dog is their president.", () => w));
            var back = Go("Bring the hat back to Pete", () => peteHome, 6); back.exit = () => { if (hat && pete) { var head = pete.body.Bone("head"); if (head) { hat.SetActive(true); hat.transform.position = head.position + Vector3.up * .27f; hat.transform.rotation = Quaternion.Euler(0, pete.transform.eulerAngles.y, 0); hat.transform.SetParent(head, true); } } }; s.Add(back);
            s.Add(Scene(() => pete, (false, "MY LUCKY HAT!"), (false, "*puts it on top of his other hat*"), (true, "You're wearing two hats now."), (false, "Double luck, baby! WOOO!"), (false, "*sips* You know what? That dog has style. Respect.")));
            s.Add(new Step { text = "", enter = () => { DogBiker.forceNear = true; if (DogBiker.On) DogBiker.Place(14, 40, false); else DogBiker.Spawn(); DogBiker.forceNear = false; DogBiker.Wheelie(); H.Toast("THE BIKER DOG SAYS NO HARD FEELINGS", DogBiker.TAN); }, tick = dt => stepT > 2 });
        }));

        // ------------------------------------------------------------------ 4. Block Party
        After("air", Mk("block", "Block Party", "pete", "RAFE! Block party at my place! Music! Beer! A guy who juggles! ...and the Homeowners Association says they'll shut it down. With GUNS. Bring yours!", () => partyAt, 8000, s =>
        {
            Actor pete = null, bongo = null; List<Ped> w = null;
            s.Add(new Step { text = "Get to Pete's block party", enter = () => { pete = PeteAt(partyAt + new Vector3(1.5f, 0, 1), 180, true); Dancers(partyAt, 7); }, tick = dt => stepT > .3f && !G.player.InCar, at = () => partyAt });
            s.Add(Scene(() => pete, (false, "RAFE! Welcome to the PARTY!"), (false, "*attempts the worm. will not attempt it again.*"), (true, "Where's the HOA?"), (false, "Oh, they're coming. Linda called in the whole board."), (false, "Nobody turns down this music, Rafe. NOBODY.")));
            s.Add(new Step { text = "", enter = () => { w = Goons(partyAt, 6, Gun.Smg, 100, 22); G.armor = Mathf.Max(G.armor, 60); H.Say("HOA President", "Your lawn is THREE INCHES too long! Open fire!"); }, tick = dt => stepT > .3f });
            s.Add(Kill("Defend the block party from the HOA", () => w));
            s.Add(new Step { text = "", enter = () => { bongo = Stand("bongo", partyAt + new Vector3(-2, 0, 2), 90); if (bongo) BodyPose.On(bongo.body).Set(BodyPose.P.Dance); G.player.Give(Gun.BananaMinigun, 480); G.player.Select(Gun.BananaMinigun); H.Say("Bongo", "Ooh ooh! Somebody said PARTY? Catch!"); H.Toast("BONGO TOSSED YOU THE BANANA MINIGUN", Monkeys.GOLD); }, tick = dt => stepT > 1 });
            s.Add(new Step { text = "", enter = () => { w = Goons(partyAt, 8, Gun.Rifle, 125, 24); H.Say("HOA President", "That's it! Call the WHOLE BOARD! And Gary!"); }, tick = dt => stepT > .3f });
            s.Add(Kill("Hold off the HOA board (and Gary)", () => w));
            s.Add(new Step { text = "", enter = () => { EasterEggs.Rain(8); if (pete) BodyPose.On(pete.body).Set(BodyPose.P.Dance); H.Big("PARTY TIME", PartyPete.PINK, 3); }, tick = dt => stepT > 2.5f });
            s.Add(Say(("pete", "Is it... raining BEER? Best. Party. EVER!"), ("bongo", "Ooh ooh ah ah!"), ("Rafe", "I need better friends."), ("pete", "You'll never find better friends!")));
        }));

        // ------------------------------------------------------------------ 5. Banana Republic
        After("house", Mk("war", "Banana Republic", "bongo", "Ooh ooh. Bad news, friend. The Pineapple Cartel wants Monkey Gang turf. Bongo needs you. Bring your biggest banana.", () => bongoHome, 15000, s =>
        {
            Actor bongo = null; List<Ped> w = null;
            s.Add(new Step { text = "Meet Bongo", enter = () => { bongo = Stand("bongo", bongoHome + new Vector3(1.5f, 0, 1), 180); Gang(bongoHome, 3); }, tick = dt => stepT > .3f && !G.player.InCar, at = () => bongoHome });
            s.Add(Scene(() => bongo, (false, "Friend. The Pineapple Cartel is moving in."), (true, "Pineapples."), (false, "Spiky. Smug. Terrible on pizza."), (false, "Bongo gives you the good stuff. And two of my best boys. Tuxedos. Shades. AK-47s.")));
            s.Add(new Step { text = "", enter = () => { G.player.Give(Gun.BananaMinigun, 720); G.player.Give(Gun.BananaGlock, 36); G.player.Select(Gun.BananaMinigun); G.armor = 100; for (int i = 0; i < 2; i++) StoreGuard.HireMonkey(0, out _, out _); H.Toast("BANANA MINIGUN  +  TWO TUXEDO MONKEY BODYGUARDS", Monkeys.GOLD); }, tick = dt => stepT > 1 });
            s.Add(new Step { text = "", enter = () => { w = Goons(bongoHome, 8, Gun.Smg, 110, 24); H.Say("Pineapple Cartel", "This turf belongs to the PINEAPPLES now!"); }, tick = dt => stepT > .3f });
            s.Add(Kill("Stop the Pineapple Cartel", () => w));
            s.Add(new Step { text = "", enter = () => { w = Goons(bongoHome, 8, Gun.Rifle, 140, 26); H.Say("Bongo", "More of them! Ooh ooh! HOLD THE TURF!"); }, tick = dt => stepT > .3f });
            s.Add(Kill("Hold the Monkey Gang turf", () => w));
            s.Add(new Step { text = "", enter = () => { w = Goons(bongoHome, 4, Gun.Rifle, 140, 24); w.AddRange(Goons(bongoHome, 1, Gun.Rifle, 900, 18)); H.Say("El Pina", "Nobody peels the Pineapple Cartel! I am EL PINA!"); }, tick = dt => stepT > .3f });
            s.Add(Kill("Take down El Pina, boss of the Pineapple Cartel", () => w));
            s.Add(Go("Get back to Bongo", () => bongoHome, 6));
            s.Add(Scene(() => bongo, (false, "OOH OOH AH AH! The bananas stand TALL!"), (false, "*tosses a banana in the air. It explodes.* ...Sorry. Wrong banana."), (true, "Are we done?"), (false, "For now. Bongo never forgets. Monkey Gang prices for you, forever. Fur or no fur.")));
        }));
    }

    // ------------------------------------------------------------------ props and people for the missions above
    static Actor PeteAt(Vector3 at, float yaw, bool dance = false)
    {
        var a = Stand("pete", at, yaw); if (!a || !a.body) return a; a.body.gameObject.AddComponent<DrunkSway>().k = .6f;
        var bp = BodyPose.On(a.body); bp.bottle = true; bp.drinkKind = Drinks.BEER; bp.sipRate = 2.5f; bp.Set(dance ? BodyPose.P.Dance : BodyPose.P.Cup); return a;
    }
    static void Gang(Vector3 at, int n) { for (int i = 0; i < n; i++) { var a = Actor.MakeCustom("Monkey Gang", "monkey", at + new Vector3(-1.4f - i * 1.3f, 0, -.8f + i * .9f), 160 + i * 25); if (a) objs.Add(a.gameObject); } }
    static void Dancers(Vector3 c, int n)
    {
        for (int i = 0; i < n; i++) { float a = i * 6.283f / n; var p = c + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * Random.Range(3f, 6f); var x = Actor.Make("Party guest", Random.value < .5f, Outfit.Random(), p, Random.Range(0, 360f)); objs.Add(x.gameObject); BodyPose.On(x.body).Set(BodyPose.P.Dance); }
    }
    static void PeteThrows(Actor pete)
    {
        if (!pete || !G.player) return; var from = pete.transform.position + Vector3.up * 1.55f + pete.transform.forward * .35f; var to = G.PlayerPos + Vector3.up * 1.2f;
        var b = Drinks.Make(Drinks.BEER); if (!b) return; b.transform.position = from; float T = Mathf.Clamp(Vector3.Distance(from, to) / 10f, .25f, .9f); var d = to - from;
        Drinks.Toss(b, new Vector3(d.x / T, (d.y + .5f * 9.81f * T * T) / T, d.z / T)); b.gameObject.AddComponent<BeerHit>().you = true;
    }
    static Car BananaTruck()
    {
        var c = RoadCar(CarType.Pickup, G.PlayerPos, 80, 220, new Color(1f, .85f, .15f), out int e); if (!c) return null;
        c.SetDriver(HumanBody.Create(false, Outfit.Random(), c.transform.position, 0)); var ai = c.gameObject.AddComponent<CarAI>(); ai.Init(CarAI.Mode.Traffic, e, 0, 25); c.rare = true;
        for (int i = 0; i < 14; i++) Bananas.Banana(c.transform, new Vector3(Random.Range(-.45f, .45f), 1.05f + Random.value * .2f, Random.Range(-1.9f, -1f)), Quaternion.Euler(Random.Range(0, 360f), Random.Range(0, 360f), 0), .3f);
        return c;
    }
    static GameObject Part(PrimitiveType t, Transform parent, Vector3 pos, Vector3 scale, Material m)
    {
        var g = GameObject.CreatePrimitive(t); Object.Destroy(g.GetComponent<Collider>()); g.transform.SetParent(parent, false); g.transform.localPosition = pos; g.transform.localScale = scale; g.GetComponent<MeshRenderer>().sharedMaterial = m; return g;
    }
    static Material hatM, fishM, crateM;
    static GameObject Hat(Vector3 at)
    {
        if (!hatM) { hatM = Mats.Lit(new Color(.62f, .52f, .36f), .12f); fishM = Mats.Lit(new Color(1f, .5f, .15f), .4f); }
        var g = new GameObject("Pete's lucky hat"); Part(PrimitiveType.Cylinder, g.transform, new Vector3(0, .06f, 0), new Vector3(.2f, .055f, .2f), hatM); Part(PrimitiveType.Cylinder, g.transform, new Vector3(0, .012f, 0), new Vector3(.34f, .006f, .34f), hatM);
        Part(PrimitiveType.Sphere, g.transform, new Vector3(0, .07f, .1f), new Vector3(.07f, .028f, .012f), fishM); g.transform.position = at + Vector3.up * .05f; return g;
    }
    static GameObject Crate(Vector3 at)
    {
        if (!crateM) crateM = Mats.Lit(new Color(.45f, .3f, .12f), .2f); var g = new GameObject("last crate of beer"); g.transform.position = at;
        Part(PrimitiveType.Cube, g.transform, new Vector3(0, .18f, 0), new Vector3(.62f, .36f, .42f), crateM); var bottle = Mats.Lit(new Color(.3f, .16f, .04f), .8f);
        for (int x = 0; x < 3; x++) for (int z = 0; z < 2; z++) Part(PrimitiveType.Cylinder, g.transform, new Vector3(-.2f + x * .2f, .42f, -.1f + z * .2f), new Vector3(.07f, .08f, .07f), bottle);
        var l = g.AddComponent<Light>(); l.color = new Color(1f, .8f, .4f); l.range = 3; l.intensity = 1.5f; return g;
    }
}
