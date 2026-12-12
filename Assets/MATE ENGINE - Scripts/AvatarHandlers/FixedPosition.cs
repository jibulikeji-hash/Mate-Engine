using UnityEngine;

public class FixedPosition : MonoBehaviour
{
    private Vector3 fixedPosition;

    void Start()
    {
        fixedPosition = transform.position;
    }

    void LateUpdate()
    {
        transform.position = fixedPosition;
    }

    public void Place(Vector3 position)
    {
        fixedPosition = position;
        transform.position = position;
    }
}
