using System;
using System.Collections.Generic;
using UnityEngine;
using static PhoneUI;

// The work app: who is hiring, where you work, what you have earned.
public class WorkPage : PhonePage
{
    public static int tab; static readonly Color MINT = Hex("6fdcae"); public override Color Accent => MINT; public override float Bottom => TABS; float t;
    public override bool Side(int dir) { int n = Mathf.Clamp(tab + dir, 0, 2); if (n == tab) return false; tab = n; scrollTo = 0; selKey = null; Dirty(); return true; }
    public override void Tick(float dt) { t += dt; if (t > 1) { t = 0; Dirty(); } }
    static string Far(Jobs.Job j) { var d = j.pos - Game.I.PlayerPos; d.y = 0; return d.magnitude < 950 ? $"{Mathf.RoundToInt(d.magnitude / 10) * 10} m" : $"{d.magnitude / 1000:0.0} km"; }
    public static void Stars(float r, float x, float y, float s) { for (int i = 0; i < 5; i++) Ico("star", x + i * s * 1.15f, y, s, r >= i + .75f ? GOLD : r >= i + .25f ? A(GOLD, .5f) : A(Color.white, .14f)); }
    public override void Draw()
    {
        var on = Jobs.Working; Header("Work", on != null ? "on shift" : null); int mine = 0; foreach (var j in Jobs.All) if (j.m.hired) mine++; Tabs("w", new[] { ("bag", "Hiring"), ("star", "My jobs"), ("wallet", "Pay") }, tab, MINT, k => { tab = k; scrollTo = 0; selKey = null; Dirty(); }); float y = 0;
        if (tab == 0)
        {
            var l = new List<Jobs.Job>(Jobs.All); l.Sort((a, b) => (a.pos - Game.I.PlayerPos).sqrMagnitude.CompareTo((b.pos - Game.I.PlayerPos).sqrMagnitude)); foreach (var j in l) { if (j.m.hired) continue; var jj = j; if (Near(y, 92)) Card(j, y, $"${j.Hourly} an hour and tips", Jobs.Status(j)); Item(j.id, 10, y, W - 20, 86, 18, () => Phone.Push(new WorkJobPage(jj))); y += 94; }
        }
        else if (tab == 1) { if (mine == 0) Empty("bag", "No job yet", "Look under Hiring, or at the boards in front of the places."); foreach (var j in Jobs.All) { if (!j.m.hired) continue; var jj = j; if (Near(y, 92)) { Card(j, y, $"{j.Rank}, ${j.Hourly} an hour", Jobs.Status(j)); Stars(j.m.rating, W - 112, y + 22, 15); } Item(j.id, 10, y, W - 20, 86, 18, () => Phone.Push(new WorkJobPage(jj))); y += 94; } }
        else
        {
            Box(10, y, W - 20, 118, CARD, 18); Txt("Earned with honest work", 28, y + 12, 250, 14, DIM); Txt("$" + Jobs.total.ToString("N0"), 28, y + 30, 250, 34, GREEN, true); Txt("Tips", 28, y + 76, 70, 13, DIM); Txt("$" + Jobs.totalTips.ToString("N0"), 28, y + 92, 90, 16, INK, true); Txt("Shifts", 124, y + 76, 70, 13, DIM); Txt(Jobs.shiftsDone.ToString(), 124, y + 92, 70, 16, INK, true); Txt("Freelance", 200, y + 76, 90, 13, DIM); Txt("$" + Jobs.freelance.ToString("N0"), 200, y + 92, 90, 16, INK, true); y += 128;
            Jobs.Job best = null; foreach (var j in Jobs.All) if (j.m.best > 0 && (best == null || j.m.best > best.m.best)) best = j; if (best != null) { Box(10, y, W - 20, 50, CARD, 16); Ico("star", 36, y + 25, 22, GOLD); Txt($"Best shift: ${best.m.best:N0}", 58, y + 7, 220, 16, INK, true); Txt(best.title, 58, y + 28, 220, 13, DIM); y += 60; }
            if (Jobs.slips.Count > 0) { Txt("Pay slips", 24, y + 4, 200, 15, DIM, true); y += 30; } for (int i = Jobs.slips.Count - 1; i >= 0; i--) { var s = Jobs.slips[i]; bool free = s.quality < 0; float h = free ? 56 : 74; if (Near(y, h)) { Box(10, y, W - 20, h, CARD, 16); Txt(s.job, 26, y + 9, 170, 16, INK, true); Right("+$" + s.total.ToString("N0"), W - 26, y + 8, 110, 18, GREEN, true); Txt(Jobs.Clock(s.at) + (free ? ", freelance" : $", {s.hours:0.0} hours, {s.done} done"), 26, y + 31, 240, 13, DIM); if (!free) { Box(26, y + 56, W - 72, 5, A(Color.white, .12f), 2); Box(26, y + 56, Mathf.Max(5, (W - 72) * s.quality), 5, s.quality > .7f ? GREEN : s.quality > .4f ? GOLD : RED, 2); } } y += h + 8; } if (Jobs.slips.Count == 0) Empty("wallet", "Nothing yet", "Your pay slips are kept here.");
        }
        contentH = y + 8;
    }
    static void Card(Jobs.Job j, float y, string a, string b) { Box(10, y, W - 20, 86, CARD, 18); Box(24, y + 18, 48, 48, Color.Lerp(j.color, Color.black, .1f), 14); Mid(j.title.Substring(0, 1), 24, y + 27, 48, 24, j.color.grayscale > .55f ? new Color(0, 0, 0, .75f) : Color.white, true); Txt(j.title, 84, y + 9, 150, 17, INK, true); Txt(j.employer, 84, y + 31, 150, 13, DIM); Txt(a, 84, y + 48, 190, 13, GREEN); Txt(b, 84, y + 65, 208, 13, j.m.hired ? MINT : DIM); if (!j.m.hired) Right(Far(j), W - 24, y + 11, 70, 14, DIM); }
}

