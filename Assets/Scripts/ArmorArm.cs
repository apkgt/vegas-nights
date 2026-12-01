using UnityEngine;

// The left arm that carries the army shield (after Armed has posed the arms).
[DefaultExecutionOrder(61)]
public class ArmorArm : MonoBehaviour
{
    HumanBody h; Transform up, fo, ha; public static void On(HumanBody b) { if (b && !b.GetComponent<ArmorArm>()) b.gameObject.AddComponent<ArmorArm>(); }
    void Start() { h = GetComponent<HumanBody>(); up = HumanBody.Find(transform, "upperarm.L"); fo = HumanBody.Find(transform, "forearm.L"); ha = HumanBody.Find(transform, "hand.L"); }
    void LateUpdate() { if (!h || !ha || !Armor.hasShield || !h.anim || !h.anim.enabled) { if (h && !(h.anim && h.anim.enabled)) ArmorLook.Hide(); return; } ArmorLook.Place(h, up, fo, ha, at => Armed.IK(up, fo, ha, at, Vector3.down * .6f - transform.right, 1)); }
}
