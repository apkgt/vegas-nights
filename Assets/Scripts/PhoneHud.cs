// What is being said right now: the camera app hides the HUD, so it shows the subtitles itself.
public partial class Hud
{
    public string SubWho => subT > 0 && subName ? subName.text : null; public string SubText => subT > 0 && subLine ? subLine.text : null;
}
