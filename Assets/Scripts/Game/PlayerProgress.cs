using System;
using UnityEngine;

public static class PlayerProgress
{
    public static int Level { get; private set; } = 1;
    public static event Action<int> LevelChanged;

    public static void SetLevel(int level)
    {
        Level = Mathf.Max(1, level);
        LevelChanged?.Invoke(Level);
    }
}