using UdonSharp;
using UnityEngine;

/// <summary>Turns things on and off for you only (mirrors, the black lights in mini golf).</summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class LodgeToggle : UdonSharpBehaviour
{
    public GameObject[] targets;

    public override void Interact()
    {
        for (int i = 0; i < targets.Length; i++) if (targets[i] != null) targets[i].SetActive(!targets[i].activeSelf);
    }
}
