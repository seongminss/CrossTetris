using UnityEngine;

// 대상의 위치만 따라간다 (회전은 그대로). 눈이 항상 카메라 위에서 내리게 할 때 쓴다
public class FollowPosition : MonoBehaviour
{
    [SerializeField] private Transform target;
    [SerializeField] private Vector3 offset = new Vector3(0f, 14f, 0f);

    private void LateUpdate()
    {
        if (target == null)
        {
            Camera main = Camera.main;
            if (main == null)
            {
                return;
            }
            target = main.transform;
        }
        transform.position = target.position + offset;
    }
}
