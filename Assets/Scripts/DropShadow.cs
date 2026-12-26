using UnityEngine;

public class DropShadow : MonoBehaviour
{
    public LayerMask groundLayer;
    public float maxDistance = 20f;
    public float floorOffset = 0.02f;
    public float raycastStartOffset = 1.0f;

    private Transform parentTransform;
    private Vector3 lookedFrom = Vector3.positiveInfinity;
    private float floorHeight;

    void Start()
    {
        parentTransform = transform.parent;
    }

    void LateUpdate()
    {
        if (parentTransform == null || !parentTransform.hasChanged) return;
        parentTransform.hasChanged = false;

        Vector3 at = parentTransform.position;

        // The floor is flat, so it only has to be found again once they've walked a little way.
        if ((at - lookedFrom).sqrMagnitude > 1f)
        {
            lookedFrom = at;
            floorHeight = Physics.Raycast(at + (Vector3.up * raycastStartOffset), Vector3.down, out RaycastHit hit, maxDistance, groundLayer)
                ? hit.point.y + floorOffset
                : -1000f;
        }

        transform.SetPositionAndRotation(new Vector3(at.x, floorHeight, at.z), Quaternion.identity);
    }
}
