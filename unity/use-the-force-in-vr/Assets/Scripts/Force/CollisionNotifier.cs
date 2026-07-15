using System;
using UnityEngine;

/// <summary>
/// Broadcasts physics collision events to external subscribers.
/// Add this at runtime to a GameObject to receive OnCollisionEnter callbacks.
/// </summary>
public class CollisionNotifier : MonoBehaviour
{
    public event Action<Collision> CollisionEntered;

    void OnCollisionEnter(Collision collision) => CollisionEntered?.Invoke(collision);
}
