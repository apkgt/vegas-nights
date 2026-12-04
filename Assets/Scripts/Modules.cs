using System;
using System.Collections.Generic;
using UnityEngine;

// The parts that plug into the game: one place that starts and runs them, and the few calls the story makes into them.
public static class Modules
{
    // a new game (or a loaded one): after Bus, Contacts and the rest were cleared, before the save is read
    public static void Init()
    {
        Flight.Init(); PartyPete.Init(); Monkeys.Init(); DogBiker.Init(); EasterEggs.Init(); Goods.Init(); Rampage.Init(); Homes.Init(); Phone.Init(); Npcs.Init(); Friends.ringer = Phone.Incoming; Phone.Locate = Npcs.Locate; Phone.onText += Friends.OnText; Services.Init(); Underworld.CallOff(); Robbery.Init(); Voice.Init(); Life.Mark = Homes.Mark; Crime.Init(); Jobs.Init(); TrafficLaw.Init(); Appyard.Init(); Underworld.jobs.Clear(); if (Game.I && !Game.I.GetComponent<UnderworldHost>()) Game.I.gameObject.AddComponent<UnderworldHost>(); if (Game.I && !Game.I.GetComponent<PhoneTypeHost>()) Game.I.gameObject.AddComponent<PhoneTypeHost>();
    }
    public static void Tick(float dt) { Flight.Tick(dt); PartyPete.Tick(dt); Monkeys.Tick(dt); DogBiker.Tick(dt); EasterEggs.Tick(dt); Rampage.Tick(dt); Phone.Tick(dt); Npcs.Tick(dt); Services.Tick(dt); Robbery.Tick(dt); Voice.Tick(dt); Homes.Tick(dt); Jobs.Tick(dt); Crime.Tick(dt); TrafficLaw.Tick(dt); Appyard.Tick(dt); Underworld.Tick(dt); }
    // somebody from the story calls: the phone rings, and if you do not pick up the line comes as a text message
    public static void Ring(Contact c, string line) { Phone.Incoming(c, line, null, () => Contacts.Receive(c, line)); }
    // an armed stranger who is out to get you, whatever the police think of you
    public static Ped Goon(Vector3 p, Gun g, float hp)
    {
        var q = Npcs.Roll(UnityEngine.Random.value < .15f); var pd = Ped.SpawnPerson(q, p, UnityEngine.Random.Range(0, 360f)); pd.foe = true; pd.hp = hp; pd.gun = Gun.Fists; if (g != Gun.Fists) pd.Arm(g); pd.mind.Fight(null, true); return pd;
    }
    public static Vector3? Bank(Vector3 from) => Robbery.NearestBank(from);
}
