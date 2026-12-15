using UnityEngine;
using TMPro;

public class HoopTrigger : MonoBehaviour
{
    [SerializeField] private TMP_Text scoreText;
    private int score = 0;

    private void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag("Ball")) return;

        Rigidbody ballRb = other.attachedRigidbody;

        // Проверяем, что мяч летит сверху вниз
        if (ballRb != null && ballRb.linearVelocity.y < 0)
        {
            score++;
            UpdateUI();
        }
    }

    private void UpdateUI()
    {
        if (scoreText != null)
        {
            scoreText.text = "Score: " + score;
        }
    }
}
