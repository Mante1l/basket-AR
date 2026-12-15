using UnityEngine;
using TMPro;

public class GameManager : MonoBehaviour
{
    public BallController ball;
    public TextMeshProUGUI scoreText;
    public TextMeshProUGUI bestText;
    public float resetDelay = 1.2f;

    int score;
    int best;
    bool scoredThisThrow;

    void Start()
    {
        best = PlayerPrefs.GetInt("BestScore", 0);
        UpdateUI();
    }

    public void OnScoreZoneEnter()
    {
        if (scoredThisThrow) return;
        scoredThisThrow = true;
        score++;
        if (score > best)
        {
            best = score;
            PlayerPrefs.SetInt("BestScore", best);
        }
        UpdateUI();
        Invoke(nameof(ResetBall), resetDelay);
    }

    void Update()
    {
        if (!scoredThisThrow && !ball.IsDragging &&
            ball.transform.position.y < -8f)
        {
            ResetBall();
        }
    }

    void ResetBall()
    {
        CancelInvoke(nameof(ResetBall));
        scoredThisThrow = false;
        ball.ResetBall();
    }

    void UpdateUI()
    {
        scoreText.text = score.ToString();
        bestText.text = "Best: " + best;
    }
}