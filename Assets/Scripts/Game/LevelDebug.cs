using UnityEngine;

public class LevelDebug : MonoBehaviour
{
    [SerializeField] private int startLevel = 1;
    private void Awake() => PlayerProgress.SetLevel(startLevel);
}