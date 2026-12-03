using System;
using UnityEngine;

public class RotateReticle : MonoBehaviour
{
    [SerializeField] private float rotationSpeed = 90f; // degrees per second]

    // Update is called once per frame
    void Update()
    {
       transform.Rotate(Vector3.forward, rotationSpeed * Time.deltaTime, Space.Self);
    }
}
