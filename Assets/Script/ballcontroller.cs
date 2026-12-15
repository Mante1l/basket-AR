using UnityEngine;

public class BallController : MonoBehaviour
{
    public static BallController Instance;
    [HideInInspector] public bool touchedRim;

    [Header("Настройки броска")]
    public float maxDragLength = 5f;
    public float throwForce = 12f;

    private Rigidbody2D rb;
    private Vector3 startPos;
    private Vector3 dragStartPos;
    private Vector3 currentDragPos;
    private bool isDragging;
    private bool canShoot = true;

    public bool IsDragging => isDragging;

   void Awake()
    {
        Instance = this;
        rb = GetComponent<Rigidbody2D>();
        rb.bodyType = RigidbodyType2D.Kinematic; 
        startPos = transform.position;
    }
    Vector3 currentScreenPos;

    void Update()
    {
        if (!canShoot) return;

        bool pressed, released;
        Vector3 screenPos;

        if (Input.touchCount > 0)
        {
            Touch t = Input.GetTouch(0);
            pressed = t.phase == TouchPhase.Began;
            released = t.phase == TouchPhase.Ended;
            screenPos = t.position;
            if (t.phase == TouchPhase.Moved) currentScreenPos = t.position;
        }
        else
        {
            pressed = Input.GetMouseButtonDown(0);
            released = Input.GetMouseButtonUp(0);
            screenPos = Input.mousePosition;
            if (Input.GetMouseButton(0)) currentScreenPos = Input.mousePosition;
        }

        if (pressed)
        {
            Debug.Log("Клик пойман: " + screenPos);
            dragStartPos = GetWorldPos(screenPos);
            isDragging = true;
        }
        else if (isDragging)
        {
            currentDragPos = GetWorldPos(currentScreenPos);
            if (released)
            {
                isDragging = false;
                Throw();
            }
        }
    }

    Vector3 GetWorldPos(Vector3 screenPos)
    {
        Vector3 p = Camera.main.ScreenToWorldPoint(screenPos);
        p.z = 0f;
        return p;
    }

    void Throw()
    {
        Vector2 dir = dragStartPos - currentDragPos;
        float length = Mathf.Min(dir.magnitude, maxDragLength);
        if (length < 0.3f) return;

        rb.bodyType = RigidbodyType2D.Dynamic; 
        rb.linearVelocity = dir.normalized * (length / maxDragLength) * throwForce;
        canShoot = false;
    }

    public void ResetBall()
    {
        transform.position = startPos;
        rb.bodyType = RigidbodyType2D.Kinematic; 
        rb.linearVelocity = Vector2.zero;
        rb.angularVelocity = 0f;
        touchedRim = false;
        canShoot = true;
    }
}