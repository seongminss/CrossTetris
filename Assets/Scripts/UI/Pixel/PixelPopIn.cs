using System.Collections;
using UnityEngine;

// 창이 뜰 때 몇 프레임에 걸쳐 툭 튀어나온다
public class PixelPopIn : MonoBehaviour
{
    private static readonly float[] STEPS = { 0.95f, 0.98f, 1.01f, 1f };
    [SerializeField] private float stepTime = 0.03f;

    private void OnEnable()
    {
        StartCoroutine(Pop());
    }

    private void OnDisable()
    {
        transform.localScale = Vector3.one;
    }

    private IEnumerator Pop()
    {
        foreach (float s in STEPS)
        {
            transform.localScale = new Vector3(s, s, 1f);
            yield return new WaitForSecondsRealtime(stepTime);
        }
        transform.localScale = Vector3.one;
    }
}