// One job: what it is, what they want, apply, the way there, the next shift.
public class WorkJobPage : PhonePage
{
    readonly Jobs.Job j; string answer; float t; public WorkJobPage(Jobs.Job job) { j = job; } public override Color Accent => Hex("6fdcae"); public override void Tick(float dt) { t += dt; if (t > 1) { t = 0; Dirty(); } }
    public override void Draw()
    {
        Header(j.title, $"${j.Hourly}/h"); float y = 0; Box(10, y, W - 20, 64, CARD, 18); Box(24, y + 10, 44, 44, Color.Lerp(j.color, Color.black, .1f), 13); Mid(j.title.Substring(0, 1), 24, y + 18, 44, 22, j.color.grayscale > .55f ? new Color(0, 0, 0, .75f) : Color.white, true); Txt(j.employer, 80, y + 10, 210, 17, INK, true); Txt("Ask for " + j.boss, 80, y + 34, 210, 13, DIM); y += 74; y += Para(j.text, 24, y, W - 48, 15, INK) + 12;
        void Row(string a, string b, Color c) { Txt(a, 24, y, 90, 14, DIM); y += Mathf.Max(22, Para(b, 112, y, W - 134, 14, c) + 6); } Row("Open", j.hours, INK); Row("A shift", $"{j.len:0} hours, about {j.len:0} minutes", INK); Row("Wanted", string.IsNullOrEmpty(j.needs) ? "nothing special" : j.needs, INK); if (j.m.shifts > 0) Row("So far", $"{j.m.shifts} shifts, ${j.m.earned:N0}, {j.m.tasks} done", INK); Row("Now", Jobs.Status(j), j.m.hired ? GREEN : GOLD); if (j.m.hired) { Row("You are", j.Rank, INK); Txt("Standing", 24, y, 90, 14, DIM); WorkPage.Stars(j.m.rating, 122, y + 9, 17); y += 28; } y += 8;
        if (answer != null) { float h = Tall(answer, 15, W - 60) + 20; Box(14, y, W - 28, h, CARD2, 16); Para(answer, 30, y + 10, W - 60, 15, INK); y += h + 12; }
        if (!j.m.hired) Button("apply", "Apply", 14, y, W - 28, 48, Hex("2f9e74"), () => { Jobs.Apply(j, out answer); Dirty(); }, "check"); else if (j.m.slot < 0) { float at = Jobs.NextShift(j); Button("sign", "Sign up for " + Jobs.Clock(at), 14, y, W - 28, 48, Hex("2f9e74"), () => { Jobs.SignUp(j, at); answer = "You are on the list. Do not be late."; Dirty(); }, "clock"); } else Button("off", "Cannot come at " + Jobs.Clock(j.m.slot), 14, y, W - 28, 48, CARD2, () => { answer = Jobs.Cancel(j); Dirty(); }, "cross"); y += 58;
        Button("way", "Show me the way", 14, y, W - 28, 48, CARD2, () => { Jobs.Guide(j); Phone.Close(); }, "map"); y += 58; var c = Contacts.Get("job." + j.id); if (c != null && !c.hidden) { Button("call", "Call " + j.boss, 14, y, W - 28, 48, CARD2, () => PhoneCall.Start(c), "call"); y += 58; } if (j.m.hired) { Button("quit", "Quit", 14, y, W - 28, 44, Hex("5a2630"), () => { Jobs.Quit(j); answer = "You quit. Leave the shirt."; Dirty(); }); y += 54; } contentH = y + 10;
    }
}
