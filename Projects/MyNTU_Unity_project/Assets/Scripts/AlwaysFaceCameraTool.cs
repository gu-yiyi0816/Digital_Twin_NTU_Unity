using UnityEngine;

public class AlwaysFaceCameraTool : MonoBehaviour
{
    public bool yAxisOnly = false;
    public Camera UItargetCamera; // 添加一个用于指定相机的public字段

    private Transform myTransform = null;

    void Awake()
    {
        myTransform = transform;

        // 如果未指定targetCamera，则默认使用Camera.main
        if (UItargetCamera == null)
        {
            UItargetCamera = Camera.main;
        }
    }

    void Update()
    {
        if ((myTransform != null) && (UItargetCamera != null))
        {
            if (yAxisOnly)
            {
                myTransform.LookAt(new Vector3(UItargetCamera.transform.position.x, myTransform.position.y, UItargetCamera.transform.position.z));
            }
            else
            {
                myTransform.LookAt(UItargetCamera.transform);
            }
        }
    }
}
