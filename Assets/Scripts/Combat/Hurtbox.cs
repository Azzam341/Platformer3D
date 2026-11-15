using UnityEngine;

/// <summary>
/// Marks a trigger collider as the area where this object can be hit by melee attacks
/// (<see cref="PlayerMeleeCombo"/>). Lets the hittable area be larger or shaped differently from the
/// movement collider without affecting how the object moves or blocks others.
/// The damage goes to the <see cref="IDamageable"/> on this object or a parent.
/// </summary>
[RequireComponent(typeof(Collider))]
public class Hurtbox : MonoBehaviour
{
    private void Reset() => GetComponent<Collider>().isTrigger = true;
}
